using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using DienChiNhanh.Core.Billing;
using DienChiNhanh.Core.Entities;
using DienChiNhanh.Data;
using DienChiNhanh.Data.Models;
using DienChiNhanh.Data.Services;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace DienChiNhanh.Tests;

public sealed class V5010FeatureTests
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    [Fact]
    public async Task PhoneValidation_RejectsMoreThan10DigitsOrNonDigits_AndAllows10Digits()
    {
        await using var scope = await SqlServerTestScope.CreateInitializedAsync();
        var customerService = new CustomerMeterService(scope.ContextFactory);
        var portalService = new CustomerPortalService(scope.ContextFactory);

        // 1. CustomerMeterService: 13 số -> DomainValidationException
        var tooLongEx = await Assert.ThrowsAsync<DomainValidationException>(() =>
            customerService.SaveAsync(new SaveCustomerMeterRequest(
                CustomerId: null,
                MeterId: null,
                CustomerCode: "PE01009981",
                FullName: "Nguyễn Văn Test",
                Address: "12 Phố Huế",
                MeterSerialNumber: "CT-2026-9981",
                StartYear: 2026,
                StartMonth: 11,
                InitialIndex: 0,
                CustomerType: CustomerType.Household,
                Phone: "0123456789222")));
        Assert.Equal("Phone", tooLongEx.FieldName);

        // 2. CustomerMeterService: chứa ký tự không phải chữ số -> DomainValidationException
        var nonDigitEx = await Assert.ThrowsAsync<DomainValidationException>(() =>
            customerService.SaveAsync(new SaveCustomerMeterRequest(
                CustomerId: null,
                MeterId: null,
                CustomerCode: "PE01009981",
                FullName: "Nguyễn Văn Test",
                Address: "12 Phố Huế",
                MeterSerialNumber: "CT-2026-9981",
                StartYear: 2026,
                StartMonth: 11,
                InitialIndex: 0,
                CustomerType: CustomerType.Household,
                Phone: "0912-345-67")));
        Assert.Equal("Phone", nonDigitEx.FieldName);

        // 3. CustomerMeterService: đúng 10 chữ số -> hợp lệ
        var created = await customerService.SaveAsync(new SaveCustomerMeterRequest(
            CustomerId: null,
            MeterId: null,
            CustomerCode: "PE01009981",
            FullName: "Nguyễn Văn Test",
            Address: "12 Phố Huế",
            MeterSerialNumber: "CT-2026-9981",
            StartYear: 2026,
            StartMonth: 11,
            InitialIndex: 0,
            CustomerType: CustomerType.Household,
            Phone: "0912345678"));
        Assert.Equal("0912345678", created.Phone);

        // 4. CustomerPortalService: từ chối > 10 số, chấp nhận 10 số
        var portalTooLong = await Assert.ThrowsAsync<DomainValidationException>(() =>
            portalService.SubmitRequestAsync(new SubmitCustomerRequestDto(
                CustomerCode: "PE01009981",
                RequestType: CustomerRequestType.BillingComplaint,
                ApplicantName: "Nguyễn Văn Test",
                Phone: "0123456789222",
                Address: "12 Phố Huế",
                Description: "Kiểm tra hóa đơn")));
        Assert.Equal("Phone", portalTooLong.FieldName);

        var okReq = await portalService.SubmitRequestAsync(new SubmitCustomerRequestDto(
            CustomerCode: "PE01009981",
            RequestType: CustomerRequestType.BillingComplaint,
            ApplicantName: "Nguyễn Văn Test",
            Phone: "0987654321",
            Address: "12 Phố Huế",
            Description: "Kiểm tra hóa đơn"));
        Assert.Equal("0987654321", okReq.Phone);
    }

    [Fact]
    public async Task AdminDeleteSubordinateUser_DeletesCustomerAndStaff_BlocksSelfAndLastAdmin()
    {
        await using var scope = await SqlServerTestScope.CreateInitializedAsync();
        var authService = new AuthService(scope.ContextFactory);
        var customerService = new CustomerMeterService(scope.ContextFactory);

        var users = await authService.GetAllUsersAsync();
        var adminUser = users.Single(u => u.Username == "admin");

        // 1. Tạo tài khoản nhân viên dưới quyền và tài khoản khách hàng gắn hộ mới
        var staff = await authService.SaveUserAsync(new SaveUserRequest(
            Id: null,
            Username: "nvtest5010",
            FullName: "Nhân Viên Test",
            Role: UserRole.MeterReader,
            Password: "User@2026"));

        var customerMeter = await customerService.SaveAsync(new SaveCustomerMeterRequest(
            CustomerId: null,
            MeterId: null,
            CustomerCode: "PE01009982",
            FullName: "Khách Hàng Xóa TK",
            Address: "88 Cầu Giấy",
            MeterSerialNumber: "CT-2026-9982",
            StartYear: 2026,
            StartMonth: 11,
            InitialIndex: 0,
            CustomerType: CustomerType.Household,
            AccountUsername: "khtest5010",
            AccountPassword: "User@2026",
            RequireCustomerAccount: true,
            Phone: "0912345670"));

        var khUser = (await authService.GetAllUsersAsync())
            .Single(u => u.Username == "khtest5010" && u.CustomerId == customerMeter.CustomerId);

        // 2. Admin xóa được cả tài khoản nhân viên lẫn tài khoản khách hàng
        await authService.DeleteUserAsync(staff.Id, adminUser.Id);
        await authService.DeleteUserAsync(khUser.Id, adminUser.Id);

        var afterDelete = await authService.GetAllUsersAsync();
        Assert.DoesNotContain(afterDelete, u => u.Id == staff.Id || u.Id == khUser.Id);

        // 3. Vẫn chặn tự xóa chính mình và chặn xóa Admin hoạt động cuối cùng
        await Assert.ThrowsAsync<DomainValidationException>(() =>
            authService.DeleteUserAsync(adminUser.Id, adminUser.Id));
        await Assert.ThrowsAsync<DomainValidationException>(() =>
            authService.DeleteUserAsync(adminUser.Id, staff.Id));
    }

    [Fact]
    public async Task GetPaidHistoryAsync_AndReceiptApi_ReturnAllPeriodsNewestFirst_WithCustomerIsolation()
    {
        await using var scope = await SqlServerTestScope.CreateInitializedAsync();
        var customerService = new CustomerMeterService(scope.ContextFactory);
        var readingService = new ReadingService(scope.ContextFactory);
        var invoiceService = new InvoiceService(scope.ContextFactory);
        var paymentService = new PaymentService(scope.ContextFactory);

        // Tạo 2 khách hàng A & B đều có tài khoản Customer gắn 1-1
        var custA = await customerService.SaveAsync(new SaveCustomerMeterRequest(
            CustomerId: null,
            MeterId: null,
            CustomerCode: "PE01009983",
            FullName: "Khách Hàng A",
            Address: "10 Nguyễn Trãi",
            MeterSerialNumber: "CT-2026-9983",
            StartYear: 2026,
            StartMonth: 10,
            InitialIndex: 100,
            CustomerType: CustomerType.Household,
            AccountUsername: "khachhang_a",
            AccountPassword: "User@2026",
            RequireCustomerAccount: true,
            Phone: "0901112233"));

        var custB = await customerService.SaveAsync(new SaveCustomerMeterRequest(
            CustomerId: null,
            MeterId: null,
            CustomerCode: "PE01009984",
            FullName: "Khách Hàng B",
            Address: "20 Nguyễn Trãi",
            MeterSerialNumber: "CT-2026-9984",
            StartYear: 2026,
            StartMonth: 10,
            InitialIndex: 50,
            CustomerType: CustomerType.Household,
            AccountUsername: "khachhang_b",
            AccountPassword: "User@2026",
            RequireCustomerAccount: true,
            Phone: "0904445566"));

        // A: 2 kỳ đã thanh toán (10/2026, 11/2026) + 1 kỳ chưa thanh toán (12/2026)
        var rA10 = await readingService.SaveDraftReadingAsync(custA.MeterId, 2026, 10, 220);
        var invA10 = await invoiceService.IssueAsync(rA10.Id);
        await paymentService.RecordFullPaymentAsync(invA10.InvoiceId, new DateTime(2026, 11, 2, 9, 15, 0), "CK T10", PaymentMethod.BankTransfer);

        var rA11 = await readingService.SaveDraftReadingAsync(custA.MeterId, 2026, 11, 370);
        var invA11 = await invoiceService.IssueAsync(rA11.Id);
        await paymentService.RecordFullPaymentAsync(invA11.InvoiceId, new DateTime(2026, 12, 3, 14, 30, 0), "CK T11", PaymentMethod.BankTransfer);

        var rA12 = await readingService.SaveDraftReadingAsync(custA.MeterId, 2026, 12, 500);
        var invA12Unpaid = await invoiceService.IssueAsync(rA12.Id);

        // B: 1 kỳ đã thanh toán (10/2026)
        var rB10 = await readingService.SaveDraftReadingAsync(custB.MeterId, 2026, 10, 180);
        var invB10 = await invoiceService.IssueAsync(rB10.Id);
        await paymentService.RecordFullPaymentAsync(invB10.InvoiceId, new DateTime(2026, 11, 5, 10, 0, 0), "CK B", PaymentMethod.BankTransfer);

        // Gán BankReferenceCode cho đơn T11 của A để kiểm tra mapping
        await using (var db = await scope.ContextFactory.CreateDbContextAsync())
        {
            var payA11 = await db.Payments.FirstAsync(p => p.InvoiceId == invA11.InvoiceId);
            payA11.BankReferenceCode = "SEPAY-REF-9983-11";
            await db.SaveChangesAsync();
        }

        // 1. Kiểm tra GetPaidHistoryAsync với Customer isolation & thứ tự PaidAt mới nhất trước
        var historyA = await invoiceService.GetPaidHistoryAsync(onlyCustomerId: custA.CustomerId);
        Assert.Equal(2, historyA.Count);
        Assert.Equal(invA11.InvoiceId, historyA[0].InvoiceId);
        Assert.Equal("SEPAY-REF-9983-11", historyA[0].BankReferenceCode);
        Assert.Equal(invA10.InvoiceId, historyA[1].InvoiceId);
        Assert.DoesNotContain(historyA, x => x.InvoiceId == invA12Unpaid.InvoiceId || x.InvoiceId == invB10.InvoiceId);

        var detailA11 = await invoiceService.GetDetailAsync(invA11.InvoiceId, onlyCustomerId: custA.CustomerId);
        Assert.NotNull(detailA11);
        Assert.Equal("SEPAY-REF-9983-11", detailA11!.BankReferenceCode);

        // 2. Kiểm tra API endpoints /api/invoices/paid-history và /api/v1/payments/{id}/receipt-html
        await using var factory = CreateApiFactory(scope);
        using var clientA = factory.CreateClient();
        var tokenA = await LoginAsync(clientA, "khachhang_a", "User@2026");
        clientA.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokenA);

        var apiHistory = await clientA.GetFromJsonAsync<List<PaidInvoiceHistoryItemDto>>("/api/invoices/paid-history", JsonOptions);
        Assert.NotNull(apiHistory);
        Assert.Equal(2, apiHistory!.Count);
        Assert.Equal(invA11.InvoiceNumber, apiHistory[0].InvoiceNumber);

        var receiptRes = await clientA.GetAsync($"/api/v1/payments/{invA11.InvoiceId}/receipt-html");
        Assert.Equal(HttpStatusCode.OK, receiptRes.StatusCode);
        var html = await receiptRes.Content.ReadAsStringAsync();
        Assert.Contains("GIẤY XÁC NHẬN THANH TOÁN TIỀN ĐIỆN", html);
        Assert.Contains("SEPAY-REF-9983-11", html);

        var unpaidReceiptRes = await clientA.GetAsync($"/api/v1/payments/{invA12Unpaid.InvoiceId}/receipt-html");
        Assert.Equal(HttpStatusCode.BadRequest, unpaidReceiptRes.StatusCode);

        var otherCustomerReceiptRes = await clientA.GetAsync($"/api/v1/payments/{invB10.InvoiceId}/receipt-html");
        Assert.False(otherCustomerReceiptRes.IsSuccessStatusCode);
    }

    [Fact]
    public void PaymentReceiptGenerator_GeneratesSignedA4ReceiptHtml_WithVerificationHashAndQr()
    {
        var data = new PaymentReceiptData(
            InvoiceId: 77,
            InvoiceNumber: "HD-202611-0077",
            InvoiceSeries: "1C26TĐL",
            TaxAuthorityCode: "CQT-202611-77",
            PeriodYear: 2026,
            PeriodMonth: 11,
            CustomerCode: "PE01007777",
            CustomerName: "Trần Minh Anh",
            CustomerAddress: "45 Lý Thường Kiệt, Hà Nội",
            CustomerType: CustomerType.Household,
            MeterSerialNumber: "CT-2026-7777",
            OldIndex: 1000,
            NewIndex: 1350,
            ConsumptionKwh: 350,
            SubtotalVnd: 853_100,
            VatBasisPoints: 800,
            VatAmountVnd: 68_248,
            TotalVnd: 921_348,
            PaidAmountVnd: 921_348,
            IssuedAt: new DateTime(2026, 12, 1, 8, 0, 0, DateTimeKind.Utc),
            PaidAt: new DateTime(2026, 12, 2, 9, 45, 30, DateTimeKind.Utc),
            PaymentMethod: PaymentMethod.BankTransfer,
            BankReferenceCode: "TPB-SEPAY-20261202-001",
            PaymentNote: "Thanh toán VietQR tự động",
            Lines:
            [
                new PaymentReceiptLine(1, "Bậc 1: 0–100 kWh", 0, 100, 100, 1901, 190_100),
                new PaymentReceiptLine(2, "Bậc 2: 101–200 kWh", 101, 200, 100, 2289, 228_900),
                new PaymentReceiptLine(3, "Bậc 3: 201–400 kWh", 201, 400, 150, 2894, 434_100)
            ]);

        var hash = PaymentReceiptGenerator.ComputeVerificationHash(data);
        Assert.Equal(64, hash.Length);

        var html = PaymentReceiptGenerator.GenerateReceiptHtml(data);
        Assert.Contains("GIẤY XÁC NHẬN THANH TOÁN TIỀN ĐIỆN", html);
        Assert.Contains("ĐÃ THANH TOÁN ĐỦ", html);
        Assert.Contains("HD-202611-0077", html);
        Assert.Contains("TPB-SEPAY-20261202-001", html);
        Assert.Contains("Chín trăm hai mươi mốt nghìn ba trăm bốn mươi tám đồng", html);
        Assert.Contains("<svg", html);
        Assert.Contains(hash, html);
        Assert.Contains("0346 902 527", html);
        Assert.Contains("FBU Hà Nội-31-DVH", html);
    }

    private static WebApplicationFactory<Program> CreateApiFactory(SqlServerTestScope scope)
    {
        var dynamicFactory = (DynamicAppDbContextFactory)scope.ContextFactory;
        return new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<DynamicAppDbContextFactory>();
                services.RemoveAll<IDbContextFactory<AppDbContext>>();
                services.AddSingleton(dynamicFactory);
                services.AddSingleton<IDbContextFactory<AppDbContext>>(dynamicFactory);
            });
        });
    }

    private static async Task<string> LoginAsync(HttpClient client, string username, string password)
    {
        var res = await client.PostAsJsonAsync("/api/v1/auth/login", new { username, password });
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var payload = await res.Content.ReadFromJsonAsync<JsonElement>(JsonOptions);
        return payload.GetProperty("token").GetString()!;
    }
}
