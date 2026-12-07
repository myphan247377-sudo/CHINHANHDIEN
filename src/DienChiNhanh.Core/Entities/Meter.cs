namespace DienChiNhanh.Core.Entities;

/// <summary>
/// Công tơ điện gắn với hợp đồng / hộ khách hàng (CongTo).
/// </summary>
public sealed class Meter
{
    public int Id { get; set; }
    public int CustomerId { get; set; }
    public int? ContractId { get; set; }
    public string SerialNumber { get; set; } = string.Empty;
    public int StartYear { get; set; }
    public int StartMonth { get; set; }
    public int InitialIndex { get; set; }
    public decimal Multiplier { get; set; } = 1.00m;
    public byte DialDigits { get; set; } = 5;
    public bool IsAmr { get; set; }
    public DateOnly? CalibrationDueDate { get; set; }
    public string SealCode { get; set; } = string.Empty;
    public byte PhaseType { get; set; } = 1;
    public bool IsActive { get; set; } = true;

    public Customer Customer { get; set; } = null!;
    public ElectricityContract? Contract { get; set; }
    public ICollection<MeterReading> Readings { get; set; } = new List<MeterReading>();
    public ICollection<Invoice> Invoices { get; set; } = new List<Invoice>();
}
