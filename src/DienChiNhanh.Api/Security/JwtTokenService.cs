using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using DienChiNhanh.Core.Entities;
using DienChiNhanh.Data.Models;
using Microsoft.IdentityModel.Tokens;

namespace DienChiNhanh.Api.Security;

/// <summary>
/// Tạo và xác thực JWT Bearer token cho phiên làm việc RBAC 6 vai trò qua Web API &amp; SignalR.
/// </summary>
public sealed class JwtTokenService
{
    public const string DefaultIssuer = "DienChiNhanh.Api";
    public const string DefaultAudience = "DienChiNhanh.Clients";
    private static readonly string EphemeralKey = Convert.ToBase64String(
        System.Security.Cryptography.RandomNumberGenerator.GetBytes(64));

    private static string SigningKey(IConfiguration configuration) =>
        configuration["Jwt:SigningKey"] is { Length: >= 32 } key ? key : EphemeralKey;

    public static string SessionId(string refreshToken) =>
        Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(refreshToken)));

    private readonly string _issuer;
    private readonly string _audience;
    private readonly string _signingKey;
    private readonly int _expiresHours;

    public JwtTokenService(IConfiguration configuration)
    {
        _issuer = configuration["Jwt:Issuer"] ?? DefaultIssuer;
        _audience = configuration["Jwt:Audience"] ?? DefaultAudience;
        _signingKey = SigningKey(configuration);
        _expiresHours = int.TryParse(configuration["Jwt:ExpiresHours"], out var h) && h > 0 ? h : 12;
    }

    public (string Token, DateTime ExpiresAtUtc) GenerateToken(UserDto user, string refreshToken, int? customerId = null)
    {
        var expiresAtUtc = DateTime.UtcNow.AddHours(_expiresHours);
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_signingKey));
        var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
            new(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new(ClaimTypes.Name, user.Username),
            new("session", SessionId(refreshToken)),
            new("fullName", user.FullName),
            new(ClaimTypes.Role, user.Role.ToString()),
            new("isActive", user.IsActive ? "true" : "false")
        };

        if (customerId.HasValue)
        {
            claims.Add(new Claim("customerId", customerId.Value.ToString()));
        }

        var token = new JwtSecurityToken(
            issuer: _issuer,
            audience: _audience,
            claims: claims,
            notBefore: DateTime.UtcNow.AddMinutes(-1),
            expires: expiresAtUtc,
            signingCredentials: creds);

        return (new JwtSecurityTokenHandler().WriteToken(token), expiresAtUtc);
    }

    public static TokenValidationParameters BuildTokenValidationParameters(IConfiguration configuration)
    {
        var issuer = configuration["Jwt:Issuer"] ?? DefaultIssuer;
        var audience = configuration["Jwt:Audience"] ?? DefaultAudience;
        var signingKey = SigningKey(configuration);

        return new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = issuer,
            ValidateAudience = true,
            ValidAudience = audience,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(signingKey)),
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromMinutes(1),
            NameClaimType = ClaimTypes.Name,
            RoleClaimType = ClaimTypes.Role
        };
    }

    public static (string Username, string FullName, string RoleLabel, UserRole Role) ExtractActor(ClaimsPrincipal user)
    {
        var username = user.Identity?.Name ?? "unknown";
        var fullName = user.FindFirst("fullName")?.Value ?? username;
        var roleRaw = user.FindFirst(ClaimTypes.Role)?.Value ?? nameof(UserRole.Cashier);
        _ = Enum.TryParse<UserRole>(roleRaw, ignoreCase: true, out var role);
        return (username, fullName, FormatRoleLabel(role), role);
    }

    public static int? ExtractUserId(ClaimsPrincipal user) =>
        int.TryParse(user.FindFirst(ClaimTypes.NameIdentifier)?.Value, out var id) ? id : null;

    public static int? ExtractCustomerId(ClaimsPrincipal user) =>
        int.TryParse(user.FindFirst("customerId")?.Value, out var id) ? id : null;

    public static string FormatRoleLabel(UserRole role) => role switch
    {
        UserRole.Admin => "Quản trị viên",
        UserRole.MeterReader => "NV Ghi chỉ số",
        UserRole.BillingClerk => "NV Kinh doanh",
        UserRole.Cashier => "NV Thu ngân / Kế toán",
        UserRole.BranchDirector => "Giám đốc Chi nhánh",
        UserRole.Customer => "Khách hàng",
        _ => role.ToString()
    };
}
