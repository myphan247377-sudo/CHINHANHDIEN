namespace DienChiNhanh.Core.Entities;

/// <summary>
/// Phiên bản biểu giá điện theo quyết định BCT và ngày hiệu lực (PhienBanBieuGia).
/// </summary>
public sealed class TariffVersion
{
    public int Id { get; set; }
    public CustomerType CustomerType { get; set; } = CustomerType.Household;
    public string DecisionNumber { get; set; } = string.Empty;
    public DateOnly EffectiveFrom { get; set; }
    public DateOnly? EffectiveTo { get; set; }
    public string SourceLabel { get; set; } = string.Empty;
    public int VatBasisPoints { get; set; }
    public bool IsActive { get; set; } = true;
    public string ApprovedBy { get; set; } = string.Empty;
    public DateTime? ApprovedAt { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public byte[] RowVersion { get; set; } = [];

    public ICollection<TariffTier> Tiers { get; set; } = new List<TariffTier>();
    public ICollection<Invoice> Invoices { get; set; } = new List<Invoice>();
}
