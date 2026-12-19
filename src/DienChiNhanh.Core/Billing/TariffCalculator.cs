namespace DienChiNhanh.Core.Billing;

using DienChiNhanh.Core.Entities;

/// <summary>
/// Bộ tính tiền điện thuần túy (decimal 128-bit, MidpointRounding.AwayFromZero),
/// hỗ trợ 5 bậc/6 bậc, 3 khung giờ, quay vòng 10^k, HSN, đổi công tơ, đa hộ, Pro-rata, tách kỳ đổi giá và đa mục đích.
/// </summary>
public static class TariffCalculator
{
    /// <summary>
    /// Kiểm tra tính hợp lệ của cấu hình biểu giá bậc thang và trả về danh sách bậc đã sắp xếp.
    /// </summary>
    public static IReadOnlyList<TariffTierSpec> ValidateTariff(TariffSpec tariff)
    {
        if (tariff is null)
        {
            throw new DomainValidationException("Biểu giá không được để trống.", "Tariff");
        }

        if (tariff.VatBasisPoints < 0)
        {
            throw new DomainValidationException("Thuế suất VAT không được âm.", "VatPercent");
        }

        if (tariff.Tiers is null || tariff.Tiers.Count == 0)
        {
            throw new DomainValidationException("Biểu giá phải có ít nhất một bậc.", "Tiers");
        }

        var ordered = tariff.Tiers.OrderBy(t => t.TierOrder).ToList();
        var seenOrders = new HashSet<int>();
        var previousUpper = 0;

        for (var i = 0; i < ordered.Count; i++)
        {
            var tier = ordered[i];
            if (tier.TierOrder <= 0 || !seenOrders.Add(tier.TierOrder))
            {
                throw new DomainValidationException("Thứ tự bậc giá phải là số nguyên dương và không trùng lặp.", "Tiers");
            }

            if (tier.UnitPriceVnd < 0)
            {
                throw new DomainValidationException($"Đơn giá ở bậc {tier.TierOrder} không được âm.", "Tiers");
            }

            var isLast = i == ordered.Count - 1;
            if (!isLast)
            {
                if (!tier.UpperBoundKwh.HasValue)
                {
                    throw new DomainValidationException(
                        $"Bậc {tier.TierOrder} không phải bậc cuối nên phải có cận trên.",
                        "Tiers");
                }

                if (tier.UpperBoundKwh.Value <= previousUpper)
                {
                    throw new DomainValidationException(
                        $"Cận trên của bậc {tier.TierOrder} ({tier.UpperBoundKwh.Value}) phải lớn hơn cận trước ({previousUpper}).",
                        "Tiers");
                }

                previousUpper = tier.UpperBoundKwh.Value;
            }
            else
            {
                if (tier.UpperBoundKwh.HasValue)
                {
                    throw new DomainValidationException(
                        "Bậc cuối cùng của biểu giá phải để trống cận trên (không giới hạn).",
                        "Tiers");
                }
            }
        }

        return ordered;
    }

    /// <summary>
    /// Tính tiền điện theo biểu giá bậc thang và làm tròn thuế một lần trên tổng trước thuế (AwayFromZero).
    /// </summary>
    public static BillingCalculationResult Calculate(int consumptionKwh, TariffSpec tariff)
    {
        if (consumptionKwh < 0)
        {
            throw new DomainValidationException("Sản lượng điện tiêu thụ (kWh) không được âm.", "NewIndex");
        }

        var orderedTiers = ValidateTariff(tariff);
        var lines = new List<InvoiceLineCalculation>();
        var remaining = consumptionKwh;
        var previousUpper = 0;
        decimal subtotalDecimal = 0m;

        foreach (var tier in orderedTiers)
        {
            if (remaining <= 0)
            {
                break;
            }

            int tierKwh;
            string description;

            if (tier.UpperBoundKwh.HasValue)
            {
                var capacity = tier.UpperBoundKwh.Value - previousUpper;
                tierKwh = Math.Min(remaining, capacity);
                description = $"Bậc {tier.TierOrder} ({previousUpper + 1} – {tier.UpperBoundKwh.Value} kWh)";
            }
            else
            {
                tierKwh = remaining;
                description = previousUpper == 0
                    ? $"Bậc {tier.TierOrder} (Toàn bộ sản lượng)"
                    : $"Bậc {tier.TierOrder} (Trên {previousUpper} kWh)";
            }

            if (tierKwh > 0)
            {
                var lineAmountDecimal = (decimal)tierKwh * tier.UnitPriceVnd;
                var lineAmountVnd = decimal.ToInt64(lineAmountDecimal);
                subtotalDecimal += lineAmountDecimal;

                lines.Add(new InvoiceLineCalculation(
                    TierOrder: tier.TierOrder,
                    TierDescription: description,
                    FromKwh: previousUpper + 1,
                    ToKwh: tier.UpperBoundKwh,
                    Kwh: tierKwh,
                    UnitPriceVnd: tier.UnitPriceVnd,
                    LineAmountVnd: lineAmountVnd));
            }

            remaining -= tierKwh;
            if (tier.UpperBoundKwh.HasValue)
            {
                previousUpper = tier.UpperBoundKwh.Value;
            }
        }

        if (lines.Sum(l => l.Kwh) != consumptionKwh)
        {
            throw new InvalidOperationException("Tổng kWh phân bổ các bậc không khớp sản lượng tiêu thụ.");
        }

        var subtotalVnd = decimal.ToInt64(subtotalDecimal);
        var vatDecimal = subtotalDecimal * tariff.VatBasisPoints / 10000m;
        var vatAmountVnd = decimal.ToInt64(Math.Round(vatDecimal, 0, MidpointRounding.AwayFromZero));
        var totalVnd = subtotalVnd + vatAmountVnd;

        return new BillingCalculationResult(
            ConsumptionKwh: consumptionKwh,
            Lines: lines,
            SubtotalVnd: subtotalVnd,
            VatBasisPoints: tariff.VatBasisPoints,
            VatAmountVnd: vatAmountVnd,
            TotalVnd: totalVnd);
    }

    /// <summary>
    /// Tính sản lượng tiêu thụ (kWh) của một đoạn công tơ, xử lý quay vòng 10^k và hệ số nhân HSN.
    /// </summary>
    public static int CalculateConsumption(
        int oldIndex,
        int newIndex,
        int dialDigits = 5,
        decimal multiplier = 1.0m,
        bool isRollover = false)
    {
        if (oldIndex < 0 || newIndex < 0)
        {
            throw new DomainValidationException("Chỉ số công tơ phải là số nguyên không âm.", "NewIndex");
        }

        if (dialDigits < 4 || dialDigits > 9)
        {
            throw new DomainValidationException("Số chữ số mặt công tơ (k) phải nằm trong khoảng 4 – 9.", "DialDigits");
        }

        if (multiplier <= 0m)
        {
            throw new DomainValidationException("Hệ số nhân công tơ (HSN) phải lớn hơn 0.", "Multiplier");
        }

        long delta;
        if (newIndex >= oldIndex)
        {
            delta = (long)newIndex - oldIndex;
        }
        else if (isRollover)
        {
            long rolloverLimit = 1;
            for (var i = 0; i < dialDigits; i++)
            {
                rolloverLimit *= 10;
            }

            if (oldIndex >= rolloverLimit || newIndex >= rolloverLimit)
            {
                throw new DomainValidationException(
                    $"Chỉ số công tơ vượt quá ngưỡng mặt {dialDigits} chữ số ({rolloverLimit - 1:N0}).",
                    "NewIndex");
            }

            delta = (rolloverLimit - oldIndex) + newIndex;
        }
        else
        {
            throw new DomainValidationException(
                "Chỉ số mới nhỏ hơn chỉ số cũ (chưa xác nhận quay vòng công tơ).",
                "NewIndex");
        }

        return (int)Math.Round(delta * multiplier, 0, MidpointRounding.AwayFromZero);
    }

    /// <summary>
    /// Gộp tổng sản lượng nhiều đoạn công tơ (thay công tơ giữa kỳ kết hợp quay vòng 10^k).
    /// </summary>
    public static int CalculateTotalConsumption(IReadOnlyList<MeterReadingSegment> segments)
    {
        if (segments is null || segments.Count == 0)
        {
            throw new DomainValidationException("Phải có ít nhất một đoạn chỉ số công tơ.", "MeterSegments");
        }

        var total = 0;
        foreach (var seg in segments)
        {
            total += CalculateConsumption(seg.OldIndex, seg.NewIndex, seg.DialDigits, seg.Multiplier, seg.IsRollover);
        }

        return total;
    }

    /// <summary>
    /// Tính tiền điện sinh hoạt bậc thang động (5 bậc QĐ 2892 hoặc 6 bậc QĐ 1279),
    /// hỗ trợ đa hộ (N_hộ), nội suy Pro-rata (tyLeNgay), truy thu/thoái hoàn và VAT.
    /// </summary>
    public static BillingCalculationResult CalculateResidentialTiered(
        int consumptionKwh,
        IReadOnlyList<TierRuleSpec> tiers,
        int householdCount = 1,
        decimal dayRatio = 1.0m,
        decimal vatPercent = 8.0m,
        decimal surchargeVnd = 0m,
        decimal refundVnd = 0m,
        string? labelPrefix = null)
    {
        if (consumptionKwh < 0)
        {
            throw new DomainValidationException("Sản lượng tiêu thụ không được âm.", "ConsumptionKwh");
        }

        if (householdCount < 1)
        {
            throw new DomainValidationException("Số hộ dùng chung phải >= 1.", "HouseholdCount");
        }

        if (dayRatio <= 0m)
        {
            throw new DomainValidationException("Tỷ lệ ngày Pro-rata phải lớn hơn 0.", "DayRatio");
        }

        if (vatPercent < 0m)
        {
            throw new DomainValidationException("Thuế suất VAT không được âm.", "VatPercent");
        }

        if (tiers is null || tiers.Count == 0)
        {
            throw new DomainValidationException("Danh sách bậc giá không được để trống.", "Tiers");
        }

        var lines = BuildResidentialTierLines(
            consumptionKwh,
            tiers,
            householdCount,
            dayRatio,
            labelPrefix,
            startingOrder: 1);

        var electricityTotal = lines.Sum(l => (decimal)l.LineAmountVnd);
        var subtotalDecimal = Math.Max(0m, electricityTotal + surchargeVnd - refundVnd);
        var subtotalVnd = decimal.ToInt64(Math.Round(subtotalDecimal, 0, MidpointRounding.AwayFromZero));
        var vatBasisPoints = (int)Math.Round(vatPercent * 100m, 0, MidpointRounding.AwayFromZero);
        var vatVnd = decimal.ToInt64(Math.Round(subtotalDecimal * vatPercent / 100m, 0, MidpointRounding.AwayFromZero));

        return new BillingCalculationResult(
            ConsumptionKwh: consumptionKwh,
            Lines: lines,
            SubtotalVnd: subtotalVnd,
            VatBasisPoints: vatBasisPoints,
            VatAmountVnd: vatVnd,
            TotalVnd: subtotalVnd + vatVnd);
    }

    /// <summary>
    /// Tính tiền điện ngoài sinh hoạt theo 3 khung giờ (QĐ 963/QĐ-BCT & QĐ 2892/QĐ-BCT).
    /// </summary>
    public static BillingCalculationResult CalculateThreeTimeSlot(
        int normalKwh,
        int offPeakKwh,
        int peakKwh,
        decimal normalPrice,
        decimal offPeakPrice,
        decimal peakPrice,
        decimal vatPercent = 8.0m,
        decimal surchargeVnd = 0m,
        decimal refundVnd = 0m)
    {
        if (normalKwh < 0 || offPeakKwh < 0 || peakKwh < 0)
        {
            throw new DomainValidationException("Sản lượng các khung giờ không được âm.", "TimeSlotUsage");
        }

        if (normalPrice < 0m || offPeakPrice < 0m || peakPrice < 0m)
        {
            throw new DomainValidationException("Đơn giá 3 khung giờ không được âm.", "UnitPrice");
        }

        var lines = BuildThreeSlotLines(
            normalKwh,
            offPeakKwh,
            peakKwh,
            normalPrice,
            offPeakPrice,
            peakPrice,
            labelPrefix: null,
            startingOrder: 1);

        var totalKwh = normalKwh + offPeakKwh + peakKwh;
        var electricityTotal = lines.Sum(l => (decimal)l.LineAmountVnd);
        var subtotalDecimal = Math.Max(0m, electricityTotal + surchargeVnd - refundVnd);
        var subtotalVnd = decimal.ToInt64(Math.Round(subtotalDecimal, 0, MidpointRounding.AwayFromZero));
        var vatBasisPoints = (int)Math.Round(vatPercent * 100m, 0, MidpointRounding.AwayFromZero);
        var vatVnd = decimal.ToInt64(Math.Round(subtotalDecimal * vatPercent / 100m, 0, MidpointRounding.AwayFromZero));

        return new BillingCalculationResult(
            ConsumptionKwh: totalKwh,
            Lines: lines,
            SubtotalVnd: subtotalVnd,
            VatBasisPoints: vatBasisPoints,
            VatAmountVnd: vatVnd,
            TotalVnd: subtotalVnd + vatVnd);
    }

    /// <summary>
    /// Tính tiền điện theo đơn giá phẳng (HCSN: Bệnh viện, Trường học, Chiếu sáng công cộng).
    /// </summary>
    public static BillingCalculationResult CalculateFlatRate(
        int consumptionKwh,
        decimal unitPrice,
        string description,
        decimal vatPercent = 8.0m,
        decimal surchargeVnd = 0m,
        decimal refundVnd = 0m)
    {
        if (consumptionKwh < 0 || unitPrice < 0m)
        {
            throw new DomainValidationException("Sản lượng và đơn giá không được âm.");
        }

        var lines = new List<InvoiceLineCalculation>();
        if (consumptionKwh > 0)
        {
            var amount = decimal.ToInt64(Math.Round(consumptionKwh * unitPrice, 0, MidpointRounding.AwayFromZero));
            lines.Add(new InvoiceLineCalculation(
                TierOrder: 1,
                TierDescription: description,
                FromKwh: 1,
                ToKwh: null,
                Kwh: consumptionKwh,
                UnitPriceVnd: decimal.ToInt64(Math.Round(unitPrice, 0, MidpointRounding.AwayFromZero)),
                LineAmountVnd: amount));
        }

        var electricityTotal = lines.Sum(l => (decimal)l.LineAmountVnd);
        var subtotalDecimal = Math.Max(0m, electricityTotal + surchargeVnd - refundVnd);
        var subtotalVnd = decimal.ToInt64(Math.Round(subtotalDecimal, 0, MidpointRounding.AwayFromZero));
        var vatBasisPoints = (int)Math.Round(vatPercent * 100m, 0, MidpointRounding.AwayFromZero);
        var vatVnd = decimal.ToInt64(Math.Round(subtotalDecimal * vatPercent / 100m, 0, MidpointRounding.AwayFromZero));

        return new BillingCalculationResult(
            ConsumptionKwh: consumptionKwh,
            Lines: lines,
            SubtotalVnd: subtotalVnd,
            VatBasisPoints: vatBasisPoints,
            VatAmountVnd: vatVnd,
            TotalVnd: subtotalVnd + vatVnd);
    }

    /// <summary>
    /// Thuật toán tổng quát tính tiền điện Electricity bill ProMax:
    /// gộp đoạn công tơ (quay vòng + thay CT), tách kỳ đổi giá theo số ngày, nội suy Pro-rata &amp; N_hộ,
    /// phân bổ đa mục đích 100%, tính 5 bậc / 6 bậc / 3 khung giờ / phẳng, cộng truy thu trừ thoái hoàn &amp; VAT.
    /// </summary>
    public static BillingCalculationResult CalculateAdvanced(AdvancedBillingRequest request)
    {
        if (request is null)
        {
            throw new DomainValidationException("Yêu cầu tính tiền điện không được để trống.");
        }

        if (request.HouseholdCount < 1)
        {
            throw new DomainValidationException("Số hộ dùng chung phải >= 1.", "HouseholdCount");
        }

        if (request.TariffSegments is null || request.TariffSegments.Count == 0)
        {
            throw new DomainValidationException("Phải có ít nhất một đoạn biểu giá hiệu lực.", "TariffSegments");
        }

        var totalKwh = CalculateTotalConsumption(request.MeterSegments);

        // Kiểm tra tổng tỷ lệ % đa mục đích ở mỗi đoạn hiệu lực phải bằng 100%
        foreach (var seg in request.TariffSegments)
        {
            if (seg.ToDate < seg.FromDate)
            {
                throw new DomainValidationException("Ngày kết thúc đoạn hiệu lực phải >= ngày bắt đầu.", "TariffSegments");
            }

            if (seg.StandardMonthDays <= 0)
            {
                throw new DomainValidationException("Số ngày tháng chuẩn phải > 0.", "TariffSegments");
            }

            if (seg.Allocations is null || seg.Allocations.Count == 0)
            {
                throw new DomainValidationException("Mỗi đoạn biểu giá phải có ít nhất một mục đích sử dụng.", "Purposes");
            }

            var pctSum = seg.Allocations.Sum(a => a.Percentage);
            if (pctSum != 100m || seg.Allocations.Any(a => a.Percentage <= 0m))
            {
                throw new DomainValidationException(
                    $"Tổng tỷ lệ phần trăm các mục đích sử dụng phải bằng 100% (hiện tại: {pctSum:0.##}%).",
                    "Purposes");
            }
        }

        var totalPeriodDays = request.TariffSegments.Sum(s => (s.ToDate.DayNumber - s.FromDate.DayNumber) + 1);
        var remainingPeriodKwh = totalKwh;
        // Các thanh ghi đo cho toàn kỳ. Chia phần còn lại để tổng mỗi khung giờ
        // vẫn đúng sau làm tròn, kể cả khi có cả mục đích giá phẳng.
        var usage = request.TariffSegments.SelectMany(s => s.Allocations)
            .Select(a => a.TimeSlotUsage).FirstOrDefault(u => u != null);
        var remainingNormal = usage?.NormalKwh ?? 0;
        var remainingLow = usage?.OffPeakKwh ?? 0;
        var unallocated = totalKwh;
        if (usage != null && (remainingNormal < 0 || remainingLow < 0 || usage.PeakKwh < 0 ||
            (long)remainingNormal + remainingLow + usage.PeakKwh != totalKwh))
            throw new DomainValidationException("Tổng ba khung giờ không khớp sản lượng công tơ.");

        static int Share(int part, int count, int total) => total == 0 ? 0 :
            (int)Math.Round((decimal)part * count / total, MidpointRounding.AwayFromZero);
        var allLines = new List<InvoiceLineCalculation>();
        var nextTierOrder = 1;

        for (var segIdx = 0; segIdx < request.TariffSegments.Count; segIdx++)
        {
            var seg = request.TariffSegments[segIdx];
            var segDays = (seg.ToDate.DayNumber - seg.FromDate.DayNumber) + 1;
            var isLastSeg = segIdx == request.TariffSegments.Count - 1;

            var segKwh = isLastSeg
                ? remainingPeriodKwh
                : (int)Math.Round(totalKwh * (decimal)segDays / totalPeriodDays, 0, MidpointRounding.AwayFromZero);
            segKwh = Math.Min(segKwh, remainingPeriodKwh);
            remainingPeriodKwh -= segKwh;

            var dayRatio = (decimal)segDays / seg.StandardMonthDays;
            var segPrefix = request.TariffSegments.Count > 1
                ? $"{seg.DecisionNumber} ({segDays} ngày)"
                : null;

            var remainingPurposeKwh = segKwh;
            for (var pIdx = 0; pIdx < seg.Allocations.Count; pIdx++)
            {
                var alloc = seg.Allocations[pIdx];
                var isLastPurpose = pIdx == seg.Allocations.Count - 1;
                var purposeKwh = isLastPurpose
                    ? remainingPurposeKwh
                    : (int)Math.Round(segKwh * alloc.Percentage / 100m, 0, MidpointRounding.AwayFromZero);
                purposeKwh = Math.Min(purposeKwh, remainingPurposeKwh);
                remainingPurposeKwh -= purposeKwh;

                var normal = Share(remainingNormal, purposeKwh, unallocated);
                var low = Share(remainingLow, purposeKwh - normal, unallocated - remainingNormal);
                remainingNormal -= normal;
                remainingLow -= low;
                unallocated -= purposeKwh;
                var combinedPrefix = BuildPrefix(segPrefix, seg.Allocations.Count > 1 ? $"{alloc.PurposeName} ({alloc.Percentage:0.##}%)" : null);

                IReadOnlyList<InvoiceLineCalculation> subLines = alloc.PricingMode switch
                {
                    TariffPricingMode.Tiered => BuildResidentialTierLines(
                        purposeKwh,
                        alloc.Tiers ?? throw new DomainValidationException("Thiếu danh sách bậc giá cho mục đích sinh hoạt."),
                        request.HouseholdCount,
                        dayRatio,
                        combinedPrefix,
                        nextTierOrder),

                    TariffPricingMode.ThreeTimeSlot => alloc.TimeSlotUsage is not null
                        ? BuildThreeSlotLines(
                            normal, low, purposeKwh - normal - low,
                            alloc.NormalPrice ?? 0m,
                            alloc.OffPeakPrice ?? 0m,
                            alloc.PeakPrice ?? 0m,
                            combinedPrefix,
                            nextTierOrder)
                        : BuildFlatLines(
                            purposeKwh,
                            alloc.NormalPrice ?? alloc.FlatPrice ?? 0m,
                            string.IsNullOrEmpty(combinedPrefix) ? alloc.PurposeName : $"{combinedPrefix} – {alloc.PurposeName}",
                            nextTierOrder),

                    _ => BuildFlatLines(
                        purposeKwh,
                        alloc.FlatPrice ?? alloc.NormalPrice ?? 0m,
                        string.IsNullOrEmpty(combinedPrefix) ? alloc.PurposeName : $"{combinedPrefix} – {alloc.PurposeName}",
                        nextTierOrder)
                };

                allLines.AddRange(subLines);
                nextTierOrder += subLines.Count;
            }
        }

        if (allLines.Sum(l => l.Kwh) != totalKwh)
            throw new DomainValidationException("Biểu giá không bao phủ hết sản lượng trong kỳ.");
        var lastSegment = request.TariffSegments[^1];
        var electricityTotal = allLines.Sum(l => (decimal)l.LineAmountVnd);
        var subtotalDecimal = Math.Max(0m, electricityTotal + request.SurchargeVnd - request.RefundVnd);
        var subtotalVnd = decimal.ToInt64(Math.Round(subtotalDecimal, 0, MidpointRounding.AwayFromZero));
        var vatBasisPoints = (int)Math.Round(lastSegment.VatPercent * 100m, 0, MidpointRounding.AwayFromZero);
        var vatVnd = decimal.ToInt64(Math.Round(subtotalDecimal * lastSegment.VatPercent / 100m, 0, MidpointRounding.AwayFromZero));

        return new BillingCalculationResult(
            ConsumptionKwh: totalKwh,
            Lines: allLines,
            SubtotalVnd: subtotalVnd,
            VatBasisPoints: vatBasisPoints,
            VatAmountVnd: vatVnd,
            TotalVnd: subtotalVnd + vatVnd);
    }

    private static List<InvoiceLineCalculation> BuildResidentialTierLines(
        int consumptionKwh,
        IReadOnlyList<TierRuleSpec> tiers,
        int householdCount,
        decimal dayRatio,
        string? labelPrefix,
        int startingOrder)
    {
        var lines = new List<InvoiceLineCalculation>();
        var remaining = consumptionKwh;
        var cumulativeFrom = 0;
        var order = startingOrder;

        foreach (var tier in tiers.OrderBy(t => t.TierOrder))
        {
            if (remaining <= 0)
            {
                break;
            }

            int tierKwh;
            int? toKwh;

            if (tier.QuotaKwh.HasValue)
            {
                var adjustedQuota = (int)Math.Round(tier.QuotaKwh.Value * householdCount * dayRatio, 0, MidpointRounding.AwayFromZero);
                tierKwh = Math.Min(remaining, Math.Max(0, adjustedQuota));
                toKwh = cumulativeFrom + adjustedQuota;
            }
            else
            {
                tierKwh = remaining;
                toKwh = null;
            }

            if (tierKwh > 0)
            {
                var lineAmount = decimal.ToInt64(Math.Round(tierKwh * tier.UnitPrice, 0, MidpointRounding.AwayFromZero));
                var desc = string.IsNullOrWhiteSpace(labelPrefix)
                    ? tier.Description
                    : $"{labelPrefix} · {tier.Description}";

                lines.Add(new InvoiceLineCalculation(
                    TierOrder: order++,
                    TierDescription: desc,
                    FromKwh: cumulativeFrom + 1,
                    ToKwh: toKwh,
                    Kwh: tierKwh,
                    UnitPriceVnd: decimal.ToInt64(Math.Round(tier.UnitPrice, 0, MidpointRounding.AwayFromZero)),
                    LineAmountVnd: lineAmount));
            }

            remaining -= tierKwh;
            if (toKwh.HasValue)
            {
                cumulativeFrom = toKwh.Value;
            }
        }

        return lines;
    }

    private static List<InvoiceLineCalculation> BuildThreeSlotLines(
        int normalKwh,
        int offPeakKwh,
        int peakKwh,
        decimal normalPrice,
        decimal offPeakPrice,
        decimal peakPrice,
        string? labelPrefix,
        int startingOrder)
    {
        var lines = new List<InvoiceLineCalculation>();
        var order = startingOrder;

        AddSlot("Giờ bình thường (BT)", normalKwh, normalPrice);
        AddSlot("Giờ thấp điểm (TĐ)", offPeakKwh, offPeakPrice);
        AddSlot("Giờ cao điểm (CĐ)", peakKwh, peakPrice);

        return lines;

        void AddSlot(string label, int kwh, decimal price)
        {
            if (kwh <= 0)
            {
                return;
            }

            var desc = string.IsNullOrWhiteSpace(labelPrefix) ? label : $"{labelPrefix} · {label}";
            var amount = decimal.ToInt64(Math.Round(kwh * price, 0, MidpointRounding.AwayFromZero));
            lines.Add(new InvoiceLineCalculation(
                TierOrder: order++,
                TierDescription: desc,
                FromKwh: 1,
                ToKwh: null,
                Kwh: kwh,
                UnitPriceVnd: decimal.ToInt64(Math.Round(price, 0, MidpointRounding.AwayFromZero)),
                LineAmountVnd: amount));
        }
    }

    private static List<InvoiceLineCalculation> BuildFlatLines(
        int kwh,
        decimal unitPrice,
        string description,
        int startingOrder)
    {
        if (kwh <= 0)
        {
            return [];
        }

        var amount = decimal.ToInt64(Math.Round(kwh * unitPrice, 0, MidpointRounding.AwayFromZero));
        return
        [
            new InvoiceLineCalculation(
                TierOrder: startingOrder,
                TierDescription: description,
                FromKwh: 1,
                ToKwh: null,
                Kwh: kwh,
                UnitPriceVnd: decimal.ToInt64(Math.Round(unitPrice, 0, MidpointRounding.AwayFromZero)),
                LineAmountVnd: amount)
        ];
    }

    private static string? BuildPrefix(string? left, string? right)
    {
        if (string.IsNullOrWhiteSpace(left)) return right;
        if (string.IsNullOrWhiteSpace(right)) return left;
        return $"{left} – {right}";
    }
}
