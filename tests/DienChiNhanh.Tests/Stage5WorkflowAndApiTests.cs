using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using DienChiNhanh.Core.Billing;
using DienChiNhanh.Core.Entities;
using DienChiNhanh.Core.Security;
using DienChiNhanh.Data;
using DienChiNhanh.Data.Models;
using DienChiNhanh.Data.Services;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace DienChiNhanh.Tests;

public sealed class Stage5WorkflowAndApiTests
{
    private const string WebhookSecret = "test-only-hmac-key-7c227a3c14a3";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    [Fact]
    public async Task TC01_LoginLockout_FiveWrongAttemptsReturns423_AndRefreshTokenWorks()
    {
        await using var scope = await SqlServerTestScope.CreateInitializedAsync();
        await using var factory = CreateApiFactory(scope);
        using var client = factory.CreateClient();

        // 4 lần sai mật khẩu -> 400 BadRequest
        for (var i = 1; i <= 4; i++)
        {
            var res = await client.PostAsJsonAsync("/api/v1/auth/login", new { username = "ghidien", password = "wrong-password" });
            Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        }

        // Lần thứ 5 sai -> khóa 15 phút -> 423 Locked
        var fifthRes = await client.PostAsJsonAsync("/api/v1/auth/login", new { username = "ghidien", password = "wrong-password" });
        Assert.Equal(HttpStatusCode.Locked, fifthRes.StatusCode);

        // Ngay cả nhập đúng mật khẩu khi đang khóa cũng phải 423 Locked
        var blockedRightRes = await client.PostAsJsonAsync("/api/v1/auth/login", new { username = "ghidien", password = "123456" });
        Assert.Equal(HttpStatusCode.Locked, blockedRightRes.StatusCode);

        // Kiểm tra AuditLog có bản ghi khóa tài khoản
        var adminLogin = await LoginAsync(client, "admin", "admin123");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminLogin.Token);
        var logs = await client.GetFromJsonAsync<List<AuditLogDto>>("/api/v1/audit-logs?action=Auth.AccountLocked", JsonOptions);
        Assert.NotNull(logs);
        Assert.NotEmpty(logs!);

        // Kiểm tra Refresh Token hoạt động
        var refreshRes = await client.PostAsJsonAsync("/api/v1/auth/refresh", new { refreshToken = adminLogin.RefreshToken });
        Assert.Equal(HttpStatusCode.OK, refreshRes.StatusCode);
        var refreshedPayload = await refreshRes.Content.ReadFromJsonAsync<JsonElement>(JsonOptions);
        Assert.False(string.IsNullOrWhiteSpace(refreshedPayload.GetProperty("token").GetString()));
    }

    [Fact]
    public async Task TC02_RbacMatrix_EnforcesSixRolesAcrossV1Endpoints()
    {
        await using var scope = await SqlServerTestScope.CreateInitializedAsync();
        await using var factory = CreateApiFactory(scope);

        using var meterClient = factory.CreateClient();
        var meterLogin = await LoginAsync(meterClient, "ghidien", "123456");
        meterClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", meterLogin.Token);

        Assert.Equal(HttpStatusCode.Forbidden,
            (await meterClient.PostAsJsonAsync("/api/v1/billing/publish", new PublishEInvoicesRequest(2026, 11), JsonOptions)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await meterClient.GetAsync("/api/v1/audit-logs")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await meterClient.PostAsJsonAsync("/api/v1/cutoffs/1/approve", new { })).StatusCode);

        using var clerkClient = factory.CreateClient();
        var clerkLogin = await LoginAsync(clerkClient, "nvkd01", "123456");
        clerkClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", clerkLogin.Token);

        Assert.Equal(HttpStatusCode.Forbidden,
            (await clerkClient.PostAsJsonAsync("/api/v1/payments/counter", new { invoiceId = 1 })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await clerkClient.PostAsJsonAsync("/api/v1/cutoffs/1/approve", new { })).StatusCode);

        using var directorClient = factory.CreateClient();
        var directorLogin = await LoginAsync(directorClient, "giamdoc", "123456");
        directorClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", directorLogin.Token);

        Assert.Equal(HttpStatusCode.OK,
            (await directorClient.GetAsync("/api/v1/reports/vat-aging?year=2026&month=10")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await directorClient.GetAsync("/api/v1/audit-logs")).StatusCode);

        using var customerClient = factory.CreateClient();
        var customerLogin = await LoginAsync(customerClient, "khachhang", "123456");
        customerClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", customerLogin.Token);

        Assert.Equal(HttpStatusCode.Forbidden,
            (await customerClient.GetAsync("/api/v1/customers")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await customerClient.GetAsync("/api/v1/reports/vat-aging?year=2026&month=10")).StatusCode);
    }

    [Fact]
    public async Task TC03_MultiPurposeContract_Requires100PercentSum()
    {
        await using var scope = await SqlServerTestScope.CreateInitializedAsync();
        await using var factory = CreateApiFactory(scope);
        using var client = factory.CreateClient();

        var login = await LoginAsync(client, "nvkd01", "123456");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login.Token);

        var catalog = await client.GetFromJsonAsync<CatalogOverviewDto>("/api/v1/catalog", JsonOptions);
        var customers = await client.GetFromJsonAsync<List<CustomerMeterDto>>("/api/v1/customers?searchText=PE01001295", JsonOptions);
        var kh = Assert.Single(customers!);

        var shGroup = catalog!.TariffGroups.First(g => g.Code == "SH");
        var kdGroup = catalog.TariffGroups.First(g => g.Code == "KD_KHAC");

        // Tổng tỷ lệ 90% -> bị chặn 400 BadRequest
        var badRes = await client.PostAsJsonAsync("/api/v1/contracts", new SaveContractRequest(
            Id: null,
            CustomerId: kh.CustomerId,
            ContractNumber: "HD-ERR-001",
            ReadingRouteId: catalog.Routes.First().Id,
            HouseholdCount: 1,
            VoltageLevel: VoltageLevel.Low,
            Status: ContractStatus.Active,
            SignedDate: new DateOnly(2026, 10, 1),
            ServiceAddress: kh.Address,
            Purposes:
            [
                new ContractPurposeInput(shGroup.Id, 60m),
                new ContractPurposeInput(kdGroup.Id, 30m)
            ]), JsonOptions);
        Assert.Equal(HttpStatusCode.BadRequest, badRes.StatusCode);

        // Tổng tỷ lệ 100% (70% SH + 30% KD) -> 200 OK
        var okRes = await client.PostAsJsonAsync("/api/v1/contracts", new SaveContractRequest(
            Id: null,
            CustomerId: kh.CustomerId,
            ContractNumber: "HD-OK-001",
            ReadingRouteId: catalog.Routes.First().Id,
            HouseholdCount: 1,
            VoltageLevel: VoltageLevel.Low,
            Status: ContractStatus.Active,
            SignedDate: new DateOnly(2026, 10, 1),
            ServiceAddress: kh.Address,
            Purposes:
            [
                new ContractPurposeInput(shGroup.Id, 70m),
                new ContractPurposeInput(kdGroup.Id, 30m)
            ]), JsonOptions);
        Assert.Equal(HttpStatusCode.OK, okRes.StatusCode);
        var saved = await okRes.Content.ReadFromJsonAsync<ContractDto>(JsonOptions);
        Assert.NotNull(saved);
        Assert.Equal(2, saved!.Purposes.Count);
    }

    [Fact]
    public async Task TC04_And_TC20_OfflineBatchSync_IsIdempotentFast_AndSqlInjectionSafe()
    {
        await using var scope = await SqlServerTestScope.CreateInitializedAsync();
        await using var factory = CreateApiFactory(scope);
        using var client = factory.CreateClient();

        var login = await LoginAsync(client, "ghidien", "123456");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login.Token);

        // TC20: Kiểm tra SQL Injection vào bộ lọc tìm kiếm
        var sqliRes = await client.GetAsync("/api/v1/customers?searchText=' OR 1=1;--");
        Assert.Equal(HttpStatusCode.OK, sqliRes.StatusCode);
        var sqliItems = await sqliRes.Content.ReadFromJsonAsync<List<CustomerMeterDto>>(JsonOptions);
        Assert.NotNull(sqliItems);
        Assert.Empty(sqliItems!);

        var clerkClient = factory.CreateClient();
        var clerkLogin = await LoginAsync(clerkClient, "nvkd01", "123456");
        clerkClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", clerkLogin.Token);
        for (var i = 1; i <= 6; i++)
        {
            var createRes = await clerkClient.PostAsJsonAsync("/api/v1/customers", new SaveCustomerMeterRequest(
                CustomerId: null,
                MeterId: null,
                CustomerCode: $"PE0100130{i}",
                FullName: $"Khách hàng Batch {i}",
                Address: $"Số {i} Đường Điện Biên Phủ",
                MeterSerialNumber: $"CT-2026-130{i}",
                StartYear: 2026,
                StartMonth: 11,
                InitialIndex: 1000,
                CustomerType: CustomerType.Household), JsonOptions);
            Assert.Equal(HttpStatusCode.OK, createRes.StatusCode);
        }

        var customers = await client.GetFromJsonAsync<List<CustomerMeterDto>>("/api/v1/customers?activeOnly=true", JsonOptions);
        Assert.NotNull(customers);
        Assert.True(customers!.Count >= 10);

        var batchItems = customers.Select(c => new BatchReadingItem(
            MeterId: c.MeterId,
            NewIndex: c.InitialIndex + 90)).ToList();

        var sw = Stopwatch.StartNew();
        var sync1Res = await client.PostAsJsonAsync("/api/v1/readings/batch", new BatchReadingSyncRequest(2026, 11, batchItems), JsonOptions);
        sw.Stop();
        Assert.Equal(HttpStatusCode.OK, sync1Res.StatusCode);
        Assert.True(sw.ElapsedMilliseconds < 5000);
        var sync1 = await sync1Res.Content.ReadFromJsonAsync<BatchReadingSyncResult>(JsonOptions);
        Assert.NotNull(sync1);
        Assert.True(sync1!.SavedCount + sync1.AnomalyCount == batchItems.Count);

        // Gửi lại đúng batch lần 2 -> không nhân đôi, SkippedCount == batchItems.Count
        var sync2Res = await client.PostAsJsonAsync("/api/v1/readings/batch", new BatchReadingSyncRequest(2026, 11, batchItems), JsonOptions);
        Assert.Equal(HttpStatusCode.OK, sync2Res.StatusCode);
        var sync2 = await sync2Res.Content.ReadFromJsonAsync<BatchReadingSyncResult>(JsonOptions);
        Assert.NotNull(sync2);
        Assert.Equal(0, sync2!.SavedCount);
        Assert.Equal(batchItems.Count, sync2.SkippedCount);
    }

    [Fact]
    public async Task TC06_And_TC07_AnomalyOver30Percent_BlocksBillingUntilInspectedAndApproved()
    {
        await using var scope = await SqlServerTestScope.CreateInitializedAsync();
        await using var factory = CreateApiFactory(scope);
        using var meterClient = factory.CreateClient();
        using var clerkClient = factory.CreateClient();

        var meterLogin = await LoginAsync(meterClient, "ghidien", "123456");
        meterClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", meterLogin.Token);
        var clerkLogin = await LoginAsync(clerkClient, "nvkd01", "123456");
        clerkClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", clerkLogin.Token);

        var kh = Assert.Single((await clerkClient.GetFromJsonAsync<List<CustomerMeterDto>>("/api/v1/customers?searchText=PE01001290", JsonOptions))!);

        // Kỳ nền 11/2026 (StartPeriod của PE01001290): 100 kWh -> phát hành để khóa làm kỳ gốc
        var baseReadRes = await meterClient.PostAsJsonAsync("/api/v1/readings/advanced",
            new SaveAdvancedReadingRequest(kh.MeterId, 2026, 11, kh.InitialIndex + 100), JsonOptions);
        Assert.Equal(HttpStatusCode.OK, baseReadRes.StatusCode);
        var baseDraft = await (await clerkClient.PostAsJsonAsync("/api/v1/billing/run-draft",
            new RunDraftBillingRequest(2026, 11), JsonOptions)).Content.ReadFromJsonAsync<DraftBillingResultDto>(JsonOptions);
        var baseInvoiceId = Assert.Single(baseDraft!.InvoiceIds);
        await clerkClient.PostAsJsonAsync("/api/v1/billing/publish",
            new PublishEInvoicesRequest(2026, 11, [baseInvoiceId]), JsonOptions);

        // Kỳ 12/2026: tăng đột biến thêm 400 kWh (+300% so với 100 kWh) -> bị gắn AnomalyWarning
        var anomalyRes = await meterClient.PostAsJsonAsync("/api/v1/readings/advanced",
            new SaveAdvancedReadingRequest(kh.MeterId, 2026, 12, kh.InitialIndex + 500), JsonOptions);
        Assert.Equal(HttpStatusCode.OK, anomalyRes.StatusCode);
        var anomalyJson = await anomalyRes.Content.ReadFromJsonAsync<JsonElement>(JsonOptions);
        var readingId = anomalyJson.GetProperty("readingId").GetInt32();
        Assert.Equal(nameof(ReadingApprovalStatus.AnomalyWarning), anomalyJson.GetProperty("approvalStatus").GetString());

        // Chạy tính nháp kỳ 12/2026 -> bị chặn vì chưa duyệt bất thường
        var draftBlockedRes = await clerkClient.PostAsJsonAsync("/api/v1/billing/run-draft",
            new RunDraftBillingRequest(2026, 12), JsonOptions);
        Assert.Equal(HttpStatusCode.OK, draftBlockedRes.StatusCode);
        var draftBlocked = await draftBlockedRes.Content.ReadFromJsonAsync<DraftBillingResultDto>(JsonOptions);
        Assert.Equal(0, draftBlocked!.CreatedCount);
        Assert.NotEmpty(draftBlocked.Warnings);

        // Lập phiếu phúc tra & phê duyệt chỉ số
        var ticketRes = await meterClient.PostAsJsonAsync("/api/v1/readings/inspections",
            new CreateInspectionTicketRequest(readingId, "Tăng sản lượng 300% so với kỳ trước", "ghidien"), JsonOptions);
        Assert.Equal(HttpStatusCode.OK, ticketRes.StatusCode);

        var approveRes = await clerkClient.PostAsJsonAsync($"/api/v1/readings/{readingId}/approve",
            new { confirmedNewIndex = kh.InitialIndex + 480, fieldFindings = "Khách hàng dùng thêm máy lạnh, đã chụp ảnh công tơ." }, JsonOptions);
        Assert.Equal(HttpStatusCode.OK, approveRes.StatusCode);

        // Chạy tính nháp lại kỳ 12/2026 -> tạo thành công
        var draftOkRes = await clerkClient.PostAsJsonAsync("/api/v1/billing/run-draft",
            new RunDraftBillingRequest(2026, 12), JsonOptions);
        Assert.Equal(HttpStatusCode.OK, draftOkRes.StatusCode);
        var draftOk = await draftOkRes.Content.ReadFromJsonAsync<DraftBillingResultDto>(JsonOptions);
        Assert.True(draftOk!.CreatedCount >= 1);
    }

    [Fact]
    public async Task TC15_To_TC18_EInvoiceTaxRetry_NoDuplicateOriginal_VietQrWebhookAndReconcile()
    {
        await using var scope = await SqlServerTestScope.CreateInitializedAsync();
        await using var factory = CreateApiFactory(scope);
        using var clerkClient = factory.CreateClient();
        using var cashierClient = factory.CreateClient();
        using var anonClient = factory.CreateClient();

        var clerkLogin = await LoginAsync(clerkClient, "nvkd01", "123456");
        clerkClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", clerkLogin.Token);
        var cashierLogin = await LoginAsync(cashierClient, "thungan", "123456");
        cashierClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", cashierLogin.Token);

        var kh = Assert.Single((await clerkClient.GetFromJsonAsync<List<CustomerMeterDto>>("/api/v1/customers?searchText=PE01001289", JsonOptions))!);

        // Ghi chỉ số kỳ 11/2026
        using var meterClient = factory.CreateClient();
        var meterLogin = await LoginAsync(meterClient, "ghidien", "123456");
        meterClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", meterLogin.Token);
        await meterClient.PostAsJsonAsync("/api/v1/readings/advanced",
            new SaveAdvancedReadingRequest(kh.MeterId, 2026, 11, kh.InitialIndex + 220), JsonOptions);

        // Chạy nháp
        var draftRes = await clerkClient.PostAsJsonAsync("/api/v1/billing/run-draft",
            new RunDraftBillingRequest(2026, 11), JsonOptions);
        var draft = await draftRes.Content.ReadFromJsonAsync<DraftBillingResultDto>(JsonOptions);
        var invoiceId = Assert.Single(draft!.InvoiceIds);

        // TC16: Chạy nháp lần 2 cho cùng kỳ không được tạo hóa đơn gốc trùng
        var draftAgain = await (await clerkClient.PostAsJsonAsync("/api/v1/billing/run-draft",
            new RunDraftBillingRequest(2026, 11), JsonOptions)).Content.ReadFromJsonAsync<DraftBillingResultDto>(JsonOptions);
        Assert.Equal(0, draftAgain!.CreatedCount);

        // TC15: Giả lập cổng CQT lỗi ở vị trí 1 (1-based) -> PendingTaxCode -> Retry thành công
        var failPublish = await (await clerkClient.PostAsJsonAsync("/api/v1/billing/publish",
            new PublishEInvoicesRequest(2026, 11, [invoiceId], SimulateFailureAtIndex: 1), JsonOptions))
            .Content.ReadFromJsonAsync<PublishEInvoicesResultDto>(JsonOptions);
        Assert.Equal(1, failPublish!.PendingTaxCodeCount);

        var retryPublish = await (await clerkClient.PostAsJsonAsync("/api/v1/billing/retry-tax",
            new { year = 2026, month = 11 })).Content.ReadFromJsonAsync<PublishEInvoicesResultDto>(JsonOptions);
        Assert.Equal(1, retryPublish!.PublishedCount);
        Assert.NotEmpty(retryPublish.TaxCodes);

        // Xuất XML & HTML NĐ 123
        var xml = await clerkClient.GetStringAsync($"/api/v1/invoices/{invoiceId}/xml");
        Assert.Contains("<MCCQT>", xml);
        Assert.Contains(retryPublish.TaxCodes[0], xml);
        var html = await clerkClient.GetStringAsync($"/api/v1/invoices/{invoiceId}/pdf");
        Assert.Contains("HÓA ĐƠN GIÁ TRỊ GIA TĂNG", html);

        // TC17 & TC18: Tạo QR động -> chữ ký HMAC sai 401 -> chữ ký đúng 200 -> lặp lại 409 -> đối soát sao kê
        var qrRes = await cashierClient.PostAsJsonAsync("/api/v1/payments/create-qr", new { invoiceId });
        var qr = await qrRes.Content.ReadFromJsonAsync<CreateVietQrResponse>(JsonOptions);

        var badWebhookReq = new HttpRequestMessage(HttpMethod.Post, "/api/v1/payments/webhook")
        {
            Content = JsonContent.Create(new BankWebhookRequest(qr!.BankReferenceCode, invoiceId, qr.AmountVnd, "Bad sig"))
        };
        badWebhookReq.Headers.Add("X-Signature", "invalid-hmac-signature");
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonClient.SendAsync(badWebhookReq)).StatusCode);

        var validSig = HmacHelper.ComputeSha256Hex($"{qr.BankReferenceCode}|{invoiceId}|{qr.AmountVnd}", WebhookSecret);
        var okWebhookReq = new HttpRequestMessage(HttpMethod.Post, "/api/v1/payments/webhook")
        {
            Content = JsonContent.Create(new BankWebhookRequest(qr.BankReferenceCode, invoiceId, qr.AmountVnd, "VietQR OK"))
        };
        okWebhookReq.Headers.Add("X-Signature", validSig);
        var okWebhookRes = await anonClient.SendAsync(okWebhookReq);
        Assert.Equal(HttpStatusCode.OK, okWebhookRes.StatusCode);

        // Replay -> 409 Conflict
        var dupWebhookReq = new HttpRequestMessage(HttpMethod.Post, "/api/v1/payments/webhook")
        {
            Content = JsonContent.Create(new BankWebhookRequest(qr.BankReferenceCode, invoiceId, qr.AmountVnd, "Replay"))
        };
        dupWebhookReq.Headers.Add("X-Signature", validSig);
        Assert.Equal(HttpStatusCode.Conflict, (await anonClient.SendAsync(dupWebhookReq)).StatusCode);

        // Đối soát sao kê ngân hàng
        var reconcileRes = await cashierClient.PostAsJsonAsync("/api/v1/payments/reconcile", new
        {
            rows = new[]
            {
                new BankStatementRow(qr.BankReferenceCode, qr.InvoiceNumber, qr.AmountVnd, DateTime.UtcNow)
            }
        }, JsonOptions);
        var reconcile = await reconcileRes.Content.ReadFromJsonAsync<ReconciliationResultDto>(JsonOptions);
        Assert.Equal(1, reconcile!.MatchedCount);
    }

    [Fact]
    public async Task TC19_CutoffOrder_AutoCancelsWhenPaidViaVietQr_AndPortalEndpointsWork()
    {
        await using var scope = await SqlServerTestScope.CreateInitializedAsync();
        await using var factory = CreateApiFactory(scope);
        using var clerkClient = factory.CreateClient();
        using var directorClient = factory.CreateClient();
        using var cashierClient = factory.CreateClient();
        using var meterClient = factory.CreateClient();
        using var anonClient = factory.CreateClient();

        clerkClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", (await LoginAsync(clerkClient, "nvkd01", "123456")).Token);
        directorClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", (await LoginAsync(directorClient, "giamdoc", "123456")).Token);
        cashierClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", (await LoginAsync(cashierClient, "thungan", "123456")).Token);
        meterClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", (await LoginAsync(meterClient, "ghidien", "123456")).Token);

        var kh = Assert.Single((await clerkClient.GetFromJsonAsync<List<CustomerMeterDto>>("/api/v1/customers?searchText=PE01001290", JsonOptions))!);
        await meterClient.PostAsJsonAsync("/api/v1/readings/advanced",
            new SaveAdvancedReadingRequest(kh.MeterId, 2026, 11, kh.InitialIndex + 150), JsonOptions);

        var draft = await (await clerkClient.PostAsJsonAsync("/api/v1/billing/run-draft",
            new RunDraftBillingRequest(2026, 11), JsonOptions)).Content.ReadFromJsonAsync<DraftBillingResultDto>(JsonOptions);
        var invoiceId = Assert.Single(draft!.InvoiceIds);
        await clerkClient.PostAsJsonAsync("/api/v1/billing/publish", new PublishEInvoicesRequest(2026, 11, [invoiceId]), JsonOptions);

        // Đặt hạn thanh toán về quá khứ để giả lập hóa đơn quá hạn
        await using (var db = scope.ContextFactory.CreateDbContext())
        {
            var inv = await db.Invoices.FirstAsync(i => i.Id == invoiceId);
            inv.DueDate = DateOnly.FromDateTime(DateTime.Today.AddDays(-20));
            await db.SaveChangesAsync();
        }

        // Quét quá hạn + đề xuất + Giám đốc phê duyệt lệnh cắt điện
        var scanRes = await cashierClient.PostAsJsonAsync("/api/v1/cutoffs/scan-overdue", new { });
        Assert.Equal(HttpStatusCode.OK, scanRes.StatusCode);

        var proposeRes = await clerkClient.PostAsJsonAsync("/api/v1/cutoffs/issue", new { invoiceId, note = "Quá hạn > 15 ngày" });
        Assert.Equal(HttpStatusCode.OK, proposeRes.StatusCode);
        var order = await proposeRes.Content.ReadFromJsonAsync<CutoffOrderDto>(JsonOptions);

        var approveRes = await directorClient.PostAsJsonAsync($"/api/v1/cutoffs/{order!.Id}/approve", new { });
        Assert.Equal(HttpStatusCode.OK, approveRes.StatusCode);

        // Mô phỏng không thể gạch nợ. Quầy xác nhận tiền mặt trước khi thực thi lệnh.
        var portalPayRes = await anonClient.PostAsJsonAsync("/api/v1/portal/simulate-vietqr-pay", new { invoiceId });
        Assert.Equal(HttpStatusCode.Unauthorized, portalPayRes.StatusCode);
        var cash = await cashierClient.PostAsJsonAsync("/api/v1/payments/counter", new { invoiceId, paymentMethod = PaymentMethod.Cash });
        Assert.Equal(HttpStatusCode.OK, cash.StatusCode);

        // Kỹ thuật viên đi cắt điện nhưng hệ thống tự hủy lệnh vì KH vừa thanh toán
        var execRes = await meterClient.PostAsJsonAsync($"/api/v1/cutoffs/{order.Id}/execute", new { sealCode = "NIEM-999" });
        Assert.Equal(HttpStatusCode.OK, execRes.StatusCode);
        var exec = await execRes.Content.ReadFromJsonAsync<ExecuteCutoffResultDto>(JsonOptions);
        Assert.True(exec!.CancelledDueToPayment);
        Assert.Equal(CutoffOrderStatus.CancelledPaid, exec.FinalStatus);

        // Kiểm tra thêm các route Cổng KH (overview, estimate, submit request)
        var overview = await clerkClient.GetFromJsonAsync<CustomerPortalOverviewDto>("/api/v1/portal/overview?customerCode=PE01001290", JsonOptions);
        Assert.Equal("PE01001290", overview!.CustomerCode);

        var estimateRes = await anonClient.GetAsync("/api/v1/portal/estimate?kwh=250&householdCount=1");
        Assert.Equal(HttpStatusCode.OK, estimateRes.StatusCode);

        var reqRes = await clerkClient.PostAsJsonAsync("/api/v1/portal/requests", new SubmitCustomerRequestDto(
            "PE01001290", CustomerRequestType.BillingComplaint, "Khách hàng", "0901234567", "Hà Nội", "Đề nghị kiểm tra công tơ."), JsonOptions);
        Assert.Equal(HttpStatusCode.OK, reqRes.StatusCode);
    }

    [Fact]
    public async Task AuthService_CustomerRole_EnforcesOneToOneActiveCustomerAndDataIsolation()
    {
        await using var scope = await SqlServerTestScope.CreateInitializedAsync();
        var authService = new DienChiNhanh.Data.Services.AuthService(scope.ContextFactory);
        var customerService = new DienChiNhanh.Data.Services.CustomerMeterService(scope.ContextFactory);
        var readingService = new DienChiNhanh.Data.Services.ReadingService(scope.ContextFactory);
        var invoiceService = new DienChiNhanh.Data.Services.InvoiceService(scope.ContextFactory);

        var pe1289 = Assert.Single(await customerService.SearchAsync("PE01001289"));
        var pe1290 = Assert.Single(await customerService.SearchAsync("PE01001290"));

        // 1. Tạo tài khoản Khách hàng không gắn CustomerId -> bị chặn
        await Assert.ThrowsAsync<DienChiNhanh.Core.Billing.DomainValidationException>(() =>
            authService.SaveUserAsync(new SaveUserRequest(null, "kh_empty", "Chưa gắn hộ", UserRole.Customer, "123456", CustomerId: null)));

        // 2. Tạo tài khoản Khách hàng thứ 2 cho hộ đã có tài khoản ('khachhang' đã gắn PE01001289) -> bị chặn 1-1
        await Assert.ThrowsAsync<DienChiNhanh.Core.Billing.DomainValidationException>(() =>
            authService.SaveUserAsync(new SaveUserRequest(null, "kh_dup", "Trùng hộ", UserRole.Customer, "123456", CustomerId: pe1289.CustomerId)));

        // 3. Tạo tài khoản Khách hàng gắn 1-1 cho hộ PE01001290 -> thành công
        var kh2User = await authService.SaveUserAsync(new SaveUserRequest(
            null, "kh_1290", "Phạm Thu Hà", UserRole.Customer, "123456", CustomerId: pe1290.CustomerId));
        Assert.Equal(pe1290.CustomerId, kh2User.CustomerId);
        Assert.Equal("PE01001290", kh2User.CustomerCode);

        // Phát sinh hóa đơn cho cả 2 hộ PE01001289 & PE01001290 trong kỳ 11/2026
        var r1 = await readingService.SaveDraftReadingAsync(pe1289.MeterId, 2026, 11, pe1289.InitialIndex + 100);
        var inv1 = await invoiceService.IssueAsync(r1.Id);
        var r2 = await readingService.SaveDraftReadingAsync(pe1290.MeterId, 2026, 11, pe1290.InitialIndex + 120);
        var inv2 = await invoiceService.IssueAsync(r2.Id);

        await using var factory = CreateApiFactory(scope);
        using var khClient = factory.CreateClient();
        var khLogin = await LoginAsync(khClient, "kh_1290", "123456");
        khClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", khLogin.Token);

        // Khách hàng chỉ thấy duy nhất hóa đơn của hộ PE01001290
        var list = await khClient.GetFromJsonAsync<List<InvoiceListItemDto>>("/api/invoices?year=2026&month=11", JsonOptions);
        var onlyItem = Assert.Single(list!);
        Assert.Equal("PE01001290", onlyItem.CustomerCode);

        // Truy cập chi tiết hóa đơn hộ khác (inv1 của PE01001289) -> bị chặn 400
        Assert.Equal(HttpStatusCode.BadRequest, (await khClient.GetAsync($"/api/invoices/{inv1.InvoiceId}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await khClient.GetAsync($"/api/invoices/{inv2.InvoiceId}")).StatusCode);

        // Admin có thể xóa tài khoản kh_1290 qua API
        using var adminClient = factory.CreateClient();
        var adminLogin = await LoginAsync(adminClient, "admin", "admin123");
        adminClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminLogin.Token);
        var delUserRes = await adminClient.DeleteAsync($"/api/users/{kh2User.Id}");
        Assert.Equal(HttpStatusCode.OK, delUserRes.StatusCode);
    }

    [Fact]
    public async Task ReportAndDashboard_ExcludeDraftAndAdjustedInvoices_NoDoubleCounting()
    {
        await using var scope = await SqlServerTestScope.CreateInitializedAsync();
        var customerService = new DienChiNhanh.Data.Services.CustomerMeterService(scope.ContextFactory);
        var readingService = new DienChiNhanh.Data.Services.ReadingService(scope.ContextFactory);
        var einvoiceService = new DienChiNhanh.Data.Services.EInvoiceService(scope.ContextFactory);
        var invoiceService = new DienChiNhanh.Data.Services.InvoiceService(scope.ContextFactory);
        var reportService = new DienChiNhanh.Data.Services.ReportService(scope.ContextFactory);
        var dashboardService = new DienChiNhanh.Data.Services.DashboardService(scope.ContextFactory);
        var portalService = new DienChiNhanh.Data.Services.CustomerPortalService(scope.ContextFactory);

        var pe1289 = Assert.Single(await customerService.SearchAsync("PE01001289"));
        await readingService.SaveDraftReadingAsync(pe1289.MeterId, 2026, 11, pe1289.InitialIndex + 350);

        // 1. Tạo hóa đơn nháp Stage 5 -> không được tính vào Report/Dashboard, nhưng lọc DraftOnly vẫn thấy
        var draftBatch = await einvoiceService.RunDraftBillingAsync(new RunDraftBillingRequest(2026, 11));
        var draftInvoiceId = Assert.Single(draftBatch.InvoiceIds);

        var draftReport = await reportService.GetPeriodReportAsync(2026, 11);
        Assert.Equal(0, draftReport.InvoiceCount);
        Assert.Equal(0, draftReport.TotalReceivableVnd);

        var draftDashboard = await dashboardService.GetOverviewAsync(2026, 11);
        Assert.Equal(0, draftDashboard.IssuedInvoiceCount);
        Assert.Equal(1, draftDashboard.DraftReadingCount);

        Assert.Single(await invoiceService.GetItemsByPeriodAsync(2026, 11, filter: InvoiceListFilter.DraftOnly));
        Assert.Empty(await invoiceService.GetItemsByPeriodAsync(2026, 11, filter: InvoiceListFilter.UnpaidOnly));

        // 2. Phát hành + Tạo hóa đơn thay thế -> hóa đơn gốc Adjusted không bị đếm trùng
        await einvoiceService.PublishEInvoicesAsync(new PublishEInvoicesRequest(2026, 11, [draftInvoiceId]));
        var replacement = await einvoiceService.CreateAdjustmentInvoiceAsync(new CreateAdjustmentInvoiceRequest(
            OriginalInvoiceId: draftInvoiceId,
            Kind: InvoiceKind.Replacement,
            SurchargeVnd: 10000,
            RefundVnd: 0,
            Reason: "Điều chỉnh kiểm thử"));

        Assert.NotNull(replacement.TaxAuthorityCode);
        Assert.Equal(InvoiceStatus.Unpaid, replacement.InvoiceStatus);
        Assert.Equal("1C26TĐL", replacement.InvoiceSeries);

        var finalReport = await reportService.GetPeriodReportAsync(2026, 11);
        Assert.Equal(1, finalReport.InvoiceCount);
        Assert.Equal(replacement.TotalVnd, finalReport.TotalReceivableVnd);

        var finalDashboard = await dashboardService.GetOverviewAsync(2026, 11);
        Assert.Equal(1, finalDashboard.IssuedInvoiceCount);
        Assert.Equal(replacement.TotalVnd, finalDashboard.TotalReceivableVnd);

        var vatAging = await portalService.GetVatAndDebtAgingReportAsync(2026, 11);
        Assert.Equal(replacement.TotalVnd, vatAging.TotalReceivableVnd);
        Assert.Equal(1, vatAging.AgingBuckets.Sum(b => b.InvoiceCount));
    }

    [Fact]
    public async Task ReplaceMeter_PreservesContractIdAndStage5Metadata_AndAppliesMultiplier()
    {
        await using var scope = await SqlServerTestScope.CreateInitializedAsync();
        var customerService = new DienChiNhanh.Data.Services.CustomerMeterService(scope.ContextFactory);
        var pe1295 = Assert.Single(await customerService.SearchAsync("PE01001295"));

        int? originalContractId;
        DateOnly? originalCalibrationDue;
        await using (var db = await scope.ContextFactory.CreateDbContextAsync())
        {
            var oldMeter = await db.Meters.FirstAsync(m => m.Id == pe1295.MeterId);
            oldMeter.Multiplier = 2.00m;
            originalContractId = oldMeter.ContractId;
            originalCalibrationDue = oldMeter.CalibrationDueDate;
            await db.SaveChangesAsync();
        }

        Assert.NotNull(originalContractId);

        var replaced = await customerService.ReplaceMeterAsync(new ReplaceMeterRequest(
            OldMeterId: pe1295.MeterId,
            PeriodYear: 2026,
            PeriodMonth: 11,
            OldMeterFinalIndex: pe1295.InitialIndex + 50,
            NewMeterSerialNumber: "CT-NEW-1295",
            NewMeterInitialIndex: 10,
            Reason: "Thay công tơ 3 pha kiểm định"));

        // (50 kWh delta) * HSN 2.0 = 100 kWh
        Assert.Equal(100, replaced.OldMeterKwh);

        await using var verifyDb = await scope.ContextFactory.CreateDbContextAsync();
        var newMeter = await verifyDb.Meters.AsNoTracking().FirstAsync(m => m.Id == replaced.NewMeterId);
        Assert.Equal(originalContractId, newMeter.ContractId);
        Assert.Equal(2.00m, newMeter.Multiplier);
        Assert.Equal(6, newMeter.DialDigits);
        Assert.True(newMeter.IsAmr);
        Assert.Equal(3, newMeter.PhaseType);
        Assert.Equal(originalCalibrationDue, newMeter.CalibrationDueDate);
    }

    [Fact]
    public async Task TariffService_EditHouseholdVersion_PreservesOtherTariffGroups()
    {
        await using var scope = await SqlServerTestScope.CreateInitializedAsync();
        var tariffService = new DienChiNhanh.Data.Services.TariffService(scope.ContextFactory);

        var versions = await tariffService.GetAllAsync();
        var qd2892 = versions.First(v => v.EffectiveFrom == new DateOnly(2026, 11, 1));
        Assert.False(qd2892.IsLocked);

        int totalTiersBefore;
        await using (var db = await scope.ContextFactory.CreateDbContextAsync())
        {
            totalTiersBefore = await db.TariffTiers.CountAsync(t => t.TariffVersionId == qd2892.Id);
        }
        Assert.True(totalTiersBefore > 20);

        var saved = await tariffService.SaveAsync(new SaveTariffVersionRequest(
            Id: qd2892.Id,
            EffectiveFrom: qd2892.EffectiveFrom,
            SourceLabel: "QĐ 2892/QĐ-BCT (Đã cập nhật ghi chú)",
            VatBasisPoints: 800,
            Tiers: qd2892.Tiers,
            CustomerType: CustomerType.Household,
            RowVersion: qd2892.RowVersion));

        Assert.Equal("QĐ 2892/QĐ-BCT (Đã cập nhật ghi chú)", saved.SourceLabel);

        await using var verifyDb = await scope.ContextFactory.CreateDbContextAsync();
        var totalTiersAfter = await verifyDb.TariffTiers.CountAsync(t => t.TariffVersionId == qd2892.Id);
        Assert.Equal(totalTiersBefore, totalTiersAfter);
    }

    [Fact]
    public async Task PaymentService_CounterPayment_CancelsOpenCutoffAndTriggersReconnect()
    {
        await using var scope = await SqlServerTestScope.CreateInitializedAsync();
        var customerService = new DienChiNhanh.Data.Services.CustomerMeterService(scope.ContextFactory);
        var readingService = new DienChiNhanh.Data.Services.ReadingService(scope.ContextFactory);
        var invoiceService = new DienChiNhanh.Data.Services.InvoiceService(scope.ContextFactory);
        var einvoiceService = new DienChiNhanh.Data.Services.EInvoiceService(scope.ContextFactory);
        var cutoffService = new DienChiNhanh.Data.Services.DebtCutoffService(scope.ContextFactory);
        var paymentService = new DienChiNhanh.Data.Services.PaymentService(scope.ContextFactory);

        var pe1289 = Assert.Single(await customerService.SearchAsync("PE01001289"));
        var pe1290 = Assert.Single(await customerService.SearchAsync("PE01001290"));
        var pe1296 = Assert.Single(await customerService.SearchAsync("PE01001296"));

        var r1 = await readingService.SaveDraftReadingAsync(pe1289.MeterId, 2026, 11, pe1289.InitialIndex + 100);
        var inv1 = await invoiceService.IssueAsync(r1.Id);
        var r2 = await readingService.SaveDraftReadingAsync(pe1290.MeterId, 2026, 11, pe1290.InitialIndex + 150);
        var inv2 = await invoiceService.IssueAsync(r2.Id);

        // Chặn thu tiền hóa đơn Draft Stage 5
        await readingService.SaveDraftReadingAsync(pe1296.MeterId, 2026, 11, pe1296.InitialIndex + 50);
        var draftBatch = await einvoiceService.RunDraftBillingAsync(new RunDraftBillingRequest(2026, 11));
        var draftInvId = Assert.Single(draftBatch.InvoiceIds);
        await Assert.ThrowsAsync<DienChiNhanh.Core.Billing.DomainValidationException>(() =>
            paymentService.RecordFullPaymentAsync(draftInvId));

        await BillingSafetyTests.MakeOverdue(scope, inv1.InvoiceId);
        await BillingSafetyTests.MakeOverdue(scope, inv2.InvoiceId);
        // Inv1 đã cắt điện. Thu tiền chỉ tạo lệnh tái lập.
        var cutoff1 = await cutoffService.ProposeCutoffAsync(new ProposeCutoffRequest(inv1.InvoiceId, "nvkd01"));
        await cutoffService.ApproveCutoffAsync(cutoff1.Id, "giamdoc");
        await BillingSafetyTests.Waited24Hours(scope, cutoff1.Id);
        await cutoffService.ExecuteCutoffAsync(new ExecuteCutoffRequest(cutoff1.Id, "ghidien", "SEAL-C1"));

        // Inv2: mới duyệt cắt điện -> thu tiền tại quầy phải hủy lệnh cắt sang CancelledPaid
        var cutoff2 = await cutoffService.ProposeCutoffAsync(new ProposeCutoffRequest(inv2.InvoiceId, "nvkd01"));
        await cutoffService.ApproveCutoffAsync(cutoff2.Id, "giamdoc");

        await paymentService.RecordFullPaymentAsync(inv1.InvoiceId, note: "Thu quầy tái lập");
        await paymentService.RecordFullPaymentAsync(inv2.InvoiceId, note: "Thu quầy hủy cắt");

        await using var verifyDb = await scope.ContextFactory.CreateDbContextAsync();
        var contract1 = await verifyDb.ElectricityContracts.FirstAsync(c => c.CustomerId == pe1289.CustomerId);
        Assert.Equal(ContractStatus.SuspendedForDebt, contract1.Status);
        var reconnect = await verifyDb.CutoffOrders.SingleAsync(o => o.OrderType == CutoffOrderType.Reconnect);
        await cutoffService.ExecuteReconnectAsync(reconnect.Id, "ghidien");
        await verifyDb.Entry(contract1).ReloadAsync();
        Assert.Equal(ContractStatus.Active, contract1.Status);
        Assert.True(await verifyDb.CutoffOrders.AnyAsync(o =>
            o.InvoiceId == inv1.InvoiceId &&
            o.OrderType == CutoffOrderType.Reconnect &&
            o.Status == CutoffOrderStatus.Reconnected));

        var order2 = await verifyDb.CutoffOrders.FirstAsync(o => o.Id == cutoff2.Id);
        Assert.Equal(CutoffOrderStatus.CancelledPaid, order2.Status);
    }

    [Fact]
    public async Task RbacAlignment_DirectorCanSaveTariff_ClerkCanManageCustomersAndScanOverdue()
    {
        await using var scope = await SqlServerTestScope.CreateInitializedAsync();
        await using var factory = CreateApiFactory(scope);

        using var directorClient = factory.CreateClient();
        var directorLogin = await LoginAsync(directorClient, "giamdoc", "123456");
        directorClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", directorLogin.Token);

        var tariffPayload = new SaveTariffApiRequest(
            Id: null,
            EffectiveFrom: new DateOnly(2027, 1, 1),
            EffectiveYear: 2027,
            EffectiveMonth: 1,
            SourceLabel: "Biểu giá 2027 thử nghiệm RBAC",
            VatBasisPoints: 800,
            Tiers: [new DienChiNhanh.Core.Billing.TariffTierSpec(1, 100, 2000), new DienChiNhanh.Core.Billing.TariffTierSpec(2, null, 2500)],
            CustomerType: CustomerType.Household);

        var directorLegacyRes = await directorClient.PostAsJsonAsync("/api/tariffs", tariffPayload, JsonOptions);
        Assert.Equal(HttpStatusCode.OK, directorLegacyRes.StatusCode);

        var tariffPayloadV1 = tariffPayload with
        {
            EffectiveFrom = new DateOnly(2027, 2, 1),
            EffectiveMonth = 2,
            SourceLabel = "Biểu giá v1 2027 thử nghiệm RBAC"
        };
        var directorV1Res = await directorClient.PostAsJsonAsync("/api/v1/tariffs/versions", tariffPayloadV1, JsonOptions);
        Assert.Equal(HttpStatusCode.OK, directorV1Res.StatusCode);

        using var clerkClient = factory.CreateClient();
        var clerkLogin = await LoginAsync(clerkClient, "nvkd01", "123456");
        clerkClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", clerkLogin.Token);

        var saveCustomerRes = await clerkClient.PostAsJsonAsync("/api/customers", new SaveCustomerMeterRequest(
            CustomerId: null,
            MeterId: null,
            CustomerCode: "PE01009999",
            FullName: "Hộ NVKD Tạo Mới",
            Address: "10 Nguyễn Trãi",
            MeterSerialNumber: "CT-NVKD-9999",
            StartYear: 2026,
            StartMonth: 11,
            InitialIndex: 0), JsonOptions);
        Assert.Equal(HttpStatusCode.OK, saveCustomerRes.StatusCode);

        var scanOverdueRes = await clerkClient.PostAsJsonAsync("/api/v1/cutoffs/scan-overdue", new { }, JsonOptions);
        Assert.Equal(HttpStatusCode.OK, scanOverdueRes.StatusCode);
    }

    [Fact]
    public async Task CreateCustomerWithAccount_CreatesLinkedCustomerUserAndAllowsLogin()
    {
        await using var scope = await SqlServerTestScope.CreateInitializedAsync();
        await using var factory = CreateApiFactory(scope);

        using var adminClient = factory.CreateClient();
        var adminLogin = await LoginAsync(adminClient, "admin", "admin123");
        adminClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminLogin.Token);

        // 1. Yêu cầu tạo hộ kèm tài khoản nhưng thiếu tên đăng nhập/mật khẩu -> 400 BadRequest và không tạo hộ rác
        var missingAccountRes = await adminClient.PostAsJsonAsync("/api/customers", new SaveCustomerMeterRequest(
            CustomerId: null,
            MeterId: null,
            CustomerCode: "PE01008887",
            FullName: "Hộ Thiếu Tài Khoản",
            Address: "88 Lê Duẩn",
            MeterSerialNumber: "CT-2026-8887",
            StartYear: 2026,
            StartMonth: 11,
            InitialIndex: 0,
            RequireCustomerAccount: true), JsonOptions);
        Assert.Equal(HttpStatusCode.BadRequest, missingAccountRes.StatusCode);
        Assert.Empty((await adminClient.GetFromJsonAsync<List<CustomerMeterDto>>("/api/customers?searchText=PE01008887", JsonOptions))!);

        // 2. Tên đăng nhập trùng với tài khoản đã có ('khachhang') -> 400 BadRequest và rollback hộ/công tơ
        var dupUsernameRes = await adminClient.PostAsJsonAsync("/api/customers", new SaveCustomerMeterRequest(
            CustomerId: null,
            MeterId: null,
            CustomerCode: "PE01008888",
            FullName: "Hộ Trùng Tài Khoản",
            Address: "88 Lê Duẩn",
            MeterSerialNumber: "CT-2026-8888",
            StartYear: 2026,
            StartMonth: 11,
            InitialIndex: 0,
            AccountUsername: "khachhang",
            AccountPassword: "pass8888",
            RequireCustomerAccount: true), JsonOptions);
        Assert.Equal(HttpStatusCode.BadRequest, dupUsernameRes.StatusCode);
        Assert.Empty((await adminClient.GetFromJsonAsync<List<CustomerMeterDto>>("/api/customers?searchText=PE01008888", JsonOptions))!);

        // 3. Tạo hộ mới kèm tài khoản khách hàng hợp lệ -> 200 OK và gắn LinkedUsername
        var createRes = await adminClient.PostAsJsonAsync("/api/customers", new SaveCustomerMeterRequest(
            CustomerId: null,
            MeterId: null,
            CustomerCode: "PE01008888",
            FullName: "Phạm Minh Tuấn",
            Address: "88 Lê Duẩn, Quận 1",
            MeterSerialNumber: "CT-2026-8888",
            StartYear: 2026,
            StartMonth: 11,
            InitialIndex: 100,
            AccountUsername: "kh_8888",
            AccountPassword: "pass8888",
            RequireCustomerAccount: true), JsonOptions);
        Assert.Equal(HttpStatusCode.OK, createRes.StatusCode);

        var created = await createRes.Content.ReadFromJsonAsync<CustomerMeterDto>(JsonOptions);
        Assert.NotNull(created);
        Assert.Equal("kh_8888", created!.LinkedUsername);

        var searched = Assert.Single((await adminClient.GetFromJsonAsync<List<CustomerMeterDto>>("/api/customers?searchText=PE01008888", JsonOptions))!);
        Assert.Equal("kh_8888", searched.LinkedUsername);

        // 4. Phát hành hóa đơn cho cả PE01008888 và PE01001289
        var pe1289 = Assert.Single((await adminClient.GetFromJsonAsync<List<CustomerMeterDto>>("/api/customers?searchText=PE01001289", JsonOptions))!);
        var readingService = new DienChiNhanh.Data.Services.ReadingService(scope.ContextFactory);
        var invoiceService = new DienChiNhanh.Data.Services.InvoiceService(scope.ContextFactory);

        var r1 = await readingService.SaveDraftReadingAsync(pe1289.MeterId, 2026, 11, pe1289.InitialIndex + 50);
        await invoiceService.IssueAsync(r1.Id);
        var r2 = await readingService.SaveDraftReadingAsync(created.MeterId, 2026, 11, created.InitialIndex + 120);
        await invoiceService.IssueAsync(r2.Id);

        // 5. Khách hàng đăng nhập bằng tài khoản vừa tạo -> thành công và chỉ thấy hóa đơn của riêng hộ PE01008888
        using var customerClient = factory.CreateClient();
        var loginRes = await customerClient.PostAsJsonAsync("/api/auth/login", new { username = "kh_8888", password = "pass8888" });
        Assert.Equal(HttpStatusCode.OK, loginRes.StatusCode);
        var loginJson = await loginRes.Content.ReadFromJsonAsync<JsonElement>(JsonOptions);
        var userObj = loginJson.GetProperty("user");
        Assert.Equal("Customer", userObj.GetProperty("role").GetString());
        Assert.Equal(created.CustomerId, userObj.GetProperty("customerId").GetInt32());
        Assert.Equal("PE01008888", userObj.GetProperty("customerCode").GetString());

        var token = loginJson.GetProperty("token").GetString();
        customerClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var invoices = await customerClient.GetFromJsonAsync<List<InvoiceListItemDto>>("/api/invoices?year=2026&month=11", JsonOptions);
        var onlyInvoice = Assert.Single(invoices!);
        Assert.Equal("PE01008888", onlyInvoice.CustomerCode);
    }

    [Fact]
    public async Task CustomerRole_CanCreateTpBankVietQrAndPayOwnInvoiceOnline_BlockedOnOtherInvoice()
    {
        await using var scope = await SqlServerTestScope.CreateInitializedAsync();
        var customerService = new DienChiNhanh.Data.Services.CustomerMeterService(scope.ContextFactory);
        var readingService = new DienChiNhanh.Data.Services.ReadingService(scope.ContextFactory);
        var invoiceService = new DienChiNhanh.Data.Services.InvoiceService(scope.ContextFactory);

        var pe1289 = Assert.Single(await customerService.SearchAsync("PE01001289"));
        var pe1290 = Assert.Single(await customerService.SearchAsync("PE01001290"));

        var r1 = await readingService.SaveDraftReadingAsync(pe1289.MeterId, 2026, 11, pe1289.InitialIndex + 350);
        var inv1 = await invoiceService.IssueAsync(r1.Id);
        var r2 = await readingService.SaveDraftReadingAsync(pe1290.MeterId, 2026, 11, pe1290.InitialIndex + 120);
        var inv2 = await invoiceService.IssueAsync(r2.Id);

        await using var factory = CreateApiFactory(scope);
        using var khClient = factory.CreateClient();
        var khLogin = await LoginAsync(khClient, "khachhang", "123456");
        khClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", khLogin.Token);

        // 1. Tạo mã VietQR cho hóa đơn hộ khác (PE01001290) -> bị chặn 400
        var otherQrRes = await khClient.PostAsJsonAsync("/api/v1/payments/create-qr", new { invoiceId = inv2.InvoiceId }, JsonOptions);
        Assert.Equal(HttpStatusCode.BadRequest, otherQrRes.StatusCode);

        // 2. Tạo mã VietQR cho hóa đơn của chính mình (PE01001289) -> trả TPBank 10007032005 và đúng số tiền
        var ownQrRes = await khClient.PostAsJsonAsync("/api/v1/payments/create-qr", new { invoiceId = inv1.InvoiceId }, JsonOptions);
        Assert.Equal(HttpStatusCode.OK, ownQrRes.StatusCode);
        var qr = await ownQrRes.Content.ReadFromJsonAsync<CreateVietQrResponse>(JsonOptions);
        Assert.NotNull(qr);
        Assert.Equal("TPB", qr!.BankId);
        Assert.Equal("TPBank", qr.BankName);
        Assert.Equal("10007032005", qr.AccountNumber);
        Assert.Equal(inv1.TotalVnd, qr.AmountVnd);
        Assert.StartsWith("https://img.vietqr.io/image/TPB-10007032005-compact2.png?", qr.QrImageUrl);
        Assert.Contains($"amount={inv1.TotalVnd}", qr.QrImageUrl);

        // 3. Không cho thanh toán hộ khác qua simulate-vietqr-pay khi đang đăng nhập Customer
        var payOtherRes = await khClient.PostAsJsonAsync("/api/v1/portal/simulate-vietqr-pay", new { invoiceId = inv2.InvoiceId }, JsonOptions);
        Assert.Equal(HttpStatusCode.Gone, payOtherRes.StatusCode);

        // 4. Chỉ xác nhận sau khi nhận được webhook hợp lệ.
        var payOwnRes = await khClient.PostAsJsonAsync("/api/v1/portal/simulate-vietqr-pay", new { invoiceId = inv1.InvoiceId }, JsonOptions);
        Assert.Equal(HttpStatusCode.Gone, payOwnRes.StatusCode);
        Assert.False((await invoiceService.GetDetailAsync(inv1.InvoiceId))!.IsPaid);
        Assert.False((await khClient.GetAsync($"/api/v1/invoices/{inv2.InvoiceId}/xml")).IsSuccessStatusCode);
        Assert.True((await khClient.GetAsync($"/api/v1/invoices/{inv1.InvoiceId}/xml")).IsSuccessStatusCode);
        using var bank = factory.CreateClient();
        using var notification = new HttpRequestMessage(HttpMethod.Post, "/api/v1/payments/webhook")
        {
            Content = JsonContent.Create(new BankWebhookRequest(qr.BankReferenceCode, inv1.InvoiceId, qr.AmountVnd, "Bank"))
        };
        notification.Headers.Add("X-Signature", HmacHelper.ComputeSha256Hex(
            $"{qr.BankReferenceCode}|{inv1.InvoiceId}|{qr.AmountVnd}", WebhookSecret));
        Assert.Equal(HttpStatusCode.OK, (await bank.SendAsync(notification)).StatusCode);

        var updatedDetail = await khClient.GetFromJsonAsync<InvoiceDetailDto>($"/api/invoices/{inv1.InvoiceId}", JsonOptions);
        Assert.NotNull(updatedDetail);
        Assert.True(updatedDetail!.IsPaid);
        Assert.Equal(PaymentMethod.BankTransfer, updatedDetail.PaymentMethod);

        // 5. Tạo lại VietQR cho hóa đơn đã thanh toán -> 400 BadRequest
        var paidQrRes = await khClient.PostAsJsonAsync("/api/v1/payments/create-qr", new { invoiceId = inv1.InvoiceId }, JsonOptions);
        Assert.Equal(HttpStatusCode.BadRequest, paidQrRes.StatusCode);
    }

    [Fact]
    public async Task SePayVerification_MatchesBankTransferAndSettlesInvoiceIdempotently()
    {
        await using var scope = await SqlServerTestScope.CreateInitializedAsync();
        var customerService = new CustomerMeterService(scope.ContextFactory);
        var readingService = new ReadingService(scope.ContextFactory);
        var invoiceService = new InvoiceService(scope.ContextFactory);

        var pe1289 = Assert.Single(await customerService.SearchAsync("PE01001289"));
        var pe1290 = Assert.Single(await customerService.SearchAsync("PE01001290"));

        var r1 = await readingService.SaveDraftReadingAsync(pe1289.MeterId, 2026, 11, pe1289.InitialIndex + 200);
        var inv1 = await invoiceService.IssueAsync(r1.Id);
        var r2 = await readingService.SaveDraftReadingAsync(pe1290.MeterId, 2026, 11, pe1290.InitialIndex + 90);
        await invoiceService.IssueAsync(r2.Id);

        // Gắn 1 lệnh cắt điện đang Approved cho inv1 để kiểm tra tự hủy khi SePay gạch nợ
        await using (var db = scope.ContextFactory.CreateDbContext())
        {
            var invEntity = await db.Invoices.Include(i => i.Contract).FirstAsync(i => i.Id == inv1.InvoiceId);
            invEntity.DueDate = DateOnly.FromDateTime(DateTime.Today.AddDays(-20));
            db.CutoffOrders.Add(new CutoffOrder
            {
                InvoiceId = invEntity.Id,
                ContractId = invEntity.ContractId,
                OrderCode = $"CD-SEPAY-{invEntity.Id}",
                OrderType = CutoffOrderType.Cutoff,
                Status = CutoffOrderStatus.Approved,
                ProposedBy = "nvkd01",
                ApprovedBy = "giamdoc",
                ApprovedAt = DateTime.UtcNow,
                Note = "Lệnh cắt thử nghiệm hủy tự động qua SePay"
            });
            await db.SaveChangesAsync();
        }

        var normalizedInv = SePayVerificationService.NormalizeAlphanumeric(inv1.InvoiceNumber);
        var responseJson = "{\"status\":200,\"transactions\":[]}";
        var stubHandler = new StubSePayMessageHandler(_ => responseJson);
        var sePaySettings = new SePaySettings(
            ApiToken: "unit-test-sepay-token",
            BankId: "TPB",
            BankName: "TPBank",
            AccountNumber: "10007032005",
            AccountHolderName: "PHAN VAN MY");
        var sePayService = new SePayVerificationService(scope.ContextFactory, stubHandler, sePaySettings);

        // 1. Chưa có giao dịch -> PENDING
        var pendingRes = await sePayService.VerifyInvoicePaymentAsync(inv1.InvoiceId, pe1289.CustomerId);
        Assert.False(pendingRes.Paid);
        Assert.Equal("PENDING", pendingRes.Status);

        // 2. Giao dịch thiếu tiền -> UNDERPAID
        responseJson = JsonSerializer.Serialize(new
        {
            status = 200,
            transactions = new[]
            {
                new
                {
                    id = "99001",
                    gateway = "TPBank",
                    transaction_date = "2026-11-20 10:00:00",
                    account_number = "10007032005",
                    amount_in = (inv1.TotalVnd - 1000).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture),
                    amount_out = "0.00",
                    transaction_content = $"TTDIEN {normalizedInv} {pe1289.CustomerCode}",
                    reference_number = "FT99001",
                    code = ""
                }
            }
        });
        var underpaidRes = await sePayService.VerifyInvoicePaymentAsync(inv1.InvoiceId, pe1289.CustomerId);
        Assert.False(underpaidRes.Paid);
        Assert.Equal("UNDERPAID", underpaidRes.Status);

        // 3. Khách hàng khác kiểm tra hóa đơn inv1 -> bị chặn
        await Assert.ThrowsAsync<DomainValidationException>(() =>
            sePayService.VerifyInvoicePaymentAsync(inv1.InvoiceId, pe1290.CustomerId));

        // 4. Giao dịch đủ tiền (nội dung ngân hàng bỏ dấu gạch ngang) -> PAID + hủy lệnh cắt điện
        responseJson = JsonSerializer.Serialize(new
        {
            status = 200,
            transactions = new[]
            {
                new
                {
                    id = "99002",
                    gateway = "TPBank",
                    transaction_date = "2026-11-20 10:05:00",
                    account_number = "10007032005",
                    amount_in = inv1.TotalVnd.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture),
                    amount_out = "0.00",
                    transaction_content = $"TTDIEN {normalizedInv} {pe1289.CustomerCode}",
                    reference_number = "FT99002",
                    code = ""
                }
            }
        });
        var paidRes = await sePayService.VerifyInvoicePaymentAsync(inv1.InvoiceId, pe1289.CustomerId);
        Assert.True(paidRes.Paid);
        Assert.False(paidRes.AlreadyPaid);
        Assert.Equal("PAID", paidRes.Status);
        Assert.StartsWith("SEPAY-99002", paidRes.BankReferenceCode);

        // 5. Gọi kiểm tra lại -> ALREADY_PAID, không tạo Payment thứ 2
        var replayRes = await sePayService.VerifyInvoicePaymentAsync(inv1.InvoiceId, pe1289.CustomerId);
        Assert.True(replayRes.Paid);
        Assert.True(replayRes.AlreadyPaid);
        Assert.Equal("ALREADY_PAID", replayRes.Status);

        await using (var verifyDb = scope.ContextFactory.CreateDbContext())
        {
            var invDb = await verifyDb.Invoices.Include(i => i.Payment).FirstAsync(i => i.Id == inv1.InvoiceId);
            Assert.Equal(InvoiceStatus.Paid, invDb.InvoiceStatus);
            Assert.NotNull(invDb.Payment);
            Assert.Equal(PaymentMethod.BankTransfer, invDb.Payment!.PaymentMethod);
            Assert.Equal(1, await verifyDb.Payments.CountAsync(p => p.InvoiceId == inv1.InvoiceId));
            var cutoff = await verifyDb.CutoffOrders.FirstAsync(o => o.InvoiceId == inv1.InvoiceId && o.OrderType == CutoffOrderType.Cutoff);
            Assert.Equal(CutoffOrderStatus.CancelledPaid, cutoff.Status);
        }
    }

    [Fact]
    public async Task SePayWebhook_ValidatesApikeyAndSettlesInvoiceAutomatically()
    {
        const string testWebhookKey = "UnitTest-SePay-Webhook-Key-2026";
        await using var scope = await SqlServerTestScope.CreateInitializedAsync();
        var customerService = new CustomerMeterService(scope.ContextFactory);
        var readingService = new ReadingService(scope.ContextFactory);
        var invoiceService = new InvoiceService(scope.ContextFactory);

        var pe1289 = Assert.Single(await customerService.SearchAsync("PE01001289"));
        var reading = await readingService.SaveDraftReadingAsync(pe1289.MeterId, 2026, 11, pe1289.InitialIndex + 175);
        var invoice = await invoiceService.IssueAsync(reading.Id);
        var normalizedInv = SePayVerificationService.NormalizeAlphanumeric(invoice.InvoiceNumber);

        await using var factory = CreateApiFactory(scope, testWebhookKey);
        using var client = factory.CreateClient();

        var webhookPayload = new
        {
            id = 5500123L,
            gateway = "TPBank",
            transactionDate = "2026-11-21 14:20:00",
            accountNumber = "10007032005",
            code = "",
            content = $"CT TPB TTDIEN {normalizedInv} {pe1289.CustomerCode}",
            transferType = "in",
            transferAmount = (decimal)invoice.TotalVnd,
            accumulated = 1500000m,
            subAccount = (string?)null,
            referenceCode = "FT5500123",
            description = "SePay Webhook Payment"
        };

        // 1. Sai Apikey -> 401 Unauthorized
        var badReq = new HttpRequestMessage(HttpMethod.Post, "/api/v1/payments/sepay-webhook")
        {
            Content = JsonContent.Create(webhookPayload)
        };
        badReq.Headers.Add("Authorization", "Apikey wrong-key");
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.SendAsync(badReq)).StatusCode);

        // 2. Đúng Apikey -> 200 OK {"success": true} và gạch nợ hóa đơn
        var okReq = new HttpRequestMessage(HttpMethod.Post, "/api/v1/payments/sepay-webhook")
        {
            Content = JsonContent.Create(webhookPayload)
        };
        okReq.Headers.Add("Authorization", $"Apikey {testWebhookKey}");
        var okRes = await client.SendAsync(okReq);
        Assert.Equal(HttpStatusCode.OK, okRes.StatusCode);
        var okBody = await okRes.Content.ReadFromJsonAsync<JsonElement>(JsonOptions);
        Assert.True(okBody.GetProperty("success").GetBoolean());
        Assert.Equal("PAID", okBody.GetProperty("status").GetString());

        // 3. Gửi lại webhook (idempotency) -> vẫn 200 OK {"success": true}, status ALREADY_PAID, không trùng Payment
        var replayReq = new HttpRequestMessage(HttpMethod.Post, "/api/v1/payments/sepay-webhook")
        {
            Content = JsonContent.Create(webhookPayload)
        };
        replayReq.Headers.Add("Authorization", $"Apikey {testWebhookKey}");
        var replayRes = await client.SendAsync(replayReq);
        Assert.Equal(HttpStatusCode.OK, replayRes.StatusCode);
        var replayBody = await replayRes.Content.ReadFromJsonAsync<JsonElement>(JsonOptions);
        Assert.True(replayBody.GetProperty("success").GetBoolean());
        Assert.Equal("ALREADY_PAID", replayBody.GetProperty("status").GetString());

        await using var verifyDb = scope.ContextFactory.CreateDbContext();
        var invDb = await verifyDb.Invoices.Include(i => i.Payment).FirstAsync(i => i.Id == invoice.InvoiceId);
        Assert.Equal(InvoiceStatus.Paid, invDb.InvoiceStatus);
        Assert.NotNull(invDb.Payment);
        Assert.Equal(1, await verifyDb.Payments.CountAsync(p => p.InvoiceId == invoice.InvoiceId));
    }

    [Fact]
    public void PasswordProtector_RoundTripsWithUniqueNonce_AndReturnsNullOnInvalidPayload()
    {
        var cipher1 = DienChiNhanh.Core.Security.PasswordProtector.Protect("MatKhauTest@123");
        var cipher2 = DienChiNhanh.Core.Security.PasswordProtector.Protect("MatKhauTest@123");

        Assert.NotEqual(cipher1, cipher2);
        Assert.Equal("MatKhauTest@123", DienChiNhanh.Core.Security.PasswordProtector.TryUnprotect(cipher1));
        Assert.Equal("MatKhauTest@123", DienChiNhanh.Core.Security.PasswordProtector.TryUnprotect(cipher2));
        Assert.Null(DienChiNhanh.Core.Security.PasswordProtector.TryUnprotect(null));
        Assert.Null(DienChiNhanh.Core.Security.PasswordProtector.TryUnprotect("invalid-payload"));
    }

    [Fact]
    public async Task AdminPasswordManagement_CanViewAndChangeCustomerAndStaffPasswords_NonAdminForbidden()
    {
        await using var scope = await SqlServerTestScope.CreateInitializedAsync();
        await using var factory = CreateApiFactory(scope);

        using var adminClient = factory.CreateClient();
        var adminLoginRes = await adminClient.PostAsJsonAsync("/api/auth/login", new { username = "admin", password = "admin123" });
        Assert.Equal(HttpStatusCode.OK, adminLoginRes.StatusCode);
        var adminLoginPayload = await adminLoginRes.Content.ReadFromJsonAsync<JsonElement>(JsonOptions);
        var adminUserObj = adminLoginPayload.GetProperty("user");
        Assert.True(
            !adminUserObj.TryGetProperty("currentPassword", out var loginPwdProp) ||
            loginPwdProp.ValueKind == JsonValueKind.Null);

        var adminToken = adminLoginPayload.GetProperty("token").GetString()!;
        adminClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        // 1. Admin xem được mật khẩu hiện tại của cả tài khoản khách hàng và nhân viên
        var users = await adminClient.GetFromJsonAsync<List<UserDto>>("/api/users", JsonOptions);
        Assert.NotNull(users);
        var khUser = Assert.Single(users!, u => u.Username == "khachhang");
        var staffUser = Assert.Single(users!, u => u.Username == "nvkd01");
        Assert.Equal("123456", khUser.CurrentPassword);
        Assert.Equal("123456", staffUser.CurrentPassword);
        Assert.NotNull(khUser.CustomerId);

        // 2. Admin tra cứu theo customerId cũng thấy mật khẩu của khách hàng
        var byCust = await adminClient.GetFromJsonAsync<UserDto>($"/api/users/by-customer/{khUser.CustomerId}", JsonOptions);
        Assert.NotNull(byCust);
        Assert.Equal("khachhang", byCust!.Username);
        Assert.Equal("123456", byCust.CurrentPassword);

        // 3. Admin đổi mật khẩu khách hàng và mật khẩu nhân viên
        var changeKhRes = await adminClient.PostAsJsonAsync(
            $"/api/users/{khUser.Id}/password",
            new ChangeUserPasswordRequest("KhachMoi@2026"),
            JsonOptions);
        Assert.Equal(HttpStatusCode.OK, changeKhRes.StatusCode);
        var changedKh = await changeKhRes.Content.ReadFromJsonAsync<UserDto>(JsonOptions);
        Assert.Equal("KhachMoi@2026", changedKh!.CurrentPassword);

        var changeStaffRes = await adminClient.PostAsJsonAsync(
            $"/api/users/{staffUser.Id}/password",
            new ChangeUserPasswordRequest("NvkdMoi@2026"),
            JsonOptions);
        Assert.Equal(HttpStatusCode.OK, changeStaffRes.StatusCode);

        // 4. Mật khẩu cũ không đăng nhập được, mật khẩu mới đăng nhập thành công
        using var verifyClient = factory.CreateClient();
        var oldPassLogin = await verifyClient.PostAsJsonAsync("/api/auth/login", new { username = "khachhang", password = "123456" });
        Assert.Equal(HttpStatusCode.BadRequest, oldPassLogin.StatusCode);

        var newPassLogin = await verifyClient.PostAsJsonAsync("/api/auth/login", new { username = "khachhang", password = "KhachMoi@2026" });
        Assert.Equal(HttpStatusCode.OK, newPassLogin.StatusCode);
        var khPayload = await newPassLogin.Content.ReadFromJsonAsync<JsonElement>(JsonOptions);
        var khToken = khPayload.GetProperty("token").GetString()!;

        var newStaffLogin = await verifyClient.PostAsJsonAsync("/api/auth/login", new { username = "nvkd01", password = "NvkdMoi@2026" });
        Assert.Equal(HttpStatusCode.OK, newStaffLogin.StatusCode);
        var staffPayload = await newStaffLogin.Content.ReadFromJsonAsync<JsonElement>(JsonOptions);
        var staffToken = staffPayload.GetProperty("token").GetString()!;

        // 5. Khách hàng và NVKD bị chặn 403 khi xem danh sách hoặc đổi mật khẩu
        using var khClient = factory.CreateClient();
        khClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", khToken);
        Assert.Equal(HttpStatusCode.Forbidden, (await khClient.GetAsync("/api/users")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await khClient.GetAsync($"/api/users/by-customer/{khUser.CustomerId}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await khClient.PostAsJsonAsync($"/api/users/{staffUser.Id}/password", new ChangeUserPasswordRequest("Hack@123"), JsonOptions)).StatusCode);

        using var staffClient = factory.CreateClient();
        staffClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", staffToken);
        Assert.Equal(HttpStatusCode.Forbidden, (await staffClient.GetAsync("/api/users")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await staffClient.GetAsync($"/api/users/by-customer/{khUser.CustomerId}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await staffClient.PostAsJsonAsync($"/api/users/{khUser.Id}/password", new ChangeUserPasswordRequest("Hack@123"), JsonOptions)).StatusCode);
    }

    [Fact]
    public async Task PortalPage_IncludesCustomerSupportHotline_0346902527()
    {
        await using var scope = await SqlServerTestScope.CreateInitializedAsync();
        await using var factory = CreateApiFactory(scope);
        using var client = factory.CreateClient();

        var html = await client.GetStringAsync("/portal");
        Assert.Contains("0346 902 527", html);
        Assert.Contains("tel:0346902527", html);
    }

    private static WebApplicationFactory<Program> CreateApiFactory(SqlServerTestScope scope, string? sePayWebhookKey = null)
    {
        var dynamicFactory = (DynamicAppDbContextFactory)scope.ContextFactory;
        return new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Payment:WebhookSecret", WebhookSecret);
            if (!string.IsNullOrWhiteSpace(sePayWebhookKey))
            {
                builder.UseSetting("SePay:WebhookApiKey", sePayWebhookKey);
            }

            builder.ConfigureServices(services =>
            {
                services.RemoveAll<DynamicAppDbContextFactory>();
                services.RemoveAll<IDbContextFactory<AppDbContext>>();
                services.AddSingleton(dynamicFactory);
                services.AddSingleton<IDbContextFactory<AppDbContext>>(dynamicFactory);
            });
        });
    }

    private sealed class StubSePayMessageHandler(Func<HttpRequestMessage, string> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var json = responder(request);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json")
            });
        }
    }

    private static async Task<(string Token, string RefreshToken)> LoginAsync(HttpClient client, string username, string password)
    {
        var res = await client.PostAsJsonAsync("/api/v1/auth/login", new { username, password });
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var payload = await res.Content.ReadFromJsonAsync<JsonElement>(JsonOptions);
        return (
            payload.GetProperty("token").GetString()!,
            payload.GetProperty("refreshToken").GetString()!);
    }
}
