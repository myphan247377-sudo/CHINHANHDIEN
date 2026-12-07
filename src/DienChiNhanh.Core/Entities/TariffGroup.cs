namespace DienChiNhanh.Core.Entities;

/// <summary>
/// Nhóm giá điện theo mục đích sử dụng (NhomGiaDien).
/// </summary>
public sealed class TariffGroup
{
    public int Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public TariffPricingMode PricingMode { get; set; } = TariffPricingMode.Tiered;
    public CustomerType LegacyCustomerType { get; set; } = CustomerType.Household;

    public ICollection<TariffTier> Tiers { get; set; } = new List<TariffTier>();
    public ICollection<ContractPurpose> ContractPurposes { get; set; } = new List<ContractPurpose>();
}
