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
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace DienChiNhanh.Tests;

public sealed class Stage3ApiAndConcurrencyTests
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    [Fact]
    public async Task CustomerMeterService_StaleRowVersion_ThrowsConcurrencyValidation()
    {
        await using var scope = await SqlServerTestScope.CreateInitializedAsync();
        var service = new CustomerMeterService(scope.ContextFactory);

        var items = await service.SearchAsync("PE01001289");
        var kh = Assert.Single(items);
        Assert.False(string.IsNullOrWhiteSpace(kh.CustomerRowVersion));

        var updatedFirst = await service.SaveAsync(new SaveCustomerMeterRequest(
            CustomerId: kh.CustomerId,
            MeterId: kh.MeterId,
            CustomerCode: kh.CustomerCode,
            FullName: "Nguyễn Hoàng Nam (Lần 1)",
            Address: kh.Address,
            MeterSerialNumber: kh.MeterSerialNumber,
            StartYear: kh.StartYear,
            StartMonth: kh.StartMonth,
            InitialIndex: kh.InitialIndex,
            CustomerType: kh.CustomerType,
            CustomerRowVersion: kh.CustomerRowVersion));

        Assert.NotEqual(kh.CustomerRowVersion, updatedFirst.CustomerRowVersion);

        var ex = await Assert.ThrowsAsync<DomainValidationException>(() =>
            service.SaveAsync(new SaveCustomerMeterRequest(
                CustomerId: kh.CustomerId,
                MeterId: kh.MeterId,
                CustomerCode: kh.CustomerCode,
                FullName: "Nguyễn Hoàng Nam (Ghi đè cũ)",
                Address: kh.Address,
                MeterSerialNumber: kh.MeterSerialNumber,
                StartYear: kh.StartYear,
                StartMonth: kh.StartMonth,
                InitialIndex: kh.InitialIndex,
                CustomerType: kh.CustomerType,
                CustomerRowVersion: kh.CustomerRowVersion)));

        Assert.Contains("RowVersion", ex.FieldName ?? string.Empty);
    }

    [Fact]
    public async Task ReadingService_StaleRowVersion_ThrowsConcurrencyValidation()
    {
        await using var scope = await SqlServerTestScope.CreateInitializedAsync();
        var customerService = new CustomerMeterService(scope.ContextFactory);
        var readingService = new ReadingService(scope.ContextFactory);

        var kh = Assert.Single(await customerService.SearchAsync("PE01001289"));

        await readingService.SaveDraftReadingAsync(kh.MeterId, 2026, 11, 12500);
        var entriesAfterFirstSave = await readingService.GetEntriesForPeriodAsync(2026, 11, "PE01001289");
        var entry = Assert.Single(entriesAfterFirstSave);
        Assert.False(string.IsNullOrWhiteSpace(entry.RowVersion));

        // Cập nhật lần 2 với RowVersion mới nhất -> thành công.
        await readingService.SaveDraftReadingAsync(kh.MeterId, 2026, 11, 12515, entry.RowVersion);

        // Cập nhật lần 3 bằng RowVersion cũ -> phải bị chặn xung đột đồng thời.
        var ex = await Assert.ThrowsAsync<DomainValidationException>(() =>
            readingService.SaveDraftReadingAsync(kh.MeterId, 2026, 11, 12520, entry.RowVersion));

        Assert.Equal("RowVersion", ex.FieldName);
    }

    [Fact]
    public async Task Api_AuthAndRbac_EnforcesJwtAndRoles()
    {
        await using var scope = await SqlServerTestScope.CreateInitializedAsync();
        await using var factory = CreateApiFactory(scope);
        using var client = factory.CreateClient();

        // Chưa đăng nhập -> 401
        var unauthRes = await client.GetAsync("/api/customers");
        Assert.Equal(HttpStatusCode.Unauthorized, unauthRes.StatusCode);

        // Đăng nhập nhân viên ghi điện (ghidien)
        var token = await LoginAndGetTokenAsync(client, "ghidien", "123456");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var customersRes = await client.GetAsync("/api/customers");
        Assert.Equal(HttpStatusCode.OK, customersRes.StatusCode);

        // Nhân viên ghi điện không có quyền quản trị tài khoản (403)
        var usersRes = await client.GetAsync("/api/users");
        Assert.Equal(HttpStatusCode.Forbidden, usersRes.StatusCode);

        // Nhân viên ghi điện không có quyền phát hành hóa đơn (403)
        var issueRes = await client.PostAsJsonAsync("/api/invoices/issue", new { readingId = 1 });
        Assert.Equal(HttpStatusCode.Forbidden, issueRes.StatusCode);
    }

    [Fact]
    public async Task Api_FullWorkflow_PublicLookup_And_Conflict409()
    {
        await using var scope = await SqlServerTestScope.CreateInitializedAsync();
        await using var factory = CreateApiFactory(scope);
        using var client = factory.CreateClient();

        var token = await LoginAndGetTokenAsync(client, "admin", "admin123");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var customers = await client.GetFromJsonAsync<List<CustomerMeterDto>>("/api/customers?searchText=PE01001289", JsonOptions);
        var kh = Assert.Single(customers!);

        // Cập nhật khách hàng lần 1 thành công
        var update1Res = await client.PostAsJsonAsync("/api/customers", new SaveCustomerMeterRequest(
            CustomerId: kh.CustomerId,
            MeterId: kh.MeterId,
            CustomerCode: kh.CustomerCode,
            FullName: "Nguyễn Hoàng Nam API",
            Address: kh.Address,
            MeterSerialNumber: kh.MeterSerialNumber,
            StartYear: kh.StartYear,
            StartMonth: kh.StartMonth,
            InitialIndex: kh.InitialIndex,
            CustomerType: kh.CustomerType,
            CustomerRowVersion: kh.CustomerRowVersion), JsonOptions);
        Assert.Equal(HttpStatusCode.OK, update1Res.StatusCode);

        // Gửi lại CustomerRowVersion cũ -> API trả về 409 Conflict
        var conflictRes = await client.PostAsJsonAsync("/api/customers", new SaveCustomerMeterRequest(
            CustomerId: kh.CustomerId,
            MeterId: kh.MeterId,
            CustomerCode: kh.CustomerCode,
            FullName: "Nguyễn Hoàng Nam Stale",
            Address: kh.Address,
            MeterSerialNumber: kh.MeterSerialNumber,
            StartYear: kh.StartYear,
            StartMonth: kh.StartMonth,
            InitialIndex: kh.InitialIndex,
            CustomerType: kh.CustomerType,
            CustomerRowVersion: kh.CustomerRowVersion), JsonOptions);
        Assert.Equal(HttpStatusCode.Conflict, conflictRes.StatusCode);

        // Ghi chỉ số -> phát hành hóa đơn -> thu tiền qua API
        var saveReadingRes = await client.PostAsJsonAsync("/api/readings/draft", new
        {
            meterId = kh.MeterId,
            year = 2026,
            month = 11,
            newIndex = kh.InitialIndex + 80
        });
        Assert.Equal(HttpStatusCode.OK, saveReadingRes.StatusCode);
        var savedReading = await saveReadingRes.Content.ReadFromJsonAsync<JsonElement>(JsonOptions);
        var readingId = savedReading.GetProperty("readingId").GetInt32();

        var issueRes = await client.PostAsJsonAsync("/api/invoices/issue", new { readingId });
        Assert.Equal(HttpStatusCode.OK, issueRes.StatusCode);
        var issued = await issueRes.Content.ReadFromJsonAsync<InvoiceDetailDto>(JsonOptions);
        Assert.NotNull(issued);

        var payRes = await client.PostAsJsonAsync("/api/payments/record-full", new
        {
            invoiceId = issued!.InvoiceId,
            note = "Thanh toán qua API Giai đoạn 3",
            paymentMethod = PaymentMethod.BankTransfer
        }, JsonOptions);
        Assert.Equal(HttpStatusCode.BadRequest, payRes.StatusCode);
        var cash = await client.PostAsJsonAsync("/api/payments/record-full",
            new { invoiceId = issued.InvoiceId, paymentMethod = PaymentMethod.Cash }, JsonOptions);
        Assert.Equal(HttpStatusCode.OK, cash.StatusCode);

        // Tra cứu cần đăng nhập, cổng web vẫn mở công khai.
        using var publicClient = factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await publicClient.GetAsync("/api/public/lookup?customerCode=PE01001289")).StatusCode);
        publicClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
            await LoginAndGetTokenAsync(publicClient, "khachhang", "123456"));
        var lookupRes = await publicClient.GetAsync("/api/public/lookup?customerCode=PE01001289&periodYear=2026&periodMonth=11");
        Assert.Equal(HttpStatusCode.OK, lookupRes.StatusCode);
        var lookupJson = await lookupRes.Content.ReadFromJsonAsync<JsonElement>(JsonOptions);
        Assert.Equal(issued.InvoiceNumber, lookupJson.GetProperty("invoiceNumber").GetString());
        Assert.True(lookupJson.GetProperty("isPaid").GetBoolean());
        Assert.Equal(80, lookupJson.GetProperty("consumptionKwh").GetInt32());

        var portalRes = await publicClient.GetAsync("/portal");
        Assert.Equal(HttpStatusCode.OK, portalRes.StatusCode);
        var portalHtml = await portalRes.Content.ReadAsStringAsync();
        Assert.Contains("Tra cứu hóa đơn tiền điện", portalHtml);
    }

    [Fact]
    public async Task Api_SignalRHub_BroadcastsBranchDataChangedOnMutation()
    {
        await using var scope = await SqlServerTestScope.CreateInitializedAsync();
        await using var factory = CreateApiFactory(scope);
        using var client = factory.CreateClient();

        var token = await LoginAndGetTokenAsync(client, "admin", "admin123");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var received = new TaskCompletionSource<JsonElement>(TaskCreationOptions.RunContinuationsAsynchronously);

        await using var hub = new HubConnectionBuilder()
            .WithUrl(new Uri(factory.Server.BaseAddress, "/hubs/branch"), options =>
            {
                options.Transports = HttpTransportType.LongPolling;
                options.HttpMessageHandlerFactory = _ => factory.Server.CreateHandler();
                options.AccessTokenProvider = () => Task.FromResult<string?>(token);
            })
            .Build();

        hub.On<JsonElement>("BranchDataChanged", payload =>
        {
            received.TrySetResult(payload);
        });

        await hub.StartAsync();

        var customers = await client.GetFromJsonAsync<List<CustomerMeterDto>>("/api/customers?searchText=PE01001290", JsonOptions);
        var kh = Assert.Single(customers!);

        var saveRes = await client.PostAsJsonAsync("/api/readings/draft", new
        {
            meterId = kh.MeterId,
            year = 2026,
            month = 11,
            newIndex = kh.InitialIndex + 45
        });
        Assert.Equal(HttpStatusCode.OK, saveRes.StatusCode);

        var eventPayload = await received.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal("readings", eventPayload.GetProperty("topic").GetString());
        Assert.Equal("admin", eventPayload.GetProperty("actor").GetString());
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

    private static async Task<string> LoginAndGetTokenAsync(HttpClient client, string username, string password)
    {
        var loginRes = await client.PostAsJsonAsync("/api/auth/login", new { username, password });
        Assert.Equal(HttpStatusCode.OK, loginRes.StatusCode);
        var payload = await loginRes.Content.ReadFromJsonAsync<JsonElement>(JsonOptions);
        var token = payload.GetProperty("token").GetString();
        Assert.False(string.IsNullOrWhiteSpace(token));
        return token!;
    }
}
