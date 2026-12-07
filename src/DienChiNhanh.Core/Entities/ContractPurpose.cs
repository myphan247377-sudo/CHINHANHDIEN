namespace DienChiNhanh.Core.Entities;

/// <summary>
/// Phân bổ tỷ lệ % đa mục đích trên một hợp đồng mua bán điện (HopDong_MucDich).
/// </summary>
public sealed class ContractPurpose
{
    public int Id { get; set; }
    public int ContractId { get; set; }
    public int TariffGroupId { get; set; }
    public decimal Percentage { get; set; } = 100m;

    public ElectricityContract Contract { get; set; } = null!;
    public TariffGroup TariffGroup { get; set; } = null!;
}
