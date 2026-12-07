namespace DienChiNhanh.Core.Entities;

/// <summary>
/// Phiếu phúc tra chỉ số bất thường (PhieuPhucTra).
/// </summary>
public sealed class InspectionTicket
{
    public int Id { get; set; }
    public int MeterReadingId { get; set; }
    public string TicketCode { get; set; } = string.Empty;
    public string Reason { get; set; } = string.Empty;
    public string AssignedTo { get; set; } = string.Empty;
    public string FieldFindings { get; set; } = string.Empty;
    public int? ConfirmedIndex { get; set; }
    public string EvidencePhotoUrl { get; set; } = string.Empty;
    public InspectionTicketStatus Status { get; set; } = InspectionTicketStatus.Open;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? ResolvedAt { get; set; }
    public string ResolvedBy { get; set; } = string.Empty;

    public MeterReading MeterReading { get; set; } = null!;
}
