using System.Security.Cryptography;
using System.Text;
using DienChiNhanh.Core.Entities;

namespace DienChiNhanh.Core.Contracts;

public sealed record ContractPurposeItem(
    string Code,
    string Name,
    decimal Percentage);

public sealed record ContractDocumentData(
    int? ContractId,
    string ContractNumber,
    DateOnly SignedDate,
    string StatusLabel,
    int CustomerId,
    string CustomerCode,
    string CustomerFullName,
    string CccdMst,
    string Phone,
    string Email,
    string ServiceAddress,
    CustomerType CustomerType,
    int HouseholdCount,
    VoltageLevel VoltageLevel,
    string MeterSerialNumber,
    int StartYear,
    int StartMonth,
    int InitialIndex,
    int DialDigits,
    decimal Multiplier,
    string SealCode,
    string? ReadingRouteCode,
    string? ReadingRouteName,
    string? SubstationName,
    string? LinkedUsername,
    IReadOnlyList<ContractPurposeItem> Purposes,
    string ElectronicContractCode,
    string DigitalSignatureHash,
    DateTime SignedAtUtc,
    string ProviderName = "CHI NHÁNH ĐIỆN LỰC – ELECTRICITY BILL PROMAX",
    string ProviderRepresentative = "Giám đốc Chi nhánh Điện lực",
    string ProviderTaxCode = "0100100079-001",
    string ProviderAddress = "Số 136 Phạm Văn Đồng, Bắc Từ Liêm, TP. Hà Nội",
    string BankAccountInfo = "TPBank – STK: 10007032005 – Chủ TK: PHAN VAN MY",
    string Hotline = "0346 902 527")
{
    public static (string ElectronicContractCode, string DigitalSignatureHash) ComputeElectronicSignature(
        string contractNumber,
        string customerCode,
        string fullName,
        string meterSerial,
        DateOnly signedDate)
    {
        var normalizedPayload = string.Join('|',
            (contractNumber ?? string.Empty).Trim().ToUpperInvariant(),
            (customerCode ?? string.Empty).Trim().ToUpperInvariant(),
            (fullName ?? string.Empty).Trim(),
            (meterSerial ?? string.Empty).Trim().ToUpperInvariant(),
            signedDate.ToString("yyyy-MM-dd"));

        var hashBytes = SHA256.HashData(Encoding.UTF8.GetBytes(normalizedPayload));
        var hashHex = Convert.ToHexString(hashBytes);
        var cleanCode = new string((customerCode ?? "KH").Trim().ToUpperInvariant().Where(char.IsLetterOrDigit).ToArray());
        if (string.IsNullOrEmpty(cleanCode))
        {
            cleanCode = "KH";
        }

        var electronicCode = $"EHD-{signedDate:yyyyMMdd}-{cleanCode}-{hashHex[..8]}";
        return (electronicCode, hashHex);
    }

    public static string FormatVoltageLevel(VoltageLevel level) => level switch
    {
        VoltageLevel.Medium => "Trung áp (1 kV – < 35 kV)",
        VoltageLevel.High => "Cao áp (35 kV – < 220 kV)",
        VoltageLevel.ExtraHigh => "Siêu cao áp (>= 220 kV)",
        _ => "Hạ áp (< 1 kV)"
    };

    public static string FormatCustomerType(CustomerType customerType) =>
        customerType == CustomerType.Business
            ? "Ngoài sinh hoạt (Kinh doanh / Sản xuất / Dịch vụ)"
            : "Sinh hoạt";
}
