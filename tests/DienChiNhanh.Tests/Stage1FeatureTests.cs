using DienChiNhanh.Core.Entities;
using DienChiNhanh.Data.Services;
using Microsoft.EntityFrameworkCore;

namespace DienChiNhanh.Tests;

public class Stage1FeatureTests
{
    [Fact]
    public async Task DashboardService_GetOverviewAsync_ComputesTotalsTrendAndSpikeAlert()
    {
        await using var scope = await SqlServerTestScope.CreateInitializedAsync();
        var readingService = new ReadingService(scope.ContextFactory);
        var invoiceService = new InvoiceService(scope.ContextFactory);
        var paymentService = new PaymentService(scope.ContextFactory);
        var dashboardService = new DashboardService(scope.ContextFactory);

        var kh1 = Assert.Single(await readingService.GetEntriesForPeriodAsync(2026, 11, "PE01001289"));
        var kh2 = Assert.Single(await readingService.GetEntriesForPeriodAsync(2026, 11, "PE01001290"));

        // Kỳ 11/2026: PE01001289 dùng 100 kWh (12450 -> 12550), phát hành & thu đủ; PE01001290 dùng 50 kWh (5000 -> 5050), phát hành chưa thu
        var r1Nov = await readingService.SaveDraftReadingAsync(kh1.MeterId, 2026, 11, 12550);
        var inv1Nov = await invoiceService.IssueAsync(r1Nov.Id);
        await paymentService.RecordFullPaymentAsync(inv1Nov.InvoiceId);

        var r2Nov = await readingService.SaveDraftReadingAsync(kh2.MeterId, 2026, 11, 5050);
        await invoiceService.IssueAsync(r2Nov.Id);

        // Kỳ 12/2026: PE01001289 tăng vọt 180 kWh (12550 -> 12730, +80% > 50% so với 100 kWh) -> phải sinh cảnh báo SpikeAnomaly
        await readingService.SaveDraftReadingAsync(kh1.MeterId, 2026, 12, 12730);

        var decOverview = await dashboardService.GetOverviewAsync(2026, 12, trendMonths: 6);
        Assert.Equal(4, decOverview.ActiveCustomerCount);
        Assert.Equal(4, decOverview.ActiveMeterCount);
        Assert.Equal(1, decOverview.RecordedReadingCount);
        Assert.Equal(1, decOverview.DraftReadingCount);
        Assert.Equal(180, decOverview.TotalKwh);
        Assert.Equal(6, decOverview.MonthlyTrend.Count);

        var novTrend = decOverview.MonthlyTrend.Single(t => t.Year == 2026 && t.Month == 11);
        Assert.Equal(150, novTrend.TotalKwh);
        Assert.Equal(2, novTrend.InvoiceCount);
        Assert.Equal(inv1Nov.TotalVnd, novTrend.CollectedVnd);

        Assert.Contains(decOverview.Alerts, a => a.Kind == "SpikeAnomaly" && a.CustomerCode == "PE01001289");
        Assert.Contains(decOverview.Alerts, a => a.Kind == "DraftPending");
        Assert.Contains(decOverview.Alerts, a => a.Kind == "Unrecorded");

        var top = Assert.Single(decOverview.TopConsumers);
        Assert.Equal("PE01001289", top.CustomerCode);
        Assert.Equal(180, top.ConsumptionKwh);
        Assert.False(top.IsIssued);
    }

    [Fact]
    public async Task InvoiceService_IssueAllDraftsInPeriodAsync_IssuesAllDraftsAndSkipsIssued()
    {
        await using var scope = await SqlServerTestScope.CreateInitializedAsync();
        var readingService = new ReadingService(scope.ContextFactory);
        var invoiceService = new InvoiceService(scope.ContextFactory);

        var entries = await readingService.GetEntriesForPeriodAsync(2026, 11);
        var kh1 = entries.Single(e => e.CustomerCode == "PE01001289");
        var kh2 = entries.Single(e => e.CustomerCode == "PE01001290");
        var kh3 = entries.Single(e => e.CustomerCode == "PE01001296");

        // Ghi nháp 3 hộ sinh hoạt: PE01001289 (350 kWh = 921.348 đ), PE01001290 (50 kWh = 102.654 đ), PE01001296 (100 kWh = 205.308 đ)
        var d1 = await readingService.SaveDraftReadingAsync(kh1.MeterId, 2026, 11, 12800);
        await readingService.SaveDraftReadingAsync(kh2.MeterId, 2026, 11, 5050);
        await readingService.SaveDraftReadingAsync(kh3.MeterId, 2026, 11, 99950);

        // Phát hành riêng PE01001289 trước
        await invoiceService.IssueAsync(d1.Id);

        // Phát hành hàng loạt phần còn lại -> chỉ phát hành 2 hộ (102.654 + 205.308 = 307.962 đ)
        var batch1 = await invoiceService.IssueAllDraftsInPeriodAsync(2026, 11);
        Assert.Equal(2, batch1.IssuedCount);
        Assert.Equal(0, batch1.FailedCount);
        Assert.Equal(307_962, batch1.TotalIssuedVnd);
        Assert.Empty(batch1.Errors);

        await using var db = await scope.ContextFactory.CreateDbContextAsync();
        Assert.Equal(3, await db.Invoices.CountAsync());
        Assert.Equal(3, await db.MeterReadings.CountAsync(r => r.Status == ReadingStatus.Issued));

        // Gọi lần 2 không phát sinh thêm hóa đơn nào
        var batch2 = await invoiceService.IssueAllDraftsInPeriodAsync(2026, 11);
        Assert.Equal(0, batch2.IssuedCount);
        Assert.Equal(0, batch2.FailedCount);
    }
}
