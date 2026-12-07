namespace DienChiNhanh.Core.Entities;

/// <summary>
/// Chi tiết bậc thang / khung giờ trong phiên bản biểu giá điện (ChiTietBieuGia).
/// </summary>
public sealed class TariffTier
{
    public int Id { get; set; }
    public int TariffVersionId { get; set; }
    public int? TariffGroupId { get; set; }
    public VoltageLevel VoltageLevel { get; set; } = VoltageLevel.Low;
    public TariffTimeSlot TimeSlot { get; set; } = TariffTimeSlot.TieredOrFlat;
    public int TierOrder { get; set; }
    public int FromKwh { get; set; }
    public int? UpperBoundKwh { get; set; }
    public long UnitPriceVnd { get; set; }
    public decimal UnitPriceDecimal { get; set; }

    public TariffVersion TariffVersion { get; set; } = null!;
    public TariffGroup? TariffGroup { get; set; }
}
