using DienChiNhanh.Core.Billing;
using DienChiNhanh.Core.Entities;
using DienChiNhanh.Data.Models;
using Microsoft.EntityFrameworkCore;

namespace DienChiNhanh.Data.Services;

/// <summary>
/// Use case tổng hợp số liệu điều hành, biểu đồ xu hướng 6 tháng và cảnh báo bất thường cho màn hình Tổng quan.
/// </summary>
public sealed class DashboardService
{
    private readonly IDbContextFactory<AppDbContext> _contextFactory;

    public DashboardService(IDbContextFactory<AppDbContext> contextFactory)
    {
        _contextFactory = contextFactory;
    }

    public async Task<DashboardOverviewDto> GetOverviewAsync(
        int year,
        int month,
        int trendMonths = 6,
        CancellationToken cancellationToken = default)
    {
        PeriodHelper.ValidatePeriod(year, month);
        if (trendMonths < 1 || trendMonths > 24)
        {
            trendMonths = 6;
        }

        await using var db = await _contextFactory.CreateDbContextAsync(cancellationToken);

        var activeCustomerCount = await db.Customers
            .AsNoTracking()
            .CountAsync(c => c.IsActive, cancellationToken);

        var activeMeters = await db.Meters
            .AsNoTracking()
            .Include(m => m.Customer)
            .Where(m => m.IsActive && m.Customer.IsActive)
            .ToListAsync(cancellationToken);

        var activeMeterCount = activeMeters.Count;

        var currentReadings = await db.MeterReadings
            .AsNoTracking()
            .Include(r => r.Meter)
                .ThenInclude(m => m.Customer)
            .Include(r => r.BillingPeriod)
            .Include(r => r.Invoice)
                .ThenInclude(i => i!.Payment)
            .Where(r => r.BillingPeriod.Year == year && r.BillingPeriod.Month == month)
            .ToListAsync(cancellationToken);

        var (prevYear, prevMonth) = PeriodHelper.GetPreviousPeriod(year, month);
        var prevReadingsMap = await db.MeterReadings
            .AsNoTracking()
            .Include(r => r.BillingPeriod)
            .Where(r => r.BillingPeriod.Year == prevYear && r.BillingPeriod.Month == prevMonth)
            .ToDictionaryAsync(r => r.MeterId, r => r.ConsumptionKwh, cancellationToken);

        // Xây dựng danh sách kỳ cho biểu đồ xu hướng (kết thúc tại kỳ đang chọn)
        var trendPeriods = new List<(int Year, int Month)>();
        var cursorYear = year;
        var cursorMonth = month;
        for (var i = 0; i < trendMonths; i++)
        {
            trendPeriods.Add((cursorYear, cursorMonth));
            (cursorYear, cursorMonth) = PeriodHelper.GetPreviousPeriod(cursorYear, cursorMonth);
        }
        trendPeriods.Reverse();

        var trendKeys = trendPeriods.Select(p => p.Year * 100 + p.Month).ToHashSet();
        var minKey = trendPeriods[0].Year * 100 + trendPeriods[0].Month;
        var maxKey = trendPeriods[^1].Year * 100 + trendPeriods[^1].Month;

        var trendInvoices = await db.Invoices
            .AsNoTracking()
            .Include(i => i.Payment)
            .Where(i => i.PeriodYear * 100 + i.PeriodMonth >= minKey &&
                        i.PeriodYear * 100 + i.PeriodMonth <= maxKey &&
                        i.InvoiceStatus != InvoiceStatus.Draft &&
                        i.InvoiceStatus != InvoiceStatus.PendingTaxCode &&
                        i.InvoiceStatus != InvoiceStatus.Adjusted)
            .ToListAsync(cancellationToken);

        var groupedByPeriod = trendInvoices
            .Where(i => trendKeys.Contains(i.PeriodYear * 100 + i.PeriodMonth))
            .GroupBy(i => (i.PeriodYear, i.PeriodMonth))
            .ToDictionary(g => g.Key, g => g.ToList());

        var monthlyTrend = new List<MonthlyTrendPointDto>(trendPeriods.Count);
        foreach (var (ty, tm) in trendPeriods)
        {
            if (groupedByPeriod.TryGetValue((ty, tm), out var periodInvs))
            {
                monthlyTrend.Add(new MonthlyTrendPointDto(
                    Year: ty,
                    Month: tm,
                    Label: PeriodHelper.FormatPeriod(ty, tm),
                    TotalKwh: periodInvs.Sum(i => (long)i.ConsumptionKwh),
                    ReceivableVnd: periodInvs.Sum(i => i.TotalVnd),
                    CollectedVnd: periodInvs.Sum(i => i.Payment?.AmountVnd ?? 0L),
                    InvoiceCount: periodInvs.Count));
            }
            else
            {
                monthlyTrend.Add(new MonthlyTrendPointDto(
                    Year: ty,
                    Month: tm,
                    Label: PeriodHelper.FormatPeriod(ty, tm),
                    TotalKwh: 0,
                    ReceivableVnd: 0,
                    CollectedVnd: 0,
                    InvoiceCount: 0));
            }
        }

        // Thống kê kỳ hiện tại
        var recordedReadingCount = currentReadings.Count;
        var draftReadingCount = currentReadings.Count(r =>
            r.Status == ReadingStatus.Draft &&
            (r.Invoice is null || r.Invoice.InvoiceStatus == InvoiceStatus.Draft));
        var currentInvoices = groupedByPeriod.TryGetValue((year, month), out var currentPeriodInvoices)
            ? currentPeriodInvoices
            : [];

        var issuedInvoiceCount = currentInvoices.Count;
        var paidInvoiceCount = currentInvoices.Count(i => i.Payment is not null);
        var unpaidInvoiceCount = issuedInvoiceCount - paidInvoiceCount;

        var totalKwh = currentReadings.Sum(r => (long)r.ConsumptionKwh);
        var totalReceivableVnd = currentInvoices.Sum(i => i.TotalVnd);
        var totalCollectedVnd = currentInvoices.Sum(i => i.Payment?.AmountVnd ?? 0L);
        var totalRemainingVnd = totalReceivableVnd - totalCollectedVnd;

        // Xây dựng cảnh báo thông minh theo mức độ ưu tiên
        var alerts = new List<DashboardAlertDto>();

        // 1. Tăng tiêu thụ bất thường (> 50% so với kỳ liền trước)
        foreach (var reading in currentReadings.OrderByDescending(r => r.ConsumptionKwh))
        {
            if (reading.ConsumptionKwh > 0 &&
                prevReadingsMap.TryGetValue(reading.MeterId, out var prevKwh) &&
                prevKwh > 0 &&
                reading.ConsumptionKwh > prevKwh * 1.5)
            {
                var pct = (int)Math.Round(((double)(reading.ConsumptionKwh - prevKwh) / prevKwh) * 100.0, MidpointRounding.AwayFromZero);
                alerts.Add(new DashboardAlertDto(
                    Kind: "SpikeAnomaly",
                    Severity: "danger",
                    Title: $"{reading.Meter.Customer.Code} tăng {pct}% sản lượng so với kỳ trước",
                    Description: $"{reading.Meter.Customer.FullName} dùng {CurrencyFormatter.FormatNumber(reading.ConsumptionKwh)} kWh (kỳ {PeriodHelper.FormatPeriod(prevYear, prevMonth)}: {CurrencyFormatter.FormatNumber(prevKwh)} kWh).",
                    CustomerCode: reading.Meter.Customer.Code,
                    TargetTab: reading.Invoice is null ? "readings" : "invoices",
                    ReadingId: reading.Id,
                    InvoiceId: reading.Invoice?.Id));
            }
        }

        // 2. Hộ đang hoạt động chưa ghi chỉ số trong kỳ
        var recordedMeterIds = currentReadings.Select(r => r.MeterId).ToHashSet();
        var eligibleUnrecordedCount = activeMeters.Count(m =>
            PeriodHelper.ComparePeriods(year, month, m.StartYear, m.StartMonth) >= 0 &&
            !recordedMeterIds.Contains(m.Id));

        if (eligibleUnrecordedCount > 0)
        {
            alerts.Add(new DashboardAlertDto(
                Kind: "Unrecorded",
                Severity: "info",
                Title: $"Còn {eligibleUnrecordedCount} công tơ chưa ghi chỉ số kỳ {PeriodHelper.FormatPeriod(year, month)}",
                Description: "Chuyển sang màn hình Ghi điện để nhập chỉ số mới cho các hộ còn lại.",
                CustomerCode: null,
                TargetTab: "readings",
                ReadingId: null,
                InvoiceId: null));
        }

        // 3. Chỉ số nháp chờ phát hành hóa đơn
        if (draftReadingCount > 0)
        {
            alerts.Add(new DashboardAlertDto(
                Kind: "DraftPending",
                Severity: "warning",
                Title: $"{draftReadingCount} bản nháp chỉ số đang chờ phát hành hóa đơn",
                Description: "Có thể phát hành từng phiếu hoặc dùng nút Phát hành tất cả nháp ở mục Hóa đơn.",
                CustomerCode: null,
                TargetTab: "invoices",
                ReadingId: null,
                InvoiceId: null));
        }

        // 4. Hóa đơn chưa thu tiền
        if (unpaidInvoiceCount > 0)
        {
            alerts.Add(new DashboardAlertDto(
                Kind: "UnpaidDebt",
                Severity: "danger",
                Title: $"{unpaidInvoiceCount} hóa đơn chưa thu ({CurrencyFormatter.FormatVnd(totalRemainingVnd)})",
                Description: "Theo dõi và xác nhận thu tiền đủ tại mục Hóa đơn & thu tiền.",
                CustomerCode: null,
                TargetTab: "invoices",
                ReadingId: null,
                InvoiceId: null));
        }

        // Top 5 hộ tiêu thụ cao nhất trong kỳ
        var topConsumers = currentReadings
            .OrderByDescending(r => r.ConsumptionKwh)
            .ThenBy(r => r.Meter.Customer.Code)
            .Take(5)
            .Select(r => new TopConsumerDto(
                CustomerCode: r.Invoice?.CustomerCodeSnapshot ?? r.Meter.Customer.Code,
                CustomerName: r.Invoice?.CustomerNameSnapshot ?? r.Meter.Customer.FullName,
                ConsumptionKwh: r.ConsumptionKwh,
                TotalVnd: r.Invoice?.TotalVnd,
                IsIssued: r.Invoice is not null &&
                          r.Invoice.InvoiceStatus != InvoiceStatus.Draft &&
                          r.Invoice.InvoiceStatus != InvoiceStatus.PendingTaxCode,
                IsPaid: r.Invoice?.Payment is not null))
            .ToList();

        return new DashboardOverviewDto(
            Year: year,
            Month: month,
            ActiveCustomerCount: activeCustomerCount,
            ActiveMeterCount: activeMeterCount,
            RecordedReadingCount: recordedReadingCount,
            DraftReadingCount: draftReadingCount,
            IssuedInvoiceCount: issuedInvoiceCount,
            PaidInvoiceCount: paidInvoiceCount,
            UnpaidInvoiceCount: unpaidInvoiceCount,
            TotalKwh: totalKwh,
            TotalReceivableVnd: totalReceivableVnd,
            TotalCollectedVnd: totalCollectedVnd,
            TotalRemainingVnd: totalRemainingVnd,
            MonthlyTrend: monthlyTrend,
            Alerts: alerts,
            TopConsumers: topConsumers);
    }
}
