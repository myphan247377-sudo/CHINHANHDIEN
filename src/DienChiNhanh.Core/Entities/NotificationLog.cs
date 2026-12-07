namespace DienChiNhanh.Core.Entities;

/// <summary>
/// Nhật ký gửi thông báo đa kênh Zalo OA / SMS / Email (ThongBao).
/// </summary>
public sealed class NotificationLog
{
    public int Id { get; set; }
    public int CustomerId { get; set; }
    public int? InvoiceId { get; set; }
    public NotificationChannel Channel { get; set; } = NotificationChannel.ZaloOA;
    public string NotificationType { get; set; } = string.Empty;
    public string Recipient { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Content { get; set; } = string.Empty;
    public string Status { get; set; } = "SENT_MOCK";
    public DateTime SentAt { get; set; } = DateTime.UtcNow;

    public Customer Customer { get; set; } = null!;
    public Invoice? Invoice { get; set; }
}
