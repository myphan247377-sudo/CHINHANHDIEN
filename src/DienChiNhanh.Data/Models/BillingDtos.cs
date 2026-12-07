using DienChiNhanh.Core.Billing;
using DienChiNhanh.Core.Entities;

namespace DienChiNhanh.Data.Models;

public sealed record ReadingEntryDto(
    int MeterId,
    int CustomerId,
    string CustomerCode,
    string CustomerName,
    string CustomerAddress,
    string MeterSerialNumber,
    int StartYear,
    int StartMonth,
    int? ReadingId,
    int? OldIndex,
    int? NewIndex,
    int? ConsumptionKwh,
    ReadingStatus? Status,
    int? InvoiceId,
    string? BlockingReason,
    int CarryoverKwh = 0,
    CustomerType CustomerType = CustomerType.Household,
    string? RowVersion = null);

public sealed record InvoicePreviewDto(
    int ReadingId,
    int MeterId,
    int PeriodYear,
    int PeriodMonth,
    string CustomerCode,
    string CustomerName,
    string CustomerAddress,
    string MeterSerialNumber,
    int OldIndex,
    int NewIndex,
    int ConsumptionKwh,
    int TariffVersionId,
    DateOnly TariffEffectiveFrom,
    string TariffSourceLabel,
    BillingCalculationResult Calculation,
    int CarryoverKwh = 0,
    CustomerType CustomerType = CustomerType.Household);

public sealed record InvoiceListItemDto(
    int? InvoiceId,
    int ReadingId,
    int MeterId,
    string? InvoiceNumber,
    int PeriodYear,
    int PeriodMonth,
    string CustomerCode,
    string CustomerName,
    string MeterSerialNumber,
    int OldIndex,
    int NewIndex,
    int ConsumptionKwh,
    long? TotalVnd,
    ReadingStatus ReadingStatus,
    bool IsPaid,
    DateTime? IssuedAt,
    DateTime? PaidAt,
    CustomerType CustomerType = CustomerType.Household);

public sealed record InvoiceLineDetailDto(
    int TierOrder,
    string TierDescription,
    int FromKwh,
    int? ToKwh,
    int Kwh,
    long UnitPriceVnd,
    long LineAmountVnd);

public sealed record InvoiceDetailDto(
    int InvoiceId,
    string InvoiceNumber,
    int MeterReadingId,
    int MeterId,
    int PeriodYear,
    int PeriodMonth,
    string CustomerCodeSnapshot,
    string CustomerNameSnapshot,
    string CustomerAddressSnapshot,
    string MeterSerialSnapshot,
    string TariffSourceSnapshot,
    int OldIndex,
    int NewIndex,
    int ConsumptionKwh,
    long SubtotalVnd,
    int VatBasisPoints,
    long VatAmountVnd,
    long TotalVnd,
    DateTime IssuedAt,
    bool IsPaid,
    DateTime? PaidAt,
    long? PaidAmountVnd,
    IReadOnlyList<InvoiceLineDetailDto> Lines,
    int CarryoverKwh = 0,
    CustomerType CustomerTypeSnapshot = CustomerType.Household,
    PaymentMethod? PaymentMethod = null,
    string? PaymentNote = null,
    string InvoiceSeries = "1C26TĐL",
    string? TaxAuthorityCode = null,
    DateOnly? DueDate = null,
    InvoiceStatus InvoiceStatus = InvoiceStatus.Unpaid,
    DateTime? SignedAt = null);

public enum InvoiceListFilter
{
    All = 0,
    DraftOnly = 1,
    UnpaidOnly = 2,
    PaidOnly = 3
}
