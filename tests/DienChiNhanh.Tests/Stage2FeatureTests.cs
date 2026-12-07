using DienChiNhanh.Core.Billing;
using DienChiNhanh.Core.Entities;
using DienChiNhanh.Data.Models;
using DienChiNhanh.Data.Services;
using Microsoft.EntityFrameworkCore;

namespace DienChiNhanh.Tests;

public class Stage2FeatureTests
{
    [Fact]
    public async Task AuthService_SeedLoginManageAndLastAdminProtection_WorksEndToEnd()
    {
        await using var scope = await SqlServerTestScope.CreateInitializedAsync();
        var authService = new AuthService(scope.ContextFactory);

        // 6 tài khoản mẫu đã được seed (E1 - E6)
        var users = await authService.GetAllUsersAsync();
        Assert.Equal(6, users.Count);

        // Đăng nhập đúng & sai
        var admin = await authService.AuthenticateAsync("admin", "admin123");
        Assert.Equal(UserRole.Admin, admin.Role);

        await Assert.ThrowsAsync<DomainValidationException>(() =>
            authService.AuthenticateAsync("admin", "wrongpass"));

        // Chặn khóa tài khoản Admin duy nhất
        await Assert.ThrowsAsync<DomainValidationException>(() =>
            authService.SetUserActiveAsync(admin.Id, false));

        // Tạo nhân viên mới & đăng nhập thành công
        var created = await authService.SaveUserAsync(new SaveUserRequest(
            Id: null,
            Username: "nvmoi",
            FullName: "Nhân Viên Mới",
            Role: UserRole.Cashier,
            Password: "secret123"));

        var loggedIn = await authService.AuthenticateAsync("NVMOI", "secret123");
        Assert.Equal(created.Id, loggedIn.Id);
        Assert.Equal(UserRole.Cashier, loggedIn.Role);

        // Khóa tài khoản mới -> chặn đăng nhập
        await authService.SetUserActiveAsync(created.Id, false);
        await Assert.ThrowsAsync<DomainValidationException>(() =>
            authService.AuthenticateAsync("nvmoi", "secret123"));
    }

    [Fact]
    public async Task CustomerType_BusinessTariff_CalculatesIndependentlyFromHousehold()
    {
        await using var scope = await SqlServerTestScope.CreateInitializedAsync();
        var customerService = new CustomerMeterService(scope.ContextFactory);
        var tariffService = new TariffService(scope.ContextFactory);
        var readingService = new ReadingService(scope.ContextFactory);
        var invoiceService = new InvoiceService(scope.ContextFactory);

        // Tạo hộ Kinh doanh (cùng ngày 01/01/2026 với Sinh hoạt vẫn hợp lệ nhờ unique theo CustomerType + EffectiveFrom)
        var bizCustomer = await customerService.SaveAsync(new SaveCustomerMeterRequest(
            CustomerId: null,
            MeterId: null,
            CustomerCode: "KD001",
            FullName: "Cửa hàng Minh Khang",
            Address: "88 Nguyễn Trãi",
            MeterSerialNumber: "CT-KD-0001",
            StartYear: 2026,
            StartMonth: 1,
            InitialIndex: 200,
            CustomerType: CustomerType.Business));

        await tariffService.SaveAsync(new SaveTariffVersionRequest(
            Id: null,
            EffectiveFrom: new DateOnly(2026, 1, 1),
            SourceLabel: "Giá Kinh doanh minh họa",
            VatBasisPoints: 1000,
            Tiers:
            [
                new TariffTierSpec(1, 100, 3500),
                new TariffTierSpec(2, null, 4500)
            ],
            CustomerType: CustomerType.Business));

        var draft = await readingService.SaveDraftReadingAsync(bizCustomer.MeterId, 2026, 1, 320); // 120 kWh
        var issued = await invoiceService.IssueAsync(draft.Id);

        // 100 * 3500 + 20 * 4500 = 350.000 + 90.000 = 440.000; VAT 10% = 44.000 -> 484.000 đ
        Assert.Equal(CustomerType.Business, issued.CustomerTypeSnapshot);
        Assert.Equal(440000, issued.SubtotalVnd);
        Assert.Equal(44000, issued.VatAmountVnd);
        Assert.Equal(484000, issued.TotalVnd);
    }

    [Fact]
    public async Task MeterReplacement_MidPeriod_DeactivatesOldAndCarriesOverKwhToNewMeterInvoice()
    {
        await using var scope = await SqlServerTestScope.CreateInitializedAsync();
        var customerService = new CustomerMeterService(scope.ContextFactory);
        var readingService = new ReadingService(scope.ContextFactory);
        var invoiceService = new InvoiceService(scope.ContextFactory);

        var kh = Assert.Single(await customerService.SearchAsync("PE01001289"));

        // Đổi công tơ cho PE01001289 ngay trong kỳ 11/2026: cũ 12450 -> chốt 12600 (+150 kWh), mới đầu 10
        var replacement = await customerService.ReplaceMeterAsync(new ReplaceMeterRequest(
            OldMeterId: kh.MeterId,
            PeriodYear: 2026,
            PeriodMonth: 11,
            OldMeterFinalIndex: 12600,
            NewMeterSerialNumber: "CT-2026-NEW1",
            NewMeterInitialIndex: 10,
            Reason: "Hỏng màn hình LCD"));

        Assert.Equal(150, replacement.OldMeterKwh);

        // Ghi công tơ mới: 10 -> 210 (+200 kWh) + 150 kWh cũ = 350 kWh -> tổng tiền 921.348 đ
        var draftNew = await readingService.SaveDraftReadingAsync(replacement.NewMeterId, 2026, 11, 210);
        Assert.Equal(150, draftNew.CarryoverKwh);
        Assert.Equal(350, draftNew.ConsumptionKwh);

        var issued = await invoiceService.IssueAsync(draftNew.Id);
        Assert.Equal(150, issued.CarryoverKwh);
        Assert.Equal(350, issued.ConsumptionKwh);
        Assert.Equal(921_348, issued.TotalVnd);

        // Công tơ cũ đã ngừng hoạt động
        var allMeters = await customerService.SearchAsync("PE01001289");
        Assert.Equal(2, allMeters.Count);
        Assert.False(allMeters.Single(m => m.MeterId == kh.MeterId).MeterIsActive);
        Assert.True(allMeters.Single(m => m.MeterId == replacement.NewMeterId).MeterIsActive);
    }

    [Fact]
    public async Task ReadingService_ImportDraftReadingsAsync_SavesValidRowsAndReportsInvalidRows()
    {
        await using var scope = await SqlServerTestScope.CreateInitializedAsync();
        var readingService = new ReadingService(scope.ContextFactory);

        var rows = new List<ReadingImportRowInput>
        {
            new(2, "PE01001289", 12800),     // hợp lệ: 12450 -> 12800 (350 kWh)
            new(3, "CT-2026-1290", 5050),    // hợp lệ qua số sê-ri: 5000 -> 5050 (50 kWh)
            new(4, "PE01001296", 90000),     // lỗi: nhỏ hơn chỉ số cũ 99850
            new(5, "PE999999", 100)          // lỗi: không tồn tại
        };

        var result = await readingService.ImportDraftReadingsAsync(2026, 11, rows);
        Assert.Equal(2, result.ImportedCount);
        Assert.Equal(2, result.SkippedCount);
        Assert.Equal(2, result.Errors.Count);

        var entries = await readingService.GetEntriesForPeriodAsync(2026, 11);
        Assert.Equal(350, entries.Single(e => e.CustomerCode == "PE01001289").ConsumptionKwh);
        Assert.Equal(50, entries.Single(e => e.CustomerCode == "PE01001290").ConsumptionKwh);
        Assert.Null(entries.Single(e => e.CustomerCode == "PE01001296").NewIndex);
    }

    [Fact]
    public async Task PaymentAndAudit_RecordWithMethodAndAuditLog_PersistsCorrectly()
    {
        await using var scope = await SqlServerTestScope.CreateInitializedAsync();
        var readingService = new ReadingService(scope.ContextFactory);
        var invoiceService = new InvoiceService(scope.ContextFactory);
        var paymentService = new PaymentService(scope.ContextFactory);
        var auditService = new AuditService(scope.ContextFactory);

        var kh = Assert.Single(await readingService.GetEntriesForPeriodAsync(2026, 11, "PE01001289"));
        var draft = await readingService.SaveDraftReadingAsync(kh.MeterId, 2026, 11, 12800);
        var issued = await invoiceService.IssueAsync(draft.Id);

        var payment = await paymentService.RecordFullPaymentAsync(
            issued.InvoiceId,
            note: "CK VietQR #8899",
            paymentMethod: PaymentMethod.BankTransfer);
        Assert.Equal(PaymentMethod.BankTransfer, payment.PaymentMethod);

        var detail = await invoiceService.GetDetailAsync(issued.InvoiceId);
        Assert.NotNull(detail);
        Assert.Equal(PaymentMethod.BankTransfer, detail.PaymentMethod);
        Assert.Equal("CK VietQR #8899", detail.PaymentNote);

        await auditService.LogAsync(
            "thungan",
            "Lê Minh Thu Ngân",
            "Thu ngân",
            "Payment.Collect",
            "Payment",
            issued.InvoiceNumber,
            "Thu đủ 921.348 đ qua chuyển khoản.");

        var logs = await auditService.QueryAsync(searchText: issued.InvoiceNumber);
        var log = Assert.Single(logs);
        Assert.Equal("thungan", log.Username);
        Assert.Equal("Payment.Collect", log.Action);
    }
}
