using DienChiNhanh.Core.Billing;
using DienChiNhanh.Core.Entities;
using DienChiNhanh.Data;
using DienChiNhanh.Data.Services;
using Microsoft.EntityFrameworkCore;

namespace DienChiNhanh.Tests;

public class InvoiceIntegrationTests
{
    [Fact]
    public async Task SeedAndIssuePe01001289_12450To12800_Matches921348AndPersistsSnapshot()
    {
        await using var scope = await SqlServerTestScope.CreateInitializedAsync();
        var readingService = new ReadingService(scope.ContextFactory);
        var invoiceService = new InvoiceService(scope.ContextFactory);

        // 1. Seed ban đầu: PE01001289 có chỉ số đầu 12450, chưa có chỉ số & hóa đơn
        var entries = await readingService.GetEntriesForPeriodAsync(2026, 11, "PE01001289");
        var kh = Assert.Single(entries);
        Assert.Equal("PE01001289", kh.CustomerCode);
        Assert.Equal(12450, kh.OldIndex);
        Assert.Null(kh.ReadingId);
        Assert.Null(kh.InvoiceId);

        // 2. Nhập 12800 (350 kWh) -> lưu nháp -> xem trước theo QĐ 2892 (VAT 8%)
        var draft = await readingService.SaveDraftReadingAsync(kh.MeterId, 2026, 11, 12800);
        Assert.Equal(350, draft.ConsumptionKwh);
        Assert.Equal(ReadingStatus.Draft, draft.Status);

        var preview = await invoiceService.PreviewByReadingAsync(draft.Id);
        Assert.Equal(350, preview.ConsumptionKwh);
        Assert.Equal(853_100, preview.Calculation.SubtotalVnd);
        Assert.Equal(68_248, preview.Calculation.VatAmountVnd);
        Assert.Equal(921_348, preview.Calculation.TotalVnd);

        // 3. Phát hành hóa đơn
        var issued = await invoiceService.IssueAsync(draft.Id);
        Assert.Equal(921_348, issued.TotalVnd);
        Assert.Equal(3, issued.Lines.Count);

        // 4. Đọc lại từ DbContext mới hoàn toàn (giả lập đóng/mở ứng dụng)
        var reloaded = await invoiceService.GetDetailAsync(issued.InvoiceId);
        Assert.NotNull(reloaded);
        Assert.Equal(issued.InvoiceNumber, reloaded.InvoiceNumber);
        Assert.Equal("PE01001289", reloaded.CustomerCodeSnapshot);
        Assert.Equal("Nguyễn Hoàng Nam", reloaded.CustomerNameSnapshot);
        Assert.Equal(12450, reloaded.OldIndex);
        Assert.Equal(12800, reloaded.NewIndex);
        Assert.Equal(350, reloaded.ConsumptionKwh);
        Assert.Equal(853_100, reloaded.SubtotalVnd);
        Assert.Equal(68_248, reloaded.VatAmountVnd);
        Assert.Equal(921_348, reloaded.TotalVnd);
        Assert.Equal(100, reloaded.Lines[0].Kwh);
        Assert.Equal(100, reloaded.Lines[1].Kwh);
        Assert.Equal(150, reloaded.Lines[2].Kwh);

        await using var db = await scope.ContextFactory.CreateDbContextAsync();
        var readingInDb = await db.MeterReadings.AsNoTracking().SingleAsync(r => r.Id == draft.Id);
        Assert.Equal(ReadingStatus.Issued, readingInDb.Status);
        Assert.NotNull(readingInDb.IssuedAt);
    }

    [Fact]
    public async Task IssueAsync_TwiceOnSameReading_ThrowsAndKeepsSingleInvoice()
    {
        await using var scope = await SqlServerTestScope.CreateInitializedAsync();
        var readingService = new ReadingService(scope.ContextFactory);
        var invoiceService = new InvoiceService(scope.ContextFactory);

        var kh = Assert.Single(await readingService.GetEntriesForPeriodAsync(2026, 11, "PE01001289"));
        var draft = await readingService.SaveDraftReadingAsync(kh.MeterId, 2026, 11, 12800);

        await invoiceService.IssueAsync(draft.Id);
        await Assert.ThrowsAsync<DomainValidationException>(() => invoiceService.IssueAsync(draft.Id));

        await using var db = await scope.ContextFactory.CreateDbContextAsync();
        Assert.Equal(1, await db.Invoices.CountAsync(i => i.MeterReadingId == draft.Id));
    }

    [Fact]
    public async Task IssueAsync_WhenErrorOccursBeforeCommit_RollsBackInvoiceAndReadingStatus()
    {
        await using var scope = await SqlServerTestScope.CreateInitializedAsync();
        var readingService = new ReadingService(scope.ContextFactory);
        var invoiceService = new InvoiceService(scope.ContextFactory);

        var kh = Assert.Single(await readingService.GetEntriesForPeriodAsync(2026, 11, "PE01001289"));
        var draft = await readingService.SaveDraftReadingAsync(kh.MeterId, 2026, 11, 12800);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            invoiceService.IssueInternalAsync(
                draft.Id,
                beforeCommitHook: _ => throw new InvalidOperationException("Simulated failure")));

        await using var db = await scope.ContextFactory.CreateDbContextAsync();
        Assert.Equal(0, await db.Invoices.CountAsync());
        Assert.Equal(0, await db.InvoiceLines.CountAsync());

        var readingInDb = await db.MeterReadings.AsNoTracking().SingleAsync(r => r.Id == draft.Id);
        Assert.Equal(ReadingStatus.Draft, readingInDb.Status);
        Assert.Null(readingInDb.IssuedAt);
    }

    [Fact]
    public async Task InitializeAsync_CalledTwice_DoesNotDuplicateSeedData()
    {
        await using var scope = await SqlServerTestScope.CreateInitializedAsync();
        await DatabaseInitializer.InitializeAsync(scope.ContextFactory);

        await using var db = await scope.ContextFactory.CreateDbContextAsync();
        Assert.Equal(4, await db.Customers.CountAsync());
        Assert.Equal(2, await db.TariffVersions.CountAsync());
        Assert.Equal(0, await db.MeterReadings.CountAsync());
        Assert.Equal(0, await db.Invoices.CountAsync());
    }
}
