namespace DienChiNhanh.Core.Entities;

/// <summary>
/// Tài khoản người dùng hệ thống Electricity bill ProMax (NguoiDung).
/// </summary>
public sealed class AppUser
{
    public int Id { get; set; }
    public string Username { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public string PasswordHash { get; set; } = string.Empty;
    public string? EncryptedPassword { get; set; }
    public UserRole Role { get; set; } = UserRole.MeterReader;
    public int? CustomerId { get; set; }
    public bool IsActive { get; set; } = true;
    public int FailedLoginCount { get; set; }
    public DateTime? LockoutEndUtc { get; set; }
    public string? RefreshToken { get; set; }
    public DateTime? RefreshTokenExpiryUtc { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public Customer? Customer { get; set; }
}
