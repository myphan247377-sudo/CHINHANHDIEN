namespace DienChiNhanh.Core.Entities;

/// <summary>
/// Dòng chi tiết bậc giá / khung giờ đã lưu cố định trên hóa đơn (ChiTietHoaDon).
/// </summary>
public sealed class InvoiceLine
{
    public int Id { get; set; }
    public int InvoiceId { get; set; }
    public int TierOrder { get; set; }
    public string SegmentLabel { get; set; } = string.Empty;
    public TariffTimeSlot TimeSlot { get; set; } = TariffTimeSlot.TieredOrFlat;
    public string TierDescription { get; set; } = string.Empty;
    public int FromKwh { get; set; }
    public int? ToKwh { get; set; }
    public int Kwh { get; set; }
    public long UnitPriceVnd { get; set; }
    public decimal UnitPriceDecimal { get; set; }
    public long LineAmountVnd { get; set; }

    public Invoice Invoice { get; set; } = null!;
}
