using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using DienChiNhanh.Core.Entities;
using DienChiNhanh.Core.Security;
using DienChiNhanh.Data;
using DienChiNhanh.Data.Models;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace DienChiNhanh.Tests;

public sealed class Stage5WorkflowAndApiTests
{
    private const string WebhookSecret = "DienChiNhanh-VietQR-HMAC-Secret-2026!";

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
        var xml = await anonClient.GetStringAsync($"/api/v1/invoices/{invoiceId}/xml");
        Assert.Contains("<MCCQT>", xml);
        Assert.Contains(retryPublish.TaxCodes[0], xml);
        var html = await anonClient.GetStringAsync($"/api/v1/invoices/{invoiceId}/pdf");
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

        // Khách hàng tự thanh toán qua nút giả lập VietQR trên Cổng KH
        var portalPayRes = await anonClient.PostAsJsonAsync("/api/v1/portal/simulate-vietqr-pay", new { invoiceId });
        Assert.Equal(HttpStatusCode.OK, portalPayRes.StatusCode);

        // Kỹ thuật viên đi cắt điện nhưng hệ thống tự hủy lệnh vì KH vừa thanh toán
        var execRes = await meterClient.PostAsJsonAsync($"/api/v1/cutoffs/{order.Id}/execute", new { sealCode = "NIEM-999" });
        Assert.Equal(HttpStatusCode.OK, execRes.StatusCode);
        var exec = await execRes.Content.ReadFromJsonAsync<ExecuteCutoffResultDto>(JsonOptions);
        Assert.True(exec!.CancelledDueToPayment);
        Assert.Equal(CutoffOrderStatus.CancelledPaid, exec.FinalStatus);

        // Kiểm tra thêm các route Cổng KH (overview, estimate, submit request)
        var overview = await anonClient.GetFromJsonAsync<CustomerPortalOverviewDto>("/api/v1/portal/overview?customerCode=PE01001290", JsonOptions);
        Assert.Equal("PE01001290", overview!.CustomerCode);

        var estimateRes = await anonClient.GetAsync("/api/v1/portal/estimate?kwh=250&householdCount=1");
        Assert.Equal(HttpStatusCode.OK, estimateRes.StatusCode);

        var reqRes = await anonClient.PostAsJsonAsync("/api/v1/portal/requests", new SubmitCustomerRequestDto(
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
