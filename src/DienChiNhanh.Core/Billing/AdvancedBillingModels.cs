using DienChiNhanh.Core.Entities;

namespace DienChiNhanh.Core.Billing;

public sealed record TierRuleSpec(
    int TierOrder,
    int? QuotaKwh,
    decimal UnitPrice,
    string Description);

public sealed record MeterReadingSegment(
    int OldIndex,
    int NewIndex,
    int DialDigits = 5,
    decimal Multiplier = 1.0m,
    bool IsRollover = false);

public sealed record ThreeTimeSlotUsage(
    int NormalKwh,
    int OffPeakKwh,
    int PeakKwh);

public sealed record PurposeTariffAllocation(
    string PurposeCode,
    string PurposeName,
    TariffPricingMode PricingMode,
    decimal Percentage,
    IReadOnlyList<TierRuleSpec>? Tiers = null,
    decimal? NormalPrice = null,
    decimal? OffPeakPrice = null,
    decimal? PeakPrice = null,
    decimal? FlatPrice = null,
    ThreeTimeSlotUsage? TimeSlotUsage = null);

public sealed record TariffPeriodSegment(
    string DecisionNumber,
    DateOnly FromDate,
    DateOnly ToDate,
    int StandardMonthDays,
    decimal VatPercent,
    IReadOnlyList<PurposeTariffAllocation> Allocations);

public sealed record AdvancedBillingRequest(
    IReadOnlyList<MeterReadingSegment> MeterSegments,
    IReadOnlyList<TariffPeriodSegment> TariffSegments,
    int HouseholdCount = 1,
    decimal SurchargeVnd = 0m,
    decimal RefundVnd = 0m);
