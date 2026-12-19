using System.Net;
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

public sealed class LogicFixesRegressionTests
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    [Fact]
    public async Task Bug1_InvoiceService_CalculatesHouseholdCount_MultiPurpose_AndThreeTimeSlots()
    {
        await using var scope = await SqlServerTestScope.CreateInitializedAsync();
        var customerService = new CustomerMeterService(scope.ContextFactory);
        var contractService = new ContractService(scope.ContextFactory);
        var readingService = new ReadingService(scope.ContextFactory);
        var inspectionService = new InspectionService(scope.ContextFactory);
        var invoiceService = new InvoiceService(scope.ContextFactory);

        // 1. PE01001290 (2 hộ dùng chung, 480 kWh) qua InvoiceService -> VD2 = 1.155.082 đ
        var pe1290 = Assert.Single(await customerService.SearchAsync("PE01001290"));
        var r1290 = await readingService.SaveDraftReadingAsync(pe1290.MeterId, 2026, 11, pe1290.InitialIndex + 480);
        var preview1290 = await invoiceService.PreviewByReadingAsync(r1290.Id);
        Assert.Equal(1_069_520, preview1290.Calculation.SubtotalVnd);
        Assert.Equal(85_562, preview1290.Calculation.VatAmountVnd);
        Assert.Equal(1_155_082, preview1290.Calculation.TotalVnd);

        var issued1290 = await invoiceService.IssueAsync(r1290.Id);
        Assert.Equal(1_155_082, issued1290.TotalVnd);

        // 2. PE01001295 (KD khác < 1kV, BT=1000, TĐ=400, CĐ=400) qua InvoiceService -> VD3 = 6.443.496 đ
        var pe1295 = Assert.Single(await customerService.SearchAsync("PE01001295"));
        var r1295 = await inspectionService.SaveAdvancedReadingAsync(new SaveAdvancedReadingRequest(
            MeterId: pe1295.MeterId,
            Year: 2026,
            Month: 11,
            NewIndex: pe1295.InitialIndex + 1000,
            NewIndexCd: 400,
            NewIndexTd: 400));
        var preview1295 = await invoiceService.PreviewByReadingAsync(r1295.Id);
        Assert.Equal(1800, preview1295.ConsumptionKwh);
        Assert.Equal(5_966_200, preview1295.Calculation.SubtotalVnd);
        Assert.Equal(477_296, preview1295.Calculation.VatAmountVnd);
        Assert.Equal(6_443_496, preview1295.Calculation.TotalVnd);

        var issued1295 = await invoiceService.IssueAsync(r1295.Id);
        Assert.Equal(6_443_496, issued1295.TotalVnd);

        // 3. Hợp đồng đa mục đích (60% SH + 40% KD_KHAC) trên 500 kWh qua InvoiceService
        var catalog = await contractService.GetCatalogAsync();
        var shId = catalog.TariffGroups.Single(g => g.Code == "SH").Id;
        var kdId = catalog.TariffGroups.Single(g => g.Code == "KD_KHAC").Id;

        var multiCust = await customerService.SaveAsync(new SaveCustomerMeterRequest(
            CustomerId: null,
            MeterId: null,
            CustomerCode: "PE01009970",
            FullName: "Hộ Đa Mục Đích",
            Address: "99 Giải Phóng",
            MeterSerialNumber: "CT-2026-9970",
            StartYear: 2026,
            StartMonth: 11,
            InitialIndex: 0,
            CustomerType: CustomerType.Household));

        await contractService.SaveContractAsync(new SaveContractRequest(
            Id: multiCust.ContractId,
            CustomerId: multiCust.CustomerId,
            ContractNumber: multiCust.ContractNumber!,
            ReadingRouteId: catalog.Routes[0].Id,
            HouseholdCount: 1,
            VoltageLevel: VoltageLevel.Low,
            Status: ContractStatus.Active,
            SignedDate: new DateOnly(2026, 11, 1),
            ServiceAddress: multiCust.Address,
            Purposes:
            [
                new ContractPurposeInput(shId, 60m),
                new ContractPurposeInput(kdId, 40m)
            ]));

        var rMulti = await readingService.SaveDraftReadingAsync(multiCust.MeterId, 2026, 11, 500);
        var issuedMulti = await invoiceService.IssueAsync(rMulti.Id);

        // 60% = 300 kWh SH (100*1901 + 100*2289 + 100*2894 = 708.400)
        // 40% = 200 kWh KD_KHAC phẳng giá BT (200*3089 = 617.800)
        // Tổng trước thuế = 1.326.200; VAT 8% = 106.096 -> Tổng = 1.432.296 đ
        Assert.Equal(1_326_200, issuedMulti.SubtotalVnd);
        Assert.Equal(106_096, issuedMulti.VatAmountVnd);
        Assert.Equal(1_432_296, issuedMulti.TotalVnd);
    }

    [Fact]
    public async Task Bug2_ReadingService_SaveDraft_AppliesHsnMultiplier_AndFlagsAnomaly30PercentAndZero()
    {
        await using var scope = await SqlServerTestScope.CreateInitializedAsync();
        var customerService = new CustomerMeterService(scope.ContextFactory);
        var readingService = new ReadingService(scope.ContextFactory);
        var inspectionService = new InspectionService(scope.ContextFactory);
        var invoiceService = new InvoiceService(scope.ContextFactory);

        var created = await customerService.SaveAsync(new SaveCustomerMeterRequest(
            CustomerId: null,
            MeterId: null,
            CustomerCode: "PE01009971",
            FullName: "Xưởng Có Hệ Số Nhân",
            Address: "15 Khu Công Nghiệp",
            MeterSerialNumber: "CT-2026-9971",
            StartYear: 2026,
            StartMonth: 11,
            InitialIndex: 100,
            CustomerType: CustomerType.Household));

        await using (var db = await scope.ContextFactory.CreateDbContextAsync())
        {
            var meter = await db.Meters.FirstAsync(m => m.Id == created.MeterId);
            meter.Multiplier = 10m;
            await db.SaveChangesAsync();
        }

        // 1. Kỳ 11/2026: delta 20 * HSN 10 = 200 kWh -> hợp lệ, phát hành thành công
        var nov = await readingService.SaveDraftReadingAsync(created.MeterId, 2026, 11, 120);
        Assert.Equal(200, nov.ConsumptionKwh);
        Assert.Equal(ReadingApprovalStatus.Approved, nov.ApprovalStatus);
        await invoiceService.IssueAsync(nov.Id);

        // 2. Kỳ 12/2026: 0 kWh (120 -> 120) -> gắn AnomalyWarning và chặn IssueAsync
        var decZero = await readingService.SaveDraftReadingAsync(created.MeterId, 2026, 12, 120);
        Assert.Equal(0, decZero.ConsumptionKwh);
        Assert.Equal(ReadingApprovalStatus.AnomalyWarning, decZero.ApprovalStatus);
        await Assert.ThrowsAsync<DomainValidationException>(() => invoiceService.IssueAsync(decZero.Id));

        // 3. Sửa nháp kỳ 12/2026 lên delta 30 * HSN 10 = 300 kWh (+50% >= 30%) -> vẫn gắn AnomalyWarning và chặn IssueAsync
        var decSpike = await readingService.SaveDraftReadingAsync(created.MeterId, 2026, 12, 150, RowVersionHelper.Encode(decZero.RowVersion));
        Assert.Equal(300, decSpike.ConsumptionKwh);
        Assert.Equal(ReadingApprovalStatus.AnomalyWarning, decSpike.ApprovalStatus);
        Assert.Equal(50m, decSpike.DeviationPercent);
        Assert.Contains("±30%", decSpike.AnomalyReason);
        await Assert.ThrowsAsync<DomainValidationException>(() => invoiceService.IssueAsync(decSpike.Id));

        // 4. Sau khi duyệt phúc tra -> phát hành thành công
        await inspectionService.ApproveReadingAsync(new ApproveReadingRequest(decSpike.Id, "nvkd01", FieldFindings: "Đã kiểm tra hợp lệ"));
        var issuedDec = await invoiceService.IssueAsync(decSpike.Id);
        Assert.Equal(300, issuedDec.ConsumptionKwh);
    }

    [Fact]
    public async Task Bug3_CustomerPortal_And_PublicLookup_ExcludeDraftPendingAndAdjustedInvoices()
    {
        await using var scope = await SqlServerTestScope.CreateInitializedAsync();
        var readingService = new ReadingService(scope.ContextFactory);
        var einvoiceService = new EInvoiceService(scope.ContextFactory);
        var portalService = new CustomerPortalService(scope.ContextFactory);

        var pe1289 = Assert.Single(await readingService.GetEntriesForPeriodAsync(2026, 11, "PE01001289"));
        await readingService.SaveDraftReadingAsync(pe1289.MeterId, 2026, 11, 12800);

        // Tạo hóa đơn nháp -> không được hiện ở Portal hay /api/public/lookup
        var draftBatch = await einvoiceService.RunDraftBillingAsync(new RunDraftBillingRequest(2026, 11));
        var draftId = Assert.Single(draftBatch.InvoiceIds);

        await using var factory = CreateApiFactory(scope);
        using var owner = factory.CreateClient();
        var login = await owner.PostAsJsonAsync("/api/auth/login", new { username = "khachhang", password = "123456" });
        var session = await login.Content.ReadFromJsonAsync<JsonElement>();
        owner.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", session.GetProperty("token").GetString());

        var portalDraft = await portalService.GetOverviewAsync("PE01001289");
        Assert.NotNull(portalDraft);
        Assert.Null(portalDraft!.LatestInvoice);
        Assert.Empty(portalDraft.History);

        var lookupDraftRes = await owner.GetAsync("/api/public/lookup?customerCode=PE01001289");
        Assert.Equal(HttpStatusCode.NotFound, lookupDraftRes.StatusCode);

        // Giả lập CQT lỗi (CHO_CAP_MA / PendingTaxCode) -> vẫn chưa được hiển thị công khai cho khách hàng
        await einvoiceService.PublishEInvoicesAsync(new PublishEInvoicesRequest(2026, 11, [draftId], SimulateFailureAtIndex: 1));

        var portalPending = await portalService.GetOverviewAsync("PE01001289");
        Assert.Null(portalPending!.LatestInvoice);
        Assert.Equal(HttpStatusCode.NotFound, (await owner.GetAsync("/api/public/lookup?customerCode=PE01001289")).StatusCode);

        // Retry cấp mã CQT thành công -> hiển thị hóa đơn gốc
        await einvoiceService.RetryPendingTaxCodesAsync(2026, 11);
        var portalPublished = await portalService.GetOverviewAsync("PE01001289");
        Assert.NotNull(portalPublished!.LatestInvoice);
        Assert.Equal(InvoiceStatus.Unpaid, portalPublished.LatestInvoice!.InvoiceStatus);
        Assert.Equal(HttpStatusCode.OK, (await owner.GetAsync("/api/public/lookup?customerCode=PE01001289")).StatusCode);

        // Lập hóa đơn thay thế -> hóa đơn gốc bị Adjusted không hiển thị, chỉ hiển thị hóa đơn thay thế
        var replacement = await einvoiceService.CreateAdjustmentInvoiceAsync(new CreateAdjustmentInvoiceRequest(
            draftId,
            InvoiceKind.Replacement,
            SurchargeVnd: 10_000,
            RefundVnd: 0,
            Reason: "Điều chỉnh phụ phí"));

        var portalAfterReplace = await portalService.GetOverviewAsync("PE01001289");
        Assert.NotNull(portalAfterReplace!.LatestInvoice);
        Assert.Equal(replacement.InvoiceNumber, portalAfterReplace.LatestInvoice!.InvoiceNumber);

        var lookupReplace = await owner.GetFromJsonAsync<JsonElement>("/api/public/lookup?customerCode=PE01001289", JsonOptions);
        Assert.Equal(replacement.InvoiceNumber, lookupReplace.GetProperty("invoiceNumber").GetString());
    }

    [Fact]
    public async Task Bug4_InvoiceService_CustomerIsolation_HidesDraftAndUnpublishedInvoices()
    {
        await using var scope = await SqlServerTestScope.CreateInitializedAsync();
        var customerService = new CustomerMeterService(scope.ContextFactory);
        var readingService = new ReadingService(scope.ContextFactory);
        var einvoiceService = new EInvoiceService(scope.ContextFactory);
        var invoiceService = new InvoiceService(scope.ContextFactory);

        var pe1289 = Assert.Single(await customerService.SearchAsync("PE01001289"));

        // 1. Chỉ số nháp (chưa tạo hóa đơn) -> Customer không được thấy trong GetItemsByPeriodAsync(All) hay Preview
        var reading = await readingService.SaveDraftReadingAsync(pe1289.MeterId, 2026, 11, 12800);
        Assert.Empty(await invoiceService.GetItemsByPeriodAsync(2026, 11, filter: InvoiceListFilter.All, onlyCustomerId: pe1289.CustomerId));
        await Assert.ThrowsAsync<DomainValidationException>(() =>
            invoiceService.PreviewByReadingAsync(reading.Id, onlyCustomerId: pe1289.CustomerId));

        // 2. Hóa đơn nháp (InvoiceStatus.Draft) -> Customer vẫn chưa thấy trong danh sách lẫn GetDetailAsync
        var draftBatch = await einvoiceService.RunDraftBillingAsync(new RunDraftBillingRequest(2026, 11));
        var draftInvoiceId = Assert.Single(draftBatch.InvoiceIds);

        Assert.Empty(await invoiceService.GetItemsByPeriodAsync(2026, 11, filter: InvoiceListFilter.All, onlyCustomerId: pe1289.CustomerId));
        Assert.Null(await invoiceService.GetDetailAsync(draftInvoiceId, onlyCustomerId: pe1289.CustomerId));

        // 3. Sau khi phát hành chính thức -> Customer thấy đúng hóa đơn của mình
        await einvoiceService.PublishEInvoicesAsync(new PublishEInvoicesRequest(2026, 11, [draftInvoiceId]));
        var customerItems = await invoiceService.GetItemsByPeriodAsync(2026, 11, filter: InvoiceListFilter.All, onlyCustomerId: pe1289.CustomerId);
        var onlyItem = Assert.Single(customerItems);
        Assert.Equal(draftInvoiceId, onlyItem.InvoiceId);

        var detail = await invoiceService.GetDetailAsync(draftInvoiceId, onlyCustomerId: pe1289.CustomerId);
        Assert.NotNull(detail);
        Assert.Equal(921_348, detail!.TotalVnd);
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
}
