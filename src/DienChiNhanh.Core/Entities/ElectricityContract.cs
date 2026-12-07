namespace DienChiNhanh.Core.Entities;

/// <summary>
/// Hợp đồng mua bán điện (HopDongDien).
/// </summary>
public sealed class ElectricityContract
{
    public int Id { get; set; }
    public int CustomerId { get; set; }
    public string ContractNumber { get; set; } = string.Empty;
    public int? ReadingRouteId { get; set; }
    public int HouseholdCount { get; set; } = 1;
    public VoltageLevel VoltageLevel { get; set; } = VoltageLevel.Low;
    public ContractStatus Status { get; set; } = ContractStatus.Active;
    public DateOnly SignedDate { get; set; } = new DateOnly(2026, 1, 1);
    public string ServiceAddress { get; set; } = string.Empty;

    public Customer Customer { get; set; } = null!;
    public ReadingRoute? ReadingRoute { get; set; }
    public ICollection<ContractPurpose> Purposes { get; set; } = new List<ContractPurpose>();
    public ICollection<Meter> Meters { get; set; } = new List<Meter>();
    public ICollection<Invoice> Invoices { get; set; } = new List<Invoice>();
}
