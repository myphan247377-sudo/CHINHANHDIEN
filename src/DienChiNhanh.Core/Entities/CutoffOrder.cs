namespace DienChiNhanh.Core.Entities;

/// <summary>
/// Lệnh ngừng cấp điện quá hạn và lệnh tái lập cấp điện (LenhNgungCapDien).
/// </summary>
public sealed class CutoffOrder
{
    public int Id { get; set; }
    public int InvoiceId { get; set; }
    public int? ContractId { get; set; }
    public string OrderCode { get; set; } = string.Empty;
    public CutoffOrderType OrderType { get; set; } = CutoffOrderType.Cutoff;
    public CutoffOrderStatus Status { get; set; } = CutoffOrderStatus.Proposed;
    public DateTime? Reminder1SentAt { get; set; }
    public DateTime? Reminder2SentAt { get; set; }
    public string ProposedBy { get; set; } = string.Empty;
    public string ApprovedBy { get; set; } = string.Empty;
    public DateTime? ApprovedAt { get; set; }
    public string ExecutedBy { get; set; } = string.Empty;
    public DateTime? ExecutedAt { get; set; }
    public string SealCode { get; set; } = string.Empty;
    public string Note { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public Invoice Invoice { get; set; } = null!;
    public ElectricityContract? Contract { get; set; }
}
