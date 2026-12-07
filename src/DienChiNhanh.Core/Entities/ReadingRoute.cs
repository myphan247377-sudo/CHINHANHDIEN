namespace DienChiNhanh.Core.Entities;

/// <summary>
/// Tuyến ghi chỉ số theo trạm biến áp và ngày ghi chuẩn (TuyenGhi).
/// </summary>
public sealed class ReadingRoute
{
    public int Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public int SubstationId { get; set; }
    public string AssignedReaderUsername { get; set; } = string.Empty;
    public int StandardReadingDay { get; set; } = 15;
    public bool IsActive { get; set; } = true;

    public Substation Substation { get; set; } = null!;
    public ICollection<ElectricityContract> Contracts { get; set; } = new List<ElectricityContract>();
}
