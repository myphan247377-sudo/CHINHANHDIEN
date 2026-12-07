namespace DienChiNhanh.Core.Entities;

/// <summary>
/// Nhật ký kiểm toán bất biến ghi vết thao tác nghiệp vụ và bảo mật (NhatKyKiemToan).
/// </summary>
public sealed class AuditLog
{
    public int Id { get; set; }
    public DateTime Timestamp { get; set; } = DateTime.Now;
    public string Username { get; set; } = string.Empty;
    public string ActorFullName { get; set; } = string.Empty;
    public string ActorRole { get; set; } = string.Empty;
    public string Action { get; set; } = string.Empty;
    public string EntityType { get; set; } = string.Empty;
    public string EntityKey { get; set; } = string.Empty;
    public string Summary { get; set; } = string.Empty;
    public string? OldDataJson { get; set; }
    public string? NewDataJson { get; set; }
}
