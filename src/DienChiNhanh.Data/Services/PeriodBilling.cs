using DienChiNhanh.Core.Billing;
using DienChiNhanh.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace DienChiNhanh.Data.Services;

internal sealed class PeriodBilling(
    DateOnly periodFrom, DateOnly periodTo, List<TariffVersion> allTariffs,
    Dictionary<string, TariffGroup> groupsMap)
{
    public static async Task<PeriodBilling> LoadAsync(AppDbContext db, BillingPeriod period, CancellationToken cancellationToken)
    {
        var periodFrom = period.FromDate ?? new DateOnly(period.Year, period.Month, 1);
        var periodTo = period.ToDate ?? periodFrom.AddMonths(1).AddDays(-1);

        var allTariffs = await db.TariffVersions
            .AsNoTracking()
            .Include(v => v.Tiers)
                .ThenInclude(t => t.TariffGroup)
            .Where(v => v.EffectiveFrom <= periodTo)
            .OrderBy(v => v.EffectiveFrom)
            .ToListAsync(cancellationToken);

        var groupsMap = await db.TariffGroups
            .AsNoTracking()
            .ToDictionaryAsync(g => g.Code, cancellationToken);

        return new(periodFrom, periodTo, allTariffs, groupsMap);
    }

    public (TariffVersion Tariff, BillingCalculationResult Calculation) Calculate(
        MeterReading r, decimal surcharge = 0, decimal refund = 0)
    {
        var contract = r.Meter.Contract;
        var householdCount = contract?.HouseholdCount ?? 1;
        var voltage = contract?.VoltageLevel ?? VoltageLevel.Low;
        var purposes = contract?.Purposes.OrderBy(p => p.Id).ToList() ?? [];

        if (purposes.Count == 0)
        {
            var fallbackCode = r.Meter.Customer.CustomerType == CustomerType.Business ? "KD_KHAC" : "SH";
            var fallbackGroup = groupsMap[fallbackCode];
            purposes.Add(new ContractPurpose
            {
                TariffGroupId = fallbackGroup.Id,
                TariffGroup = fallbackGroup,
                Percentage = 100m
            });
        }

        var tariffSegments = BuildTariffSegments(
            allTariffs,
            r.Meter.Customer.CustomerType,
            purposes,
            voltage,
            r,
            periodFrom,
            periodTo,
            out var primaryTariffVersion);

        if (primaryTariffVersion is null || tariffSegments.Count == 0)
        {
            throw new DomainValidationException($"Chưa có biểu giá hiệu lực cho kỳ {periodFrom:MM/yyyy}.");
        }

        var calculation = TariffCalculator.CalculateAdvanced(new AdvancedBillingRequest(
            [new MeterReadingSegment(0, r.ConsumptionKwh)], tariffSegments, householdCount, surcharge, refund));
        return (primaryTariffVersion, calculation);
    }

    private static List<TariffPeriodSegment> BuildTariffSegments(
        IReadOnlyList<TariffVersion> allTariffs,
        CustomerType fallbackCustomerType,
        List<ContractPurpose> purposes,
        VoltageLevel voltage,
        MeterReading reading,
        DateOnly periodFrom,
        DateOnly periodTo,
        out TariffVersion? primaryTariff)
    {
        // Tìm giá theo từng nhóm. Một quyết định chung có thể chứa cả SH và KD,
        // còn bảng giá riêng của nhóm chỉ thay đổi nhóm được cấu hình.
        TariffVersion? Resolve(ContractPurpose purpose, DateOnly day) => allTariffs
            .Where(v => v.EffectiveFrom <= day && (v.EffectiveTo == null || day <= v.EffectiveTo) &&
                v.Tiers.Any(t => t.TariffGroupId == purpose.TariffGroupId ||
                    (t.TariffGroupId == null && v.CustomerType == purpose.TariffGroup.LegacyCustomerType)))
            .OrderByDescending(v => v.EffectiveFrom)
            .ThenByDescending(v => v.CustomerType == purpose.TariffGroup.LegacyCustomerType)
            .ThenByDescending(v => v.Id).FirstOrDefault();

        var boundaries = allTariffs.Select(v => v.EffectiveFrom)
            .Concat(allTariffs.Where(v => v.EffectiveTo < periodTo).Select(v => v.EffectiveTo!.Value.AddDays(1)))
            .Where(d => d > periodFrom && d <= periodTo).Append(periodFrom).Distinct().Order();
        var selectedVersions = new List<(TariffVersion[] Versions, DateOnly From, DateOnly To)>();
        primaryTariff = null;
        foreach (var day in boundaries)
        {
            var versions = purposes.Select(p => Resolve(p, day) ??
                throw new DomainValidationException($"Chưa có biểu giá {p.TariffGroup.Code} hiệu lực cho kỳ {day:MM/yyyy}.")).ToArray();
            if (selectedVersions.Count > 0)
            {
                var last = selectedVersions[^1];
                if (last.Versions.SequenceEqual(versions)) continue;
                selectedVersions[^1] = (last.Versions, last.From, day.AddDays(-1));
            }
            selectedVersions.Add((versions, day, periodTo));
        }

        var segments = new List<TariffPeriodSegment>();
        foreach (var (versions, segFrom, segTo) in selectedVersions)
        {
            var ver = versions.OrderByDescending(v => v.EffectiveFrom)
                .ThenByDescending(v => v.CustomerType == fallbackCustomerType).First();
            primaryTariff = ver;
            var allocations = new List<PurposeTariffAllocation>();
            foreach (var (p, groupVersion) in purposes.Zip(versions))
            {
                var grp = p.TariffGroup;
                var groupTiers = groupVersion.Tiers.Where(t => t.TariffGroupId == p.TariffGroupId ||
                    t.TariffGroupId == null).ToList();

                if (grp.PricingMode == TariffPricingMode.Tiered ||
                    (groupTiers.Count > 1 && groupTiers.All(t => t.TimeSlot == TariffTimeSlot.TieredOrFlat)))
                {
                    var prevUpper = 0;
                    var ruleList = new List<TierRuleSpec>();
                    foreach (var t in groupTiers.OrderBy(x => x.TierOrder))
                    {
                        int? quota = t.UpperBoundKwh.HasValue ? t.UpperBoundKwh.Value - prevUpper : null;
                        ruleList.Add(new TierRuleSpec(
                            t.TierOrder,
                            quota,
                            t.UnitPriceDecimal > 0 ? t.UnitPriceDecimal : t.UnitPriceVnd,
                            $"Bậc {t.TierOrder} ({groupVersion.DecisionNumber})"));
                        if (t.UpperBoundKwh.HasValue) prevUpper = t.UpperBoundKwh.Value;
                    }

                    allocations.Add(new PurposeTariffAllocation(
                        grp.Code, grp.Name, TariffPricingMode.Tiered, p.Percentage, Tiers: ruleList));
                }
                else if (grp.PricingMode == TariffPricingMode.ThreeTimeSlot)
                {
                    var byVoltage = groupTiers.Where(t => t.VoltageLevel == voltage).ToList();
                    if (byVoltage.Count == 0) byVoltage = groupTiers;

                    decimal GetPrice(TariffTimeSlot slot)
                    {
                        var found = byVoltage.FirstOrDefault(t => t.TimeSlot == slot) ?? byVoltage.FirstOrDefault();
                        return found is null ? 0m : (found.UnitPriceDecimal > 0 ? found.UnitPriceDecimal : found.UnitPriceVnd);
                    }

                    ThreeTimeSlotUsage? usage = null;
                    if (reading.NewIndexCd.HasValue && reading.NewIndexTd.HasValue)
                    {
                        var dialDigits = reading.Meter?.DialDigits ?? 5;
                        var multiplier = reading.Meter?.Multiplier ?? 1.0m;
                        var bt = TariffCalculator.CalculateConsumption(
                            reading.OldIndex, reading.NewIndex, dialDigits, multiplier, reading.IsRollover);
                        var cd = TariffCalculator.CalculateConsumption(
                            reading.OldIndexCd ?? 0, reading.NewIndexCd.Value, dialDigits, multiplier, reading.IsRollover);
                        var td = TariffCalculator.CalculateConsumption(
                            reading.OldIndexTd ?? 0, reading.NewIndexTd.Value, dialDigits, multiplier, reading.IsRollover);
                        usage = new ThreeTimeSlotUsage(bt + reading.CarryoverKwh, td, cd);
                    }

                    allocations.Add(new PurposeTariffAllocation(
                        grp.Code,
                        grp.Name,
                        TariffPricingMode.ThreeTimeSlot,
                        p.Percentage,
                        NormalPrice: GetPrice(TariffTimeSlot.Normal),
                        OffPeakPrice: GetPrice(TariffTimeSlot.OffPeak),
                        PeakPrice: GetPrice(TariffTimeSlot.Peak),
                        TimeSlotUsage: usage));
                }
                else
                {
                    var flat = groupTiers.FirstOrDefault();
                    var price = flat is null ? 0m : (flat.UnitPriceDecimal > 0 ? flat.UnitPriceDecimal : flat.UnitPriceVnd);
                    allocations.Add(new PurposeTariffAllocation(
                        grp.Code, grp.Name, TariffPricingMode.Flat, p.Percentage, FlatPrice: price));
                }
            }

            segments.Add(new TariffPeriodSegment(
                DecisionNumber: string.IsNullOrWhiteSpace(ver.DecisionNumber) ? ver.SourceLabel : ver.DecisionNumber,
                FromDate: segFrom,
                ToDate: segTo,
                StandardMonthDays: DateTime.DaysInMonth(segFrom.Year, segFrom.Month),
                VatPercent: ver.VatBasisPoints / 100m,
                Allocations: allocations));
        }

        return segments;
    }

}
