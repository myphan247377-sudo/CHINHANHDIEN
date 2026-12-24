using System.Net;
using System.Text;
using System.Text.Json;
using DienChiNhanh.Core.Entities;
using DienChiNhanh.Data;
using DienChiNhanh.Data.Models;
using DienChiNhanh.Data.Services;
using Microsoft.EntityFrameworkCore;

namespace DienChiNhanh.Tests;

public sealed class SePayNumericCustomerTests
{
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task NumericCustomer_QrContentSettlesOnce_WithTwoTransfersAndReplay(bool webhook, bool bankWrapper)
    {
        await using var scope = await SqlServerTestScope.CreateInitializedAsync();
        var invoiceId = await CreateInvoiceAsync(scope);
        var qr = await new VietQrPaymentService(scope.ContextFactory).CreateDynamicQrAsync(invoiceId);
        Assert.EndsWith(" 01", qr.TransferContent);
        var content = bankWrapper ? "163730511841" + qr.TransferContent + "CHUYEN TIENMOMO" : qr.TransferContent;
        var settings = new SePaySettings(ApiToken: "local-test", AccountNumber: "123", WebhookApiKey: "local-test");
        var response = Transactions(content, qr.AmountVnd, 91001, 91002);
        var service = new SePayVerificationService(scope.ContextFactory, new StubHandler(() => response), settings);
        var payload = new SePayWebhookPayload(91001, "TPBank", "2026-12-24", "123", null,
            content, "in", qr.AmountVnd, null, null, "test-ref", null);

        var first = webhook
            ? (await service.ProcessSePayWebhookAsync(payload, "Apikey local-test")).Result
            : await service.VerifyInvoicePaymentAsync(invoiceId);
        Assert.True(first.Paid);
        Assert.False(first.AlreadyPaid);

        // The second bank transfer has a different ID but must not create another receipt.
        response = Transactions(content, qr.AmountVnd, 91002);
        var second = webhook
            ? (await service.ProcessSePayWebhookAsync(payload with { Id = 91002 }, "Apikey local-test")).Result
            : await service.VerifyInvoicePaymentAsync(invoiceId);
        Assert.False(second.Paid && !second.AlreadyPaid);
        var replay = (await service.ProcessSePayWebhookAsync(payload, "Apikey local-test")).Result;
        Assert.True(replay.AlreadyPaid);
        Assert.True((await service.VerifyInvoicePaymentAsync(invoiceId)).AlreadyPaid);

        await using var db = scope.ContextFactory.CreateDbContext();
        var payment = Assert.Single(await db.Payments.Where(p => p.InvoiceId == invoiceId).ToListAsync());
        Assert.Equal(qr.AmountVnd, payment.AmountVnd);
        Assert.Equal("SEPAY-91001", payment.BankReferenceCode);
        Assert.False(await db.Payments.AnyAsync(p => p.BankReferenceCode == "SEPAY-91002"));
        Assert.Equal(InvoiceStatus.Paid, (await db.Invoices.FindAsync(invoiceId))!.InvoiceStatus);
    }

    [Fact]
    public async Task NumericCustomer_RejectsLongerInvoiceWrongCustomerAndAmbiguousContent()
    {
        await using var scope = await SqlServerTestScope.CreateInitializedAsync();
        var invoiceId = await CreateInvoiceAsync(scope);
        var qr = await new VietQrPaymentService(scope.ContextFactory).CreateDynamicQrAsync(invoiceId);
        var key = SePayVerificationService.NormalizeAlphanumeric(qr.InvoiceNumber);
        var response = "";
        var settings = new SePaySettings(ApiToken: "local-test", AccountNumber: "123", WebhookApiKey: "local-test");
        var service = new SePayVerificationService(scope.ContextFactory, new StubHandler(() => response), settings);
        foreach (var content in new[] {
            $"TTDIEN {key}5", $"TTDIEN {key}01", $"TTDIEN {key} 02",
            $"TTDIEN {key} 010", $"TTDIEN {key} 01 TTDIEN {key} 01" })
        {
            response = Transactions(content, qr.AmountVnd, 92001);
            Assert.False((await service.VerifyInvoicePaymentAsync(invoiceId)).Paid);
            var result = await service.ProcessSePayWebhookAsync(new SePayWebhookPayload(
                92001, "TPBank", "2026-12-24", "123", null, content, "in", qr.AmountVnd,
                null, null, "test-ref", null), "Apikey local-test");
            Assert.False(result.Result.Paid);
        }
        await using var db = scope.ContextFactory.CreateDbContext();
        Assert.Empty(await db.Payments.Where(p => p.InvoiceId == invoiceId).ToListAsync());
    }

    private static async Task<int> CreateInvoiceAsync(SqlServerTestScope scope)
    {
        var customer = Assert.Single(await new CustomerMeterService(scope.ContextFactory).SearchAsync("PE01001289"));
        var reading = await new ReadingService(scope.ContextFactory).SaveDraftReadingAsync(
            customer.MeterId, 2026, 11, customer.InitialIndex + 175);
        var issued = await new InvoiceService(scope.ContextFactory).IssueAsync(reading.Id);
        await using var db = scope.ContextFactory.CreateDbContext();
        (await db.Invoices.FindAsync(issued.InvoiceId))!.CustomerCodeSnapshot = "01";
        await db.SaveChangesAsync();
        return issued.InvoiceId;
    }

    private static string Transactions(string content, long amount, params long[] ids) =>
        JsonSerializer.Serialize(new { transactions = ids.Select(id => new {
            id, account_number = "123", amount_in = amount, amount_out = 0,
            transaction_content = content, transaction_date = "2026-12-24", code = ""
        }) });

    private sealed class StubHandler(Func<string> response) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) {
                Content = new StringContent(response(), Encoding.UTF8, "application/json")
            });
    }
}
