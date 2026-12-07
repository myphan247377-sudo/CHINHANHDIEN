namespace DienChiNhanh.Core.Entities;

/// <summary>
/// Trạm biến áp phân phối (TramBienAp).
/// </summary>
public sealed class Substation
{
    public int Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Area { get; set; } = string.Empty;
    public int CapacityKva { get; set; } = 400;
    public bool IsActive { get; set; } = true;

    public ICollection<ReadingRoute> Routes { get; set; } = new List<ReadingRoute>();
}
