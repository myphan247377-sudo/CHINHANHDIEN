using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using DienChiNhanh.Core.Billing;
using DienChiNhanh.Core.Entities;
using DienChiNhanh.Data;
using DienChiNhanh.Data.Models;
using DienChiNhanh.Data.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace DienChiNhanh.Tests;

// Hồi quy từ báo cáo 17/12. Mỗi thử nghiệm dùng một CSDL SQL Server tạm.
public class BillingSafetyTests
{
    internal static async Task MakeOverdue(SqlServerTestScope scope, int id)
    {
        await using var db = scope.ContextFactory.CreateDbContext();
        (await db.Invoices.SingleAsync(i => i.Id == id)).DueDate = DateOnly.FromDateTime(DateTime.Today.AddDays(-20));
        await db.SaveChangesAsync();
        await new DebtCutoffService(scope.ContextFactory).ScanOverdueAndRemindAsync();
    }

    internal static async Task Waited24Hours(SqlServerTestScope scope, int id)
    {
        await using var db = scope.ContextFactory.CreateDbContext();
        (await db.CutoffOrders.SingleAsync(o => o.Id == id)).ApprovedAt = DateTime.UtcNow.AddHours(-25);
        await db.SaveChangesAsync();
    }

    private static WebApplicationFactory<Program> Api(SqlServerTestScope scope) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(b => {
            b.ConfigureServices(s => {
                s.RemoveAll<DynamicAppDbContextFactory>();
                s.RemoveAll<IDbContextFactory<AppDbContext>>();
                var f = (DynamicAppDbContextFactory)scope.ContextFactory;
                s.AddSingleton(f);
                s.AddSingleton<IDbContextFactory<AppDbContext>>(f);
            });
        });

    private static async Task<JsonElement> Login(HttpClient client, string username = "khachhang", string password = "123456")
    {
        var r = await client.PostAsJsonAsync("/api/v1/auth/login", new { username, password });
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var j = await r.Content.ReadFromJsonAsync<JsonElement>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", j.GetProperty("token").GetString());
        return j;
    }

    private static async Task<MeterReading> Reading(SqlServerTestScope s, int kwh = 350)
    {
        var c = Assert.Single(await new CustomerMeterService(s.ContextFactory).SearchAsync("PE01001289"));
        return await new ReadingService(s.ContextFactory).SaveDraftReadingAsync(c.MeterId, 2026, 11, c.InitialIndex + kwh);
    }
    private static async Task<InvoiceDetailDto> Invoice(SqlServerTestScope s) =>
        await new InvoiceService(s.ContextFactory).IssueAsync((await Reading(s)).Id);

    [Theory]
    [InlineData("/api/customers")]
    [InlineData("/api/readings?year=2026&month=11")]
    [InlineData("/api/dashboard?year=2026&month=11")]
    [InlineData("/api/reports/period?year=2026&month=11")]
    public async Task CustomerMustNotReadInternalLegacyEndpoints(string path)
    {
        await using var s = await SqlServerTestScope.CreateInitializedAsync();
        await using var api = Api(s); using var client = api.CreateClient();
        await Login(client);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync(path)).StatusCode);
    }

    [Fact]
    public async Task AnonymousMustNotSettleInvoiceThroughSimulation()
    {
        await using var s = await SqlServerTestScope.CreateInitializedAsync();
        var inv = await Invoice(s);
        await using var api = Api(s); using var client = api.CreateClient();
        var response = await client.PostAsJsonAsync("/api/v1/portal/simulate-vietqr-pay", new { invoiceId = inv.InvoiceId });
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task DisabledUserMustNotKeepUsingAccessToken()
    {
        await using var s = await SqlServerTestScope.CreateInitializedAsync();
        await using var api = Api(s); using var client = api.CreateClient();
        var login = await Login(client);
        await new AuthService(s.ContextFactory).SetUserActiveAsync(login.GetProperty("user").GetProperty("id").GetInt32(), false);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/invoices?year=2026&month=11")).StatusCode);
    }

    [Fact]
    public async Task LogoutMustRevokeRefreshToken()
    {
        await using var s = await SqlServerTestScope.CreateInitializedAsync();
        await using var api = Api(s); using var client = api.CreateClient();
        var login = await Login(client);
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync("/api/auth/logout", new { })).StatusCode);
        client.DefaultRequestHeaders.Authorization = null;
        var r = await client.PostAsJsonAsync("/api/v1/auth/refresh", new { refreshToken = login.GetProperty("refreshToken").GetString() });
        Assert.False(r.IsSuccessStatusCode, "Refresh token remains valid after logout.");
    }

    [Fact]
    public void ThreeTimeSlotMultiPurposeMustConserveKwh()
    {
        var result = TariffCalculator.CalculateAdvanced(new AdvancedBillingRequest(
            [new MeterReadingSegment(0, 1000)],
            [new TariffPeriodSegment("audit", new(2026,11,1), new(2026,11,30), 30, 8m,
                [new("FLAT", "Flat", TariffPricingMode.Flat, 50m, FlatPrice: 2000m),
                 new("TOU", "Three slots", TariffPricingMode.ThreeTimeSlot, 50m, NormalPrice: 2000m, OffPeakPrice: 1000m, PeakPrice: 3000m, TimeSlotUsage: new(600,200,200))]) ]));
        Assert.Equal(result.ConsumptionKwh, result.Lines.Sum(l => l.Kwh));
    }

    [Fact]
    public void ThreeTimeSlotPriceSplitMustConserveKwh()
    {
        PurposeTariffAllocation[] allocations = [new("TOU", "Three slots", TariffPricingMode.ThreeTimeSlot, 100m, NormalPrice: 2000m, OffPeakPrice: 1000m, PeakPrice: 3000m, TimeSlotUsage: new(600,200,200))];
        var result = TariffCalculator.CalculateAdvanced(new AdvancedBillingRequest(
            [new MeterReadingSegment(0, 1000)],
            [new("old", new(2026,11,1), new(2026,11,15),30,8m,allocations),
             new("new", new(2026,11,16),new(2026,11,30),30,8m,allocations)]));
        Assert.Equal(result.ConsumptionKwh, result.Lines.Sum(l => l.Kwh));
    }

    [Fact]
    public async Task InspectionApprovalMustKeepAllThreeRegisters()
    {
        await using var s = await SqlServerTestScope.CreateInitializedAsync();
        var c = Assert.Single(await new CustomerMeterService(s.ContextFactory).SearchAsync("PE01001295"));
        var service = new InspectionService(s.ContextFactory);
        var r = await service.SaveAdvancedReadingAsync(new(c.MeterId,2026,11,c.InitialIndex+1000,400,400));
        Assert.Equal(1800, r.ConsumptionKwh);
        var approved = await service.ApproveReadingAsync(new(r.Id,"audit",r.NewIndex));
        Assert.Equal(1800, approved.ConsumptionKwh);
    }

    [Fact]
    public async Task DraftInvoiceMustReflectCorrectedReadingBeforePublish()
    {
        await using var s = await SqlServerTestScope.CreateInitializedAsync();
        var r = await Reading(s);
        var service = new EInvoiceService(s.ContextFactory);
        var draft = await service.RunDraftBillingAsync(new(2026,11));
        Assert.Equal(1,draft.CreatedCount);
        await new ReadingService(s.ContextFactory).SaveDraftReadingAsync(r.MeterId,2026,11,r.OldIndex+450);
        await service.RunDraftBillingAsync(new(2026,11));
        await service.PublishEInvoicesAsync(new(2026,11));
        var detail = await new InvoiceService(s.ContextFactory).GetDetailAsync(draft.InvoiceIds.Single());
        Assert.Equal(450, detail!.ConsumptionKwh);
    }

    [Fact]
    public async Task NormalAndElectronicBillingMustAgreeOnMidPeriodPriceChange()
    {
        await using var s = await SqlServerTestScope.CreateInitializedAsync();
        await new TariffService(s.ContextFactory).SaveAsync(new(null,new(2026,11,16),"AUDIT change",800,[new(1,null,10000)]));
        var r = await Reading(s);
        var normal = await new InvoiceService(s.ContextFactory).PreviewByReadingAsync(r.Id);
        var e = await new EInvoiceService(s.ContextFactory).RunDraftBillingAsync(new(2026,11));
        var detail = await new InvoiceService(s.ContextFactory).GetDetailAsync(e.InvoiceIds.Single());
        Assert.Equal(normal.Calculation.TotalVnd, detail!.TotalVnd);
    }

    [Fact]
    public async Task PendingTaxInvoiceMustNotAcceptCounterPayment()
    {
        await using var s = await SqlServerTestScope.CreateInitializedAsync();
        await Reading(s);
        var e = new EInvoiceService(s.ContextFactory);
        var draft = await e.RunDraftBillingAsync(new(2026,11));
        await e.PublishEInvoicesAsync(new(2026,11,SimulateFailureAtIndex:1));
        await Assert.ThrowsAsync<DomainValidationException>(() => new PaymentService(s.ContextFactory).RecordFullPaymentAsync(draft.InvoiceIds.Single()));
    }

    [Fact]
    public async Task CutoffMustNotExecuteWithoutApprovalAndWaitingPeriod()
    {
        await using var s = await SqlServerTestScope.CreateInitializedAsync();
        var inv = await Invoice(s);
        var service = new DebtCutoffService(s.ContextFactory);
        await Assert.ThrowsAsync<DomainValidationException>(() => service.ProposeCutoffAsync(new(inv.InvoiceId,"audit")));
        await MakeOverdue(s, inv.InvoiceId);
        var order = await service.ProposeCutoffAsync(new(inv.InvoiceId,"audit"));
        await Assert.ThrowsAsync<DomainValidationException>(() => service.ExecuteCutoffAsync(new(order.Id,"audit","seal")));
        await service.ApproveCutoffAsync(order.Id,"director");
        await Assert.ThrowsAsync<DomainValidationException>(() => service.ExecuteCutoffAsync(new(order.Id,"audit","seal")));
    }

    [Fact]
    public async Task ReconnectMustNotProceedWhileInvoiceUnpaid()
    {
        await using var s = await SqlServerTestScope.CreateInitializedAsync();
        var inv = await Invoice(s);
        var service = new DebtCutoffService(s.ContextFactory);
        await MakeOverdue(s, inv.InvoiceId);
        var order = await service.ProposeCutoffAsync(new(inv.InvoiceId,"audit"));
        await service.ApproveCutoffAsync(order.Id,"director");
        await Waited24Hours(s, order.Id);
        await service.ExecuteCutoffAsync(new(order.Id,"audit","seal"));
        await Assert.ThrowsAsync<DomainValidationException>(() => service.ExecuteReconnectAsync(order.Id,"audit"));
    }

    [Fact]
    public async Task PayingOneInvoiceMustNotReactivateContractWithAnotherCutoffDebt()
    {
        await using var s = await SqlServerTestScope.CreateInitializedAsync();
        var inv1 = await Invoice(s);
        var reading = await new ReadingService(s.ContextFactory).SaveDraftReadingAsync(inv1.MeterId,2026,12,inv1.NewIndex+350);
        var inv2 = await new InvoiceService(s.ContextFactory).IssueAsync(reading.Id);
        var cutoff = new DebtCutoffService(s.ContextFactory);
        await MakeOverdue(s, inv2.InvoiceId);
        var order = await cutoff.ProposeCutoffAsync(new(inv2.InvoiceId,"audit"));
        await cutoff.ApproveCutoffAsync(order.Id,"director");
        await Waited24Hours(s, order.Id);
        await cutoff.ExecuteCutoffAsync(new(order.Id,"audit","seal"));
        await new PaymentService(s.ContextFactory).RecordFullPaymentAsync(inv1.InvoiceId);
        await using var db = await s.ContextFactory.CreateDbContextAsync();
        var contract = await db.ElectricityContracts.SingleAsync(c => c.Id == db.Meters.Where(m=>m.Id==inv1.MeterId).Select(m=>m.ContractId).First());
        Assert.Equal(ContractStatus.SuspendedForDebt,contract.Status);
    }

    [Fact]
    public async Task ReplacingPaidInvoiceMustNotLoseCollectedAmountInReport()
    {
        await using var s = await SqlServerTestScope.CreateInitializedAsync();
        var inv = await Invoice(s);
        await new PaymentService(s.ContextFactory).RecordFullPaymentAsync(inv.InvoiceId);
        await new EInvoiceService(s.ContextFactory).CreateAdjustmentInvoiceAsync(new(inv.InvoiceId,InvoiceKind.Replacement,0,0,"Correct details"));
        var report = await new ReportService(s.ContextFactory).GetPeriodReportAsync(2026,11);
        Assert.Equal(inv.TotalVnd,report.TotalCollectedVnd);
    }

    [Fact]
    public async Task NewContractMustBeAttachedToCustomerMeter()
    {
        await using var s = await SqlServerTestScope.CreateInitializedAsync();
        var c = Assert.Single(await new CustomerMeterService(s.ContextFactory).SearchAsync("PE01001289"));
        var service = new ContractService(s.ContextFactory);
        var catalog = await service.GetCatalogAsync();
        var created = await service.SaveContractAsync(new(null,c.CustomerId,"AUDIT-NEW",null,3,VoltageLevel.Low,ContractStatus.Active,new(2026,11,1),c.Address,[new(catalog.TariffGroups.Single(x=>x.Code=="SH").Id,100m)]));
        Assert.True(created.ActiveMeterCount > 0,"The contract saved by the UI has no meter; billing keeps using the previous contract.");
    }

    [Fact]
    public async Task Extra_SePayWebhookMustRejectWrongReceivingAccount()
    {
        await using var s = await SqlServerTestScope.CreateInitializedAsync();
        var inv = await Invoice(s);
        var service = new SePayVerificationService(s.ContextFactory, settingsOverride: new SePaySettings(AccountNumber:"AUDIT-EXPECTED",WebhookApiKey:"audit-local-only"));
        var result = await service.ProcessSePayWebhookAsync(new SePayWebhookPayload(987654,"TPBank","2026-12-17 12:00:00","AUDIT-WRONG",null,"TTDIEN "+inv.InvoiceNumber,"in",inv.TotalVnd,null,null,"audit-ref",null),"Apikey audit-local-only");
        Assert.False(result.Result.Paid,"Webhook for a different receiving account settled the invoice.");
    }

    [Fact]
    public async Task Extra_AdjustmentMustNotEraseOriginalUnpaidDebt()
    {
        await using var s = await SqlServerTestScope.CreateInitializedAsync();
        var inv = await Invoice(s);
        await new EInvoiceService(s.ContextFactory).CreateAdjustmentInvoiceAsync(new(inv.InvoiceId,InvoiceKind.Adjustment,100000,0,"Additional charge"));
        var report = await new ReportService(s.ContextFactory).GetPeriodReportAsync(2026,11);
        Assert.Equal(inv.TotalVnd+108000,report.TotalRemainingVnd);
    }

    [Fact]
    public async Task Extra_AdvancedReadingMustRejectInactiveMeter()
    {
        await using var s = await SqlServerTestScope.CreateInitializedAsync();
        var service = new CustomerMeterService(s.ContextFactory);
        var c = Assert.Single(await service.SearchAsync("PE01001289"));
        await service.SetActiveAsync(c.MeterId,false);
        await Assert.ThrowsAsync<DomainValidationException>(() => new InspectionService(s.ContextFactory).SaveAdvancedReadingAsync(new(c.MeterId,2026,11,c.InitialIndex+350)));
    }

    [Fact]
    public async Task Extra_EstimateMustNotUseFutureTariff()
    {
        await using var s = await SqlServerTestScope.CreateInitializedAsync();
        var portal = new CustomerPortalService(s.ContextFactory);
        var before = await portal.EstimateBillAsync(350);
        await new TariffService(s.ContextFactory).SaveAsync(new(null,DateOnly.FromDateTime(DateTime.Today).AddYears(1),"Future audit tariff",800,[new(1,null,1)]));
        var after = await portal.EstimateBillAsync(350);
        Assert.Equal(before.TotalVnd,after.TotalVnd);
    }

    [Fact]
    public async Task Extra_NormalAndElectronicBillingMustAgreeOnPartialPeriod()
    {
        await using var s = await SqlServerTestScope.CreateInitializedAsync();
        var r = await Reading(s,210);
        await using(var db = await s.ContextFactory.CreateDbContextAsync())
        {
            var period = await db.BillingPeriods.SingleAsync(x=>x.Year==2026&&x.Month==11);
            period.FromDate=new(2026,11,16); period.ToDate=new(2026,11,30);
            await db.SaveChangesAsync();
        }
        var preview = await new InvoiceService(s.ContextFactory).PreviewByReadingAsync(r.Id);
        var draft = await new EInvoiceService(s.ContextFactory).RunDraftBillingAsync(new(2026,11));
        var detail = await new InvoiceService(s.ContextFactory).GetDetailAsync(draft.InvoiceIds.Single());
        Assert.Equal(preview.Calculation.TotalVnd,detail!.TotalVnd);
    }

    [Fact]
    public async Task Extra_NormalAndElectronicBillingMustAgreeOnCustomBusinessTariff()
    {
        await using var s = await SqlServerTestScope.CreateInitializedAsync();
        await new TariffService(s.ContextFactory).SaveAsync(new(null,new(2026,11,1),"Business audit tiers",800,[new(1,100,1000),new(2,null,2000)],CustomerType.Business));
        var c = Assert.Single(await new CustomerMeterService(s.ContextFactory).SearchAsync("PE01001295"));
        var r = await new ReadingService(s.ContextFactory).SaveDraftReadingAsync(c.MeterId,2026,11,c.InitialIndex+150);
        var preview = await new InvoiceService(s.ContextFactory).PreviewByReadingAsync(r.Id);
        var draft = await new EInvoiceService(s.ContextFactory).RunDraftBillingAsync(new(2026,11));
        var detail = await new InvoiceService(s.ContextFactory).GetDetailAsync(draft.InvoiceIds.Single());
        Assert.Equal(preview.Calculation.TotalVnd,detail!.TotalVnd);
    }

    [Fact]
    public async Task Extra_AnonymousMustNotReadDraftInvoiceXml()
    {
        await using var s = await SqlServerTestScope.CreateInitializedAsync();
        await Reading(s);
        var draft = await new EInvoiceService(s.ContextFactory).RunDraftBillingAsync(new(2026,11));
        await using var api = Api(s); using var client = api.CreateClient();
        var response = await client.GetAsync($"/api/v1/invoices/{draft.InvoiceIds.Single()}/xml");
        Assert.False(response.IsSuccessStatusCode,"An unauthenticated caller can retrieve draft invoice XML by ID.");
    }

    [Fact]
    public async Task ChangingCustomerTypeMustUpdateDefaultContractPurpose()
    {
        await using var s = await SqlServerTestScope.CreateInitializedAsync();
        var service = new CustomerMeterService(s.ContextFactory);
        var c = Assert.Single(await service.SearchAsync("PE01001289"));
        await service.SaveAsync(new(c.CustomerId,c.MeterId,c.CustomerCode,c.FullName,c.Address,c.MeterSerialNumber,c.StartYear,c.StartMonth,c.InitialIndex,CustomerType.Business));
        await using var db = await s.ContextFactory.CreateDbContextAsync();
        var p = await db.ContractPurposes.Include(x=>x.TariffGroup).SingleAsync(x=>x.ContractId==c.ContractId);
        Assert.Equal("KD_KHAC",p.TariffGroup.Code);
    }

    [Fact]
    public void MixedPurposesAndPriceSplit_PreserveNonDivisibleRegisterTotals()
    {
        PurposeTariffAllocation Purpose(string code, decimal pct) =>
            new(code, code, TariffPricingMode.ThreeTimeSlot, pct, NormalPrice: 2000,
                OffPeakPrice: 1000, PeakPrice: 3000, TimeSlotUsage: new(601, 201, 199));
        var purposes = new[] { Purpose("A", 35), Purpose("B", 65) };
        var bill = TariffCalculator.CalculateAdvanced(new AdvancedBillingRequest(
            [new(0, 1001)], [new("A", new(2026,11,1), new(2026,11,16), 30, 8, purposes),
                            new("B", new(2026,11,17), new(2026,11,30), 30, 8, purposes)]));
        Assert.Equal(1001, bill.Lines.Sum(l => l.Kwh));
        Assert.Equal(601, bill.Lines.Where(l => l.UnitPriceVnd == 2000).Sum(l => l.Kwh));
        Assert.Equal(201, bill.Lines.Where(l => l.UnitPriceVnd == 1000).Sum(l => l.Kwh));
        Assert.Equal(199, bill.Lines.Where(l => l.UnitPriceVnd == 3000).Sum(l => l.Kwh));
    }

    [Fact]
    public async Task CustomerPortal_RequiresOwnerAndRejectsAnonymousAccess()
    {
        await using var s = await SqlServerTestScope.CreateInitializedAsync();
        var inv = await Invoice(s);
        await using var api = Api(s);
        using var client = api.CreateClient();
        const string url = "/api/v1/portal/overview?customerCode=";
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(url + "PE01001289")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync($"/api/v1/invoices/{inv.InvoiceId}/pdf")).StatusCode);
        await Login(client);
        var owner = await client.GetFromJsonAsync<JsonElement>(url + "PE01001289");
        Assert.Equal("PE01001289", owner.GetProperty("customerCode").GetString());
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(url + "PE01001290")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsync("/hubs/branch/negotiate?negotiateVersion=1", null)).StatusCode);
        await client.PostAsJsonAsync("/api/auth/logout", new {});
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(url + "PE01001289")).StatusCode);
    }

    [Fact]
    public async Task Payment_RequiresVerifiedTransactionAndExactReference()
    {
        await using var s = await SqlServerTestScope.CreateInitializedAsync();
        var inv = await Invoice(s);
        var qr = new VietQrPaymentService(s.ContextFactory);
        Assert.Equal(401, (await qr.ProcessBankWebhookAsync(new("ref",inv.InvoiceId,inv.TotalVnd,""), null)).StatusCode);
        await Assert.ThrowsAsync<DomainValidationException>(() =>
            new PaymentService(s.ContextFactory).RecordFullPaymentAsync(inv.InvoiceId, paymentMethod: PaymentMethod.BankTransfer));
        var service = new SePayVerificationService(s.ContextFactory, settingsOverride:
            new SePaySettings(AccountNumber:"123", WebhookApiKey:"test"));
        var tx = new SePayWebhookPayload(86,"TPBank","2026-12-19","123",null,
            "TTDIEN " + inv.InvoiceNumber,"in",inv.TotalVnd,null,null,"Ref",null);
        Assert.False((await service.ProcessSePayWebhookAsync(tx with { Content = tx.Content + "5" }, "Apikey test")).Result.Paid);
        Assert.False((await service.ProcessSePayWebhookAsync(tx with { TransferAmount = inv.TotalVnd + 1 }, "Apikey test")).Result.Paid);
        Assert.False((await service.ProcessSePayWebhookAsync(tx with { TransferType = "out" }, "Apikey test")).Result.Paid);
        Assert.True((await service.ProcessSePayWebhookAsync(tx, "Apikey test")).Result.Paid);
        Assert.True((await service.ProcessSePayWebhookAsync(tx with { ReferenceCode = "other" }, "Apikey test")).Result.AlreadyPaid);
        await using var db = s.ContextFactory.CreateDbContext();
        Assert.Single(await db.Payments.ToListAsync());
    }

    [Fact]
    public async Task PartialRefundAndReplacement_KeepOneBalanceAndOnePayment()
    {
        await using var s = await SqlServerTestScope.CreateInitializedAsync();
        var inv = await Invoice(s);
        var e = new EInvoiceService(s.ContextFactory);
        var reduced = await e.CreateAdjustmentInvoiceAsync(new(inv.InvoiceId, InvoiceKind.Adjustment,0,10000,"Giảm tiền"));
        Assert.Equal(inv.TotalVnd - 10800, reduced.TotalVnd);
        var payments = new PaymentService(s.ContextFactory);
        await Assert.ThrowsAsync<DomainValidationException>(() => payments.RecordFullPaymentAsync(inv.InvoiceId));
        await payments.RecordFullPaymentAsync(reduced.InvoiceId);
        var replacement = await e.CreateAdjustmentInvoiceAsync(new(reduced.InvoiceId,InvoiceKind.Replacement,0,0,"Sửa thông tin"));
        Assert.True(replacement.IsPaid);
        await Assert.ThrowsAsync<DomainValidationException>(() => payments.RecordFullPaymentAsync(replacement.InvoiceId));
        var report = await new ReportService(s.ContextFactory).GetPeriodReportAsync(2026,11);
        Assert.Equal(reduced.TotalVnd, report.TotalCollectedVnd);
        Assert.Equal(0, report.TotalRemainingVnd);
        Assert.Single(await new InvoiceService(s.ContextFactory).GetItemsByPeriodAsync(2026,11));
    }
}
