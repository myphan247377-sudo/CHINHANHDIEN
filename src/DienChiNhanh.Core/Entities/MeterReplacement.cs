namespace DienChiNhanh.Core.Entities;

/// <summary>
/// Biên bản đổi công tơ giữa kỳ, chốt sản lượng công tơ cũ để cộng dồn vào công tơ mới (LichSuThayCongTo).
/// </summary>
public sealed class MeterReplacement
{
    public int Id { get; set; }
    public int CustomerId { get; set; }
    public int OldMeterId { get; set; }
    public int NewMeterId { get; set; }
    public int PeriodYear { get; set; }
    public int PeriodMonth { get; set; }
    public int OldMeterStartIndex { get; set; }
    public int OldMeterFinalIndex { get; set; }
    public byte OldMeterDialDigits { get; set; } = 5;
    public bool OldMeterIsRollover { get; set; }
    public decimal OldMeterMultiplier { get; set; } = 1.00m;
    public int OldMeterKwh { get; set; }
    public int NewMeterInitialIndex { get; set; }
    public string OldSealCode { get; set; } = string.Empty;
    public string NewSealCode { get; set; } = string.Empty;
    public DateOnly? NewCalibrationDueDate { get; set; }
    public string Reason { get; set; } = string.Empty;
    public DateTime ReplacedAt { get; set; } = DateTime.Now;

    public Customer Customer { get; set; } = null!;
    public Meter OldMeter { get; set; } = null!;
    public Meter NewMeter { get; set; } = null!;
}
