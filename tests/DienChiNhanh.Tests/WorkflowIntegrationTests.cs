using DienChiNhanh.Core.Billing;
using DienChiNhanh.Core.Entities;
using DienChiNhanh.Data.Models;
using DienChiNhanh.Data.Services;
using Microsoft.EntityFrameworkCore;

namespace DienChiNhanh.Tests;

public class WorkflowIntegrationTests
{
    [Fact]
    public async Task SaveDraftReading_MissingOrDraftPreviousPeriod_ReportsExactMissingPeriod()
    {
        await using var scope = await SqlServerTestScope.CreateInitializedAsync();
        var readingService = new ReadingService(scope.ContextFactory);

        var kh = Assert.Single(await readingService.GetEntriesForPeriodAsync(2026, 12, "PE01001289"));
        Assert.Contains("11/2026", kh.BlockingReason);

        var ex1 = await Assert.ThrowsAsync<DomainValidationException>(() =>
            readingService.SaveDraftReadingAsync(kh.MeterId, 2026, 12, 12900));
        Assert.Contains("11/2026", ex1.Message);

        // Nếu tháng 11/2026 mới chỉ là bản nháp (chưa phát hành), tháng 12/2026 vẫn bị chặn
        await readingService.SaveDraftReadingAsync(kh.MeterId, 2026, 11, 12800);
        var ex2 = await Assert.ThrowsAsync<DomainValidationException>(() =>
            readingService.SaveDraftReadingAsync(kh.MeterId, 2026, 12, 12900));
        Assert.Contains("11/2026", ex2.Message);
    }

    [Fact]
    public async Task PreviewAndIssue_MissingApplicableTariff_KeepsReadingAsDraftAndExplainsReason()
    {
        await using var scope = await SqlServerTestScope.CreateInitializedAsync();
        var customerService = new CustomerMeterService(scope.ContextFactory);
        var readingService = new ReadingService(scope.ContextFactory);
        var invoiceService = new InvoiceService(scope.ContextFactory);

        // Tạo hộ bắt đầu từ 04/2025 (trước ngày hiệu lực biểu giá seed 10/05/2025)
        var created = await customerService.SaveAsync(new SaveCustomerMeterRequest(
            CustomerId: null,
            MeterId: null,
            CustomerCode: "PE01000010",
            FullName: "Phạm Văn Mười",
            Address: "10 Đường Test",
            MeterSerialNumber: "CT-2025-0010",
            StartYear: 2025,
            StartMonth: 4,
            InitialIndex: 100));

        var draft = await readingService.SaveDraftReadingAsync(created.MeterId, 2025, 4, 150);

        var previewEx = await Assert.ThrowsAsync<DomainValidationException>(() =>
            invoiceService.PreviewByReadingAsync(draft.Id));
        Assert.Contains("04/2025", previewEx.Message);

        var issueEx = await Assert.ThrowsAsync<DomainValidationException>(() =>
            invoiceService.IssueAsync(draft.Id));
        Assert.Contains("04/2025", issueEx.Message);

        await using var db = await scope.ContextFactory.CreateDbContextAsync();
        var readingInDb = await db.MeterReadings.AsNoTracking().SingleAsync(r => r.Id == draft.Id);
        Assert.Equal(ReadingStatus.Draft, readingInDb.Status);
        Assert.Equal(0, await db.Invoices.CountAsync());
    }

    [Fact]
    public async Task Payment_RecordTwiceAndZeroVndInvoice_EnforcesSinglePaymentAndMarksZeroAsPaid()
    {
        await using var scope = await SqlServerTestScope.CreateInitializedAsync();
        var readingService = new ReadingService(scope.ContextFactory);
        var inspectionService = new InspectionService(scope.ContextFactory);
        var invoiceService = new InvoiceService(scope.ContextFactory);
        var paymentService = new PaymentService(scope.ContextFactory);

        var kh1 = Assert.Single(await readingService.GetEntriesForPeriodAsync(2026, 11, "PE01001289"));
        var kh2 = Assert.Single(await readingService.GetEntriesForPeriodAsync(2026, 11, "PE01001290"));

        // PE01001289: 12450 -> 12450 (0 kWh) -> cảnh báo phúc tra -> duyệt -> phát hành 0 đ
        var draftZero = await readingService.SaveDraftReadingAsync(kh1.MeterId, 2026, 11, 12450);
        Assert.Equal(ReadingApprovalStatus.AnomalyWarning, draftZero.ApprovalStatus);
        await Assert.ThrowsAsync<DomainValidationException>(() => invoiceService.IssueAsync(draftZero.Id));

        await inspectionService.ApproveReadingAsync(new ApproveReadingRequest(
            draftZero.Id,
            "nvkd01",
            FieldFindings: "Xác nhận hộ đi vắng 0 kWh"));

        var issuedZero = await invoiceService.IssueAsync(draftZero.Id);
        Assert.Equal(0, issuedZero.TotalVnd);
        Assert.False(issuedZero.IsPaid);

        var zeroPayment = await paymentService.RecordFullPaymentAsync(issuedZero.InvoiceId);
        Assert.Equal(0, zeroPayment.AmountVnd);

        var reloadedZero = await invoiceService.GetDetailAsync(issuedZero.InvoiceId);
        Assert.NotNull(reloadedZero);
        Assert.True(reloadedZero.IsPaid);

        // Thu lần 2 bị chặn
        await Assert.ThrowsAsync<DomainValidationException>(() =>
            paymentService.RecordFullPaymentAsync(issuedZero.InvoiceId));

        // PE01001290: 5000 -> 5050 (50 kWh * 1.901 = 95.050; VAT 8% = 7.604 -> 102.654 đ), thu 1 lần
        var draft50 = await readingService.SaveDraftReadingAsync(kh2.MeterId, 2026, 11, 5050);
        var issued50 = await invoiceService.IssueAsync(draft50.Id);
        var payment50 = await paymentService.RecordFullPaymentAsync(issued50.InvoiceId);
        Assert.Equal(102_654, payment50.AmountVnd);

        await Assert.ThrowsAsync<DomainValidationException>(() =>
            paymentService.RecordFullPaymentAsync(issued50.InvoiceId));

        await using var db = await scope.ContextFactory.CreateDbContextAsync();
        Assert.Equal(2, await db.Payments.CountAsync());
    }

    [Fact]
    public async Task SnapshotAndTariffLock_ChangingCustomerNameAndAddingTariffAfterIssue_PreservesOldInvoice()
    {
        await using var scope = await SqlServerTestScope.CreateInitializedAsync();
        var customerService = new CustomerMeterService(scope.ContextFactory);
        var tariffService = new TariffService(scope.ContextFactory);
        var readingService = new ReadingService(scope.ContextFactory);
        var inspectionService = new InspectionService(scope.ContextFactory);
        var invoiceService = new InvoiceService(scope.ContextFactory);

        // Phát hành PE01001289 kỳ 11/2026 (350 kWh = 921.348 đ)
        var kh = Assert.Single(await customerService.SearchAsync("PE01001289"));
        var draft1 = await readingService.SaveDraftReadingAsync(kh.MeterId, 2026, 11, 12800);
        var inv1 = await invoiceService.IssueAsync(draft1.Id);

        // Đổi tên và địa chỉ sau phát hành
        await customerService.SaveAsync(new SaveCustomerMeterRequest(
            CustomerId: kh.CustomerId,
            MeterId: kh.MeterId,
            CustomerCode: kh.CustomerCode,
            FullName: "Nguyễn Hoàng Nam (Đã đổi tên)",
            Address: "999 Địa chỉ mới",
            MeterSerialNumber: kh.MeterSerialNumber,
            StartYear: kh.StartYear,
            StartMonth: kh.StartMonth,
            InitialIndex: kh.InitialIndex));

        // Kiểm tra biểu giá QĐ 2892 (01/11/2026) đã bị khóa sửa
        var tariffs = await tariffService.GetAllAsync();
        var qd2892 = tariffs.First(t => t.EffectiveFrom == new DateOnly(2026, 11, 1));
        Assert.True(qd2892.IsLocked);

        await Assert.ThrowsAsync<DomainValidationException>(() =>
            tariffService.SaveAsync(new SaveTariffVersionRequest(
                Id: qd2892.Id,
                EffectiveFrom: qd2892.EffectiveFrom,
                SourceLabel: "Sửa lén",
                VatBasisPoints: 1000,
                Tiers: qd2892.Tiers)));

        // Tạo biểu giá mới từ 01/12/2026
        await tariffService.SaveAsync(new SaveTariffVersionRequest(
            Id: null,
            EffectiveFrom: new DateOnly(2026, 12, 1),
            SourceLabel: "Biểu giá điều chỉnh tháng 12/2026",
            VatBasisPoints: 1000,
            Tiers:
            [
                new TariffTierSpec(1, 50, 2200),
                new TariffTierSpec(2, null, 3500)
            ]));

        // Đọc lại hóa đơn kỳ 11/2026 -> giữ nguyên tên cũ, địa chỉ cũ và số tiền cũ
        var reloadedInv1 = await invoiceService.GetDetailAsync(inv1.InvoiceId);
        Assert.NotNull(reloadedInv1);
        Assert.Equal("Nguyễn Hoàng Nam", reloadedInv1.CustomerNameSnapshot);
        Assert.Equal("123 Đường Lê Lợi, Phường Bến Nghé, Quận 1", reloadedInv1.CustomerAddressSnapshot);
        Assert.Equal(921_348, reloadedInv1.TotalVnd);

        // Kỳ 12/2026 lấy chỉ số mới kỳ 11 (12800) làm chỉ số cũ, áp biểu giá mới 01/12/2026 (60 kWh giảm >30% -> cần duyệt phúc tra)
        var draft2 = await readingService.SaveDraftReadingAsync(kh.MeterId, 2026, 12, 12860); // 60 kWh
        Assert.Equal(12800, draft2.OldIndex);
        Assert.Equal(60, draft2.ConsumptionKwh);
        Assert.Equal(ReadingApprovalStatus.AnomalyWarning, draft2.ApprovalStatus);

        await inspectionService.ApproveReadingAsync(new ApproveReadingRequest(
            draft2.Id,
            "nvkd01",
            FieldFindings: "Hộ ít người dùng kỳ 12/2026"));

        var inv2 = await invoiceService.IssueAsync(draft2.Id);
        // 50*2200 + 10*3500 = 145.000; VAT 10% = 14.500 -> 159.500
        Assert.Equal(145_000, inv2.SubtotalVnd);
        Assert.Equal(14_500, inv2.VatAmountVnd);
        Assert.Equal(159_500, inv2.TotalVnd);
    }

    [Fact]
    public async Task ReportService_WithOnePaidAndOneUnpaidInvoice_ComputesExactTotalsAndFilters()
    {
        await using var scope = await SqlServerTestScope.CreateInitializedAsync();
        var readingService = new ReadingService(scope.ContextFactory);
        var invoiceService = new InvoiceService(scope.ContextFactory);
        var paymentService = new PaymentService(scope.ContextFactory);
        var reportService = new ReportService(scope.ContextFactory);
        var customerService = new CustomerMeterService(scope.ContextFactory);

        var kh1 = Assert.Single(await readingService.GetEntriesForPeriodAsync(2026, 11, "PE01001289"));
        var kh2 = Assert.Single(await readingService.GetEntriesForPeriodAsync(2026, 11, "PE01001290"));

        // PE01001289: 350 kWh = 921.348 đ -> Đã thu
        var d1 = await readingService.SaveDraftReadingAsync(kh1.MeterId, 2026, 11, 12800);
        var i1 = await invoiceService.IssueAsync(d1.Id);
        await paymentService.RecordFullPaymentAsync(i1.InvoiceId);

        // PE01001290: 50 kWh = 102.654 đ -> Chưa thu
        var d2 = await readingService.SaveDraftReadingAsync(kh2.MeterId, 2026, 11, 5050);
        var i2 = await invoiceService.IssueAsync(d2.Id);

        // Ngừng sử dụng PE01001290 sau khi có lịch sử không làm mất báo cáo
        await customerService.SetActiveAsync(kh2.MeterId, false);

        var allReport = await reportService.GetPeriodReportAsync(2026, 11, PeriodReportFilter.All);
        Assert.Equal(400, allReport.TotalKwh);
        Assert.Equal(1_024_002, allReport.TotalReceivableVnd);
        Assert.Equal(921_348, allReport.TotalCollectedVnd);
        Assert.Equal(102_654, allReport.TotalRemainingVnd);
        Assert.Equal(2, allReport.InvoiceCount);
        Assert.Equal(1, allReport.PaidCount);
        Assert.Equal(1, allReport.UnpaidCount);
        Assert.Equal(2, allReport.Rows.Count);

        var paidOnly = await reportService.GetPeriodReportAsync(2026, 11, PeriodReportFilter.Paid);
        var paidRow = Assert.Single(paidOnly.Rows);
        Assert.Equal("PE01001289", paidRow.CustomerCode);
        Assert.Equal(1_024_002, paidOnly.TotalReceivableVnd);
        Assert.Equal(102_654, paidOnly.TotalRemainingVnd);

        var unpaidOnly = await reportService.GetPeriodReportAsync(2026, 11, PeriodReportFilter.Unpaid);
        var unpaidRow = Assert.Single(unpaidOnly.Rows);
        Assert.Equal("PE01001290", unpaidRow.CustomerCode);
        Assert.Equal(i2.InvoiceNumber, unpaidRow.InvoiceNumber);
    }
}
