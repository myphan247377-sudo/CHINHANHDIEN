using System.Security.Cryptography;
using DienChiNhanh.Core.Billing;
using DienChiNhanh.Core.Entities;
using DienChiNhanh.Core.Security;
using DienChiNhanh.Data.Models;
using Microsoft.EntityFrameworkCore;

namespace DienChiNhanh.Data.Services;

/// <summary>
/// Use case xác thực đăng nhập, khóa tạm 15 phút khi sai 5 lần (HTTP 423), Refresh Token và quản lý RBAC 6 vai trò.
/// </summary>
public sealed class AuthService
{
    public const int MaxFailedLoginAttempts = 5;
    public static readonly TimeSpan LockoutDuration = TimeSpan.FromMinutes(15);

    private readonly IDbContextFactory<AppDbContext> _contextFactory;

    public AuthService(IDbContextFactory<AppDbContext> contextFactory)
    {
        _contextFactory = contextFactory;
    }

    public async Task<UserDto> AuthenticateAsync(
        string username,
        string password,
        CancellationToken cancellationToken = default)
    {
        var (user, _, _) = await AuthenticateWithRefreshAsync(username, password, cancellationToken);
        return user;
    }

    public async Task<(UserDto User, string RefreshToken, DateTime RefreshExpiresUtc)> AuthenticateWithRefreshAsync(
        string username,
        string password,
        CancellationToken cancellationToken = default)
    {
        var normalized = (username ?? string.Empty).Trim().ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(normalized))
        {
            throw new DomainValidationException("Tên đăng nhập không được để trống.", "Username");
        }

        if (string.IsNullOrEmpty(password))
        {
            throw new DomainValidationException("Mật khẩu không được để trống.", "Password");
        }

        await using var db = await _contextFactory.CreateDbContextAsync(cancellationToken);
        var user = await db.AppUsers
            .Include(u => u.Customer)
            .FirstOrDefaultAsync(u => u.Username.ToLower() == normalized, cancellationToken);

        if (user is null)
        {
            throw new DomainValidationException("Thông tin đăng nhập không đúng.", "Password");
        }

        if (!user.IsActive)
        {
            throw new DomainValidationException("Tài khoản này đã bị tạm khóa. Vui lòng liên hệ Quản trị viên.", "Username");
        }

        var nowUtc = DateTime.UtcNow;
        if (user.LockoutEndUtc.HasValue)
        {
            if (user.LockoutEndUtc.Value > nowUtc)
            {
                throw new DomainValidationException(
                    "Tài khoản đang bị tạm khóa 15 phút do nhập sai mật khẩu quá 5 lần.",
                    "AccountLocked");
            }

            user.LockoutEndUtc = null;
            user.FailedLoginCount = 0;
        }

        if (!PasswordHasher.VerifyPassword(password, user.PasswordHash))
        {
            user.FailedLoginCount++;
            if (user.FailedLoginCount >= MaxFailedLoginAttempts)
            {
                user.LockoutEndUtc = nowUtc.Add(LockoutDuration);
                user.RefreshToken = null;
                user.RefreshTokenExpiryUtc = null;
                await db.SaveChangesAsync(cancellationToken);
                throw new DomainValidationException(
                    "Tài khoản đã bị tạm khóa 15 phút do nhập sai mật khẩu 5 lần liên tiếp.",
                    "AccountLocked");
            }

            await db.SaveChangesAsync(cancellationToken);
            throw new DomainValidationException("Thông tin đăng nhập không đúng.", "Password");
        }

        var refreshToken = GenerateRefreshToken();
        var refreshExpiry = nowUtc.AddDays(7);

        if (user.Role == UserRole.Customer &&
            (!user.CustomerId.HasValue || user.Customer is null || !user.Customer.IsActive))
        {
            throw new DomainValidationException(
                "Tài khoản khách hàng chưa được gắn với hộ đang mua điện tại chi nhánh hoặc hộ đã ngừng sử dụng.",
                "Username");
        }

        user.FailedLoginCount = 0;
        user.LockoutEndUtc = null;
        if (string.IsNullOrWhiteSpace(user.EncryptedPassword))
        {
            user.EncryptedPassword = PasswordProtector.Protect(password);
        }
        user.RefreshToken = refreshToken;
        user.RefreshTokenExpiryUtc = refreshExpiry;
        await db.SaveChangesAsync(cancellationToken);

        return (MapDto(user), refreshToken, refreshExpiry);
    }

    public async Task<(UserDto User, string RefreshToken, DateTime RefreshExpiresUtc)> RefreshTokenAsync(
        string refreshToken,
        CancellationToken cancellationToken = default)
    {
        var token = (refreshToken ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(token))
        {
            throw new DomainValidationException("Refresh token không hợp lệ.", "RefreshToken");
        }

        await using var db = await _contextFactory.CreateDbContextAsync(cancellationToken);
        var user = await db.AppUsers
            .Include(u => u.Customer)
            .FirstOrDefaultAsync(u => u.RefreshToken == token, cancellationToken);

        if (user is null || !user.IsActive || user.LockoutEndUtc > DateTime.UtcNow || user.RefreshToken != token ||
            !user.RefreshTokenExpiryUtc.HasValue || user.RefreshTokenExpiryUtc.Value <= DateTime.UtcNow)
        {
            throw new DomainValidationException("Phiên làm mới đã hết hạn hoặc không hợp lệ.", "RefreshToken");
        }

        if (user.Role == UserRole.Customer &&
            (!user.CustomerId.HasValue || user.Customer is null || !user.Customer.IsActive))
        {
            throw new DomainValidationException(
                "Tài khoản khách hàng chưa được gắn với hộ đang mua điện hợp lệ.",
                "RefreshToken");
        }

        var newToken = GenerateRefreshToken();
        var newExpiry = DateTime.UtcNow.AddDays(7);
        var changed = await db.AppUsers.Where(u => u.Id == user.Id && u.IsActive && u.RefreshToken == token)
            .ExecuteUpdateAsync(s => s.SetProperty(u => u.RefreshToken, newToken)
                .SetProperty(u => u.RefreshTokenExpiryUtc, newExpiry), cancellationToken);
        if (changed != 1)
            throw new DomainValidationException("Phiên làm mới đã bị thu hồi.", "RefreshToken");

        return (MapDto(user), newToken, newExpiry);
    }

    public async Task<IReadOnlyList<UserDto>> GetAllUsersAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await _contextFactory.CreateDbContextAsync(cancellationToken);
        var users = await db.AppUsers
            .AsNoTracking()
            .Include(u => u.Customer)
            .OrderBy(u => u.Role)
            .ThenBy(u => u.Username)
            .ToListAsync(cancellationToken);

        return users.Select(u => MapDto(u, includePassword: true)).ToList();
    }

    public async Task<UserDto?> GetUserByCustomerIdAsync(
        int customerId,
        CancellationToken cancellationToken = default)
    {
        await using var db = await _contextFactory.CreateDbContextAsync(cancellationToken);
        var user = await db.AppUsers
            .AsNoTracking()
            .Include(u => u.Customer)
            .FirstOrDefaultAsync(u => u.Role == UserRole.Customer && u.CustomerId == customerId, cancellationToken);

        return user is null ? null : MapDto(user, includePassword: true);
    }

    public async Task<UserDto> SaveUserAsync(
        SaveUserRequest request,
        CancellationToken cancellationToken = default)
    {
        var username = (request.Username ?? string.Empty).Trim().ToLowerInvariant();
        var fullName = (request.FullName ?? string.Empty).Trim();

        if (string.IsNullOrWhiteSpace(username) || username.Length < 3)
        {
            throw new DomainValidationException("Tên đăng nhập phải có ít nhất 3 ký tự.", "Username");
        }

        await using var db = await _contextFactory.CreateDbContextAsync(cancellationToken);

        Customer? linkedCustomer = null;
        if (request.Role == UserRole.Customer)
        {
            if (!request.CustomerId.HasValue)
            {
                throw new DomainValidationException(
                    "Mỗi tài khoản khách hàng bắt buộc phải gắn với 1 khách hàng đang mua điện tại chi nhánh.",
                    "CustomerId");
            }

            linkedCustomer = await db.Customers
                .FirstOrDefaultAsync(c => c.Id == request.CustomerId.Value, cancellationToken);

            if (linkedCustomer is null || !linkedCustomer.IsActive)
            {
                throw new DomainValidationException(
                    "Khách hàng được chọn không tồn tại hoặc đã ngừng mua điện tại chi nhánh.",
                    "CustomerId");
            }

            var conflictingUser = await db.AppUsers
                .AsNoTracking()
                .FirstOrDefaultAsync(
                    u => u.Role == UserRole.Customer &&
                         u.CustomerId == linkedCustomer.Id &&
                         (!request.Id.HasValue || u.Id != request.Id.Value),
                    cancellationToken);

            if (conflictingUser is not null)
            {
                throw new DomainValidationException(
                    $"Khách hàng '{linkedCustomer.Code} – {linkedCustomer.FullName}' đã được gắn cho tài khoản '{conflictingUser.Username}'. Mỗi khách hàng chỉ có 1 tài khoản đăng nhập.",
                    "CustomerId");
            }

            if (string.IsNullOrWhiteSpace(fullName))
            {
                fullName = linkedCustomer.FullName;
            }
        }
        else if (string.IsNullOrWhiteSpace(fullName))
        {
            throw new DomainValidationException("Họ tên nhân viên không được để trống.", "FullName");
        }

        var duplicate = await db.AppUsers.AnyAsync(
            u => u.Username.ToLower() == username && (!request.Id.HasValue || u.Id != request.Id.Value),
            cancellationToken);
        if (duplicate)
        {
            throw new DomainValidationException($"Tên đăng nhập '{username}' đã tồn tại.", "Username");
        }

        AppUser entity;
        if (request.Id.HasValue)
        {
            entity = await db.AppUsers
                .Include(u => u.Customer)
                .FirstOrDefaultAsync(u => u.Id == request.Id.Value, cancellationToken)
                ?? throw new DomainValidationException("Không tìm thấy tài khoản cần cập nhật.");

            if (entity.Role == UserRole.Admin && request.Role != UserRole.Admin)
            {
                var otherAdmins = await db.AppUsers.CountAsync(
                    u => u.Id != entity.Id && u.IsActive && u.Role == UserRole.Admin,
                    cancellationToken);
                if (otherAdmins == 0)
                {
                    throw new DomainValidationException("Hệ thống phải giữ lại ít nhất một tài khoản Quản trị viên đang hoạt động.", "Role");
                }
            }

            if (entity.Username != username || entity.Role != request.Role || entity.CustomerId != linkedCustomer?.Id)
            {
                entity.RefreshToken = null;
                entity.RefreshTokenExpiryUtc = null;
            }
            entity.Username = username;
            entity.FullName = fullName;
            entity.Role = request.Role;
            entity.CustomerId = linkedCustomer?.Id;
            entity.Customer = linkedCustomer;

            if (!string.IsNullOrWhiteSpace(request.Password))
            {
                if (request.Password.Length < 6)
                {
                    throw new DomainValidationException("Mật khẩu mới phải có ít nhất 6 ký tự.", "Password");
                }

                entity.RefreshToken = null;
                entity.RefreshTokenExpiryUtc = null;
                entity.PasswordHash = PasswordHasher.HashPassword(request.Password);
                entity.EncryptedPassword = PasswordProtector.Protect(request.Password);
                entity.FailedLoginCount = 0;
                entity.LockoutEndUtc = null;
            }
        }
        else
        {
            if (string.IsNullOrWhiteSpace(request.Password) || request.Password.Length < 6)
            {
                throw new DomainValidationException("Mật khẩu tài khoản mới phải có ít nhất 6 ký tự.", "Password");
            }

            entity = new AppUser
            {
                Username = username,
                FullName = fullName,
                PasswordHash = PasswordHasher.HashPassword(request.Password),
                EncryptedPassword = PasswordProtector.Protect(request.Password),
                Role = request.Role,
                CustomerId = linkedCustomer?.Id,
                Customer = linkedCustomer,
                IsActive = true,
                CreatedAt = DateTime.UtcNow
            };
            db.AppUsers.Add(entity);
        }

        await db.SaveChangesAsync(cancellationToken);
        return MapDto(entity, includePassword: true);
    }

    public async Task<UserDto> ChangeUserPasswordAsync(
        int userId,
        string newPassword,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(newPassword) || newPassword.Length < 6)
        {
            throw new DomainValidationException("Mật khẩu mới phải có ít nhất 6 ký tự.", "NewPassword");
        }

        await using var db = await _contextFactory.CreateDbContextAsync(cancellationToken);
        var user = await db.AppUsers
            .Include(u => u.Customer)
            .FirstOrDefaultAsync(u => u.Id == userId, cancellationToken)
            ?? throw new DomainValidationException("Không tìm thấy tài khoản cần đổi mật khẩu.");

        user.RefreshToken = null;
        user.RefreshTokenExpiryUtc = null;
        user.PasswordHash = PasswordHasher.HashPassword(newPassword);
        user.EncryptedPassword = PasswordProtector.Protect(newPassword);
        user.FailedLoginCount = 0;
        user.LockoutEndUtc = null;

        await db.SaveChangesAsync(cancellationToken);
        return MapDto(user, includePassword: true);
    }

    public async Task SetUserActiveAsync(
        int userId,
        bool isActive,
        CancellationToken cancellationToken = default)
    {
        await using var db = await _contextFactory.CreateDbContextAsync(cancellationToken);

        var user = await db.AppUsers
            .Include(u => u.Customer)
            .FirstOrDefaultAsync(u => u.Id == userId, cancellationToken)
            ?? throw new DomainValidationException("Không tìm thấy tài khoản.");

        if (!isActive && user.Role == UserRole.Admin)
        {
            var otherAdmins = await db.AppUsers.CountAsync(
                u => u.Id != user.Id && u.IsActive && u.Role == UserRole.Admin,
                cancellationToken);
            if (otherAdmins == 0)
            {
                throw new DomainValidationException("Không thể khóa tài khoản Quản trị viên duy nhất đang hoạt động.");
            }
        }

        if (isActive && user.Role == UserRole.Customer &&
            (!user.CustomerId.HasValue || user.Customer is null || !user.Customer.IsActive))
        {
            throw new DomainValidationException(
                "Không thể mở khóa tài khoản khách hàng khi chưa gắn với hộ đang mua điện tại chi nhánh.",
                "CustomerId");
        }

        user.RefreshToken = null;
        user.RefreshTokenExpiryUtc = null;
        user.IsActive = isActive;
        if (isActive)
        {
            user.FailedLoginCount = 0;
            user.LockoutEndUtc = null;
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task DeleteUserAsync(
        int userId,
        int? currentActorUserId = null,
        CancellationToken cancellationToken = default)
    {
        if (currentActorUserId.HasValue && currentActorUserId.Value == userId)
        {
            throw new DomainValidationException("Không thể tự xóa tài khoản đang đăng nhập.");
        }

        await using var db = await _contextFactory.CreateDbContextAsync(cancellationToken);

        var user = await db.AppUsers.FirstOrDefaultAsync(u => u.Id == userId, cancellationToken)
            ?? throw new DomainValidationException("Không tìm thấy tài khoản cần xóa.");

        if (user.Role == UserRole.Admin)
        {
            var otherAdmins = await db.AppUsers.CountAsync(
                u => u.Id != user.Id && u.IsActive && u.Role == UserRole.Admin,
                cancellationToken);
            if (otherAdmins == 0)
            {
                throw new DomainValidationException("Không thể xóa tài khoản Quản trị viên duy nhất đang hoạt động.");
            }
        }

        db.AppUsers.Remove(user);
        await db.SaveChangesAsync(cancellationToken);
    }

    private static string GenerateRefreshToken() =>
        Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
            .Replace('+', '-')
            .Replace('/', '_')
            .TrimEnd('=');

    private static UserDto MapDto(AppUser user, bool includePassword = false) =>
        new(
            Id: user.Id,
            Username: user.Username,
            FullName: user.FullName,
            Role: user.Role,
            IsActive: user.IsActive,
            CreatedAt: user.CreatedAt,
            CustomerId: user.CustomerId,
            CustomerCode: user.Customer?.Code,
            CustomerName: user.Customer?.FullName,
            CurrentPassword: includePassword ? PasswordProtector.TryUnprotect(user.EncryptedPassword) : null);
}
