namespace DienChiNhanh.Core.Entities;

/// <summary>
/// Kỳ ghi điện và lập hóa đơn theo tháng/năm (KyHoaDon).
/// </summary>
public sealed class BillingPeriod
{
    public int Id { get; set; }
    public int Year { get; set; }
    public int Month { get; set; }
    public DateOnly? FromDate { get; set; }
    public DateOnly? ToDate { get; set; }
    public bool IsClosed { get; set; }

    public ICollection<MeterReading> Readings { get; set; } = new List<MeterReading>();
    public ICollection<Invoice> Invoices { get; set; } = new List<Invoice>();
}
