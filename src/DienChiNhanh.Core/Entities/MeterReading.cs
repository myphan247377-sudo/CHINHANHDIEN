namespace DienChiNhanh.Core.Entities;

/// <summary>
/// Bản ghi chỉ số điện theo từng công tơ và kỳ (ChiSoDien).
/// </summary>
public sealed class MeterReading
{
    public int Id { get; set; }
    public int MeterId { get; set; }
    public int BillingPeriodId { get; set; }
    public int OldIndex { get; set; }
    public int NewIndex { get; set; }
    public int? OldIndexCd { get; set; }
    public int? NewIndexCd { get; set; }
    public int? OldIndexTd { get; set; }
    public int? NewIndexTd { get; set; }
    public bool IsRollover { get; set; }
    public int CarryoverKwh { get; set; }
    public int ConsumptionKwh { get; set; }
    public string PhotoUrl { get; set; } = string.Empty;
    public ReadingStatus Status { get; set; } = ReadingStatus.Draft;
    public ReadingApprovalStatus ApprovalStatus { get; set; } = ReadingApprovalStatus.Approved;
    public decimal? DeviationPercent { get; set; }
    public string AnomalyReason { get; set; } = string.Empty;
    public string ApprovedBy { get; set; } = string.Empty;
    public DateTime? ApprovedAt { get; set; }
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? IssuedAt { get; set; }
    public byte[] RowVersion { get; set; } = [];

    public Meter Meter { get; set; } = null!;
    public BillingPeriod BillingPeriod { get; set; } = null!;
    public Invoice? Invoice { get; set; }
    public ICollection<InspectionTicket> InspectionTickets { get; set; } = new List<InspectionTicket>();
}
