using DienChiNhanh.Core.Billing;
using DienChiNhanh.Core.Entities;

namespace DienChiNhanh.Data.Models;

public sealed record CustomerMeterDto(
    int CustomerId,
    string CustomerCode,
    string FullName,
    string Address,
    bool CustomerIsActive,
    int MeterId,
    string MeterSerialNumber,
    int StartYear,
    int StartMonth,
    int InitialIndex,
    bool MeterIsActive,
    bool HasReadingHistory,
    CustomerType CustomerType = CustomerType.Household,
    string? CustomerRowVersion = null,
    string? LinkedUsername = null,
    string CccdMst = "",
    string Phone = "",
    string Email = "",
    int? ContractId = null,
    string? ContractNumber = null,
    int HouseholdCount = 1);

public sealed record SaveCustomerMeterRequest(
    int? CustomerId,
    int? MeterId,
    string CustomerCode,
    string FullName,
    string Address,
    string MeterSerialNumber,
    int StartYear,
    int StartMonth,
    int InitialIndex,
    CustomerType CustomerType = CustomerType.Household,
    string? CustomerRowVersion = null,
    string? AccountUsername = null,
    string? AccountPassword = null,
    bool RequireCustomerAccount = false,
    string? CccdMst = null,
    string? Phone = null,
    string? Email = null,
    int? HouseholdCount = null,
    string? ContractNumber = null);

public sealed record TariffVersionDto(
    int Id,
    DateOnly EffectiveFrom,
    string SourceLabel,
    int VatBasisPoints,
    bool IsLocked,
    IReadOnlyList<TariffTierSpec> Tiers,
    CustomerType CustomerType = CustomerType.Household,
    string? RowVersion = null);

public sealed record SaveTariffVersionRequest(
    int? Id,
    DateOnly EffectiveFrom,
    string SourceLabel,
    int VatBasisPoints,
    IReadOnlyList<TariffTierSpec> Tiers,
    CustomerType CustomerType = CustomerType.Household,
    string? RowVersion = null);

public sealed record PaymentResultDto(
    int PaymentId,
    int InvoiceId,
    string InvoiceNumber,
    long AmountVnd,
    DateTime PaidAt,
    PaymentMethod PaymentMethod = PaymentMethod.Cash);

public enum PeriodReportFilter
{
    All = 0,
    Paid = 1,
    Unpaid = 2
}

public sealed record PeriodReportRowDto(
    int InvoiceId,
    string InvoiceNumber,
    string CustomerCode,
    string CustomerName,
    string MeterSerialNumber,
    int OldIndex,
    int NewIndex,
    int ConsumptionKwh,
    long TotalVnd,
    bool IsPaid,
    long PaidAmountVnd,
    DateTime? PaidAt,
    DateTime IssuedAt);

public sealed record PeriodReportDto(
    int Year,
    int Month,
    long TotalKwh,
    long TotalReceivableVnd,
    long TotalCollectedVnd,
    long TotalRemainingVnd,
    int InvoiceCount,
    int PaidCount,
    int UnpaidCount,
    IReadOnlyList<PeriodReportRowDto> Rows);

public sealed record DeleteMeterResultDto(
    int MeterId,
    int CustomerId,
    string CustomerCode,
    string MeterSerialNumber,
    bool CustomerAlsoDeleted,
    string Message);
