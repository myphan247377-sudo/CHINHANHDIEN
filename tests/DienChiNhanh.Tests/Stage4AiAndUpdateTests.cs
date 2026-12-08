using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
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

public sealed class Stage4AiAndUpdateTests
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    [Fact]
    public async Task AiAssistantService_UnpaidDebtAndThreshold_ReturnsExactFilteredRows()
    {
        await using var scope = await SqlServerTestScope.CreateInitializedAsync();
        var customerService = new CustomerMeterService(scope.ContextFactory);
        var readingService = new ReadingService(scope.ContextFactory);
        var invoiceService = new InvoiceService(scope.ContextFactory);
        var paymentService = new PaymentService(scope.ContextFactory);
        var reportService = new ReportService(scope.ContextFactory);
        var dashboardService = new DashboardService(scope.ContextFactory);

        var kh1 = Assert.Single(await customerService.SearchAsync("PE01001289"));
        var kh2 = Assert.Single(await customerService.SearchAsync("PE01001290"));

        // PE01001289: 350 kWh -> 921.348 đ (chưa thu)
        var r1 = await readingService.SaveDraftReadingAsync(kh1.MeterId, 2026, 11, kh1.InitialIndex + 350);
        await invoiceService.IssueAsync(r1.Id);

        // PE01001290: 20 kWh -> 41.062 đ (đã thu)
        var r2 = await readingService.SaveDraftReadingAsync(kh2.MeterId, 2026, 11, kh2.InitialIndex + 20);
        var inv2 = await invoiceService.IssueAsync(r2.Id);
        await paymentService.RecordFullPaymentAsync(inv2.InvoiceId, paymentMethod: PaymentMethod.Cash);

        var ai = new AiAssistantService(scope.ContextFactory, dashboardService, readingService, reportService);
        var result = await ai.AskAsync(new AiQueryRequest(
            Question: "Kỳ 11/2026 còn những hộ nào nợ trên 200.000 đ?",
            DefaultYear: 2026,
            DefaultMonth: 11));

        Assert.Equal("Offline SQL", result.EngineMode);
        Assert.Equal("UnpaidDebt", result.DetectedIntent);
        var row = Assert.Single(result.Rows);
        Assert.Equal("PE01001289", row.Col1);
        Assert.Contains("921.348", row.Col4);
    }

    [Fact]
    public async Task AiAssistantService_CompareTwoPeriods_ComputesGrowthSummary()
    {
        await using var scope = await SqlServerTestScope.CreateInitializedAsync();
        var customerService = new CustomerMeterService(scope.ContextFactory);
        var readingService = new ReadingService(scope.ContextFactory);
        var invoiceService = new InvoiceService(scope.ContextFactory);
        var reportService = new ReportService(scope.ContextFactory);
        var dashboardService = new DashboardService(scope.ContextFactory);

        var kh1 = Assert.Single(await customerService.SearchAsync("PE01001289"));

        var r1 = await readingService.SaveDraftReadingAsync(kh1.MeterId, 2026, 11, kh1.InitialIndex + 100);
        await invoiceService.IssueAsync(r1.Id);

        var r2 = await readingService.SaveDraftReadingAsync(kh1.MeterId, 2026, 12, r1.NewIndex + 150);
        await invoiceService.IssueAsync(r2.Id);

        var ai = new AiAssistantService(scope.ContextFactory, dashboardService, readingService, reportService);
        var res = await ai.AskAsync(new AiQueryRequest(
            Question: "So sánh sản lượng điện kỳ 12/2026 với tháng trước",
            DefaultYear: 2026,
            DefaultMonth: 12));

        Assert.Equal("ComparePeriods", res.DetectedIntent);
        Assert.Equal(2026, res.Year);
        Assert.Equal(12, res.Month);
        Assert.Contains("150", res.Answer);
        Assert.Contains("+50", res.Answer);
    }

    [Fact]
    public async Task MeterOcrService_OfflineHeuristic_ExtractsDigitsAndFlagsAnomalies()
    {
        var ocr = new MeterOcrService();
        var fakePngBase64 = Convert.ToBase64String(Encoding.UTF8.GetBytes("fake-image-content"));

        // Trường hợp bình thường: 1250 -> 1375 (+125 kWh)
        var normal = await ocr.AnalyzeMeterImageAsync(new MeterOcrRequest(
            ImageBase64: fakePngBase64,
            MimeType: "image/png",
            OldIndex: 1250,
            PreviousConsumptionKwh: 110,
            FileName: "KH001_1375.png"));

        Assert.Equal(1375, normal.DetectedIndex);
        Assert.False(normal.IsSuspicious);
        Assert.Null(normal.AnomalyWarning);

        // Trường hợp bất thường: đọc được 1200 < OldIndex (1250)
        var rollback = await ocr.AnalyzeMeterImageAsync(new MeterOcrRequest(
            ImageBase64: fakePngBase64,
            MimeType: "image/png",
            OldIndex: 1250,
            PreviousConsumptionKwh: 110,
            FileName: "KH001_1200.png"));

        Assert.Equal(1200, rollback.DetectedIndex);
        Assert.True(rollback.IsSuspicious);
        Assert.False(string.IsNullOrWhiteSpace(rollback.AnomalyWarning));

        // Trường hợp tăng đột biến > 2.5x so với kỳ trước (100 -> 450 kWh)
        var spike = await ocr.AnalyzeMeterImageAsync(new MeterOcrRequest(
            ImageBase64: fakePngBase64,
            MimeType: "image/png",
            OldIndex: 1250,
            PreviousConsumptionKwh: 100,
            FileName: "KH001_1700.png"));

        Assert.Equal(1700, spike.DetectedIndex);
        Assert.True(spike.IsSuspicious);
        Assert.Contains("2,5", spike.AnomalyWarning ?? string.Empty);
    }

    [Fact]
    public void UpdateVersionHelper_ComparesSemVerCorrectly()
    {
        Assert.True(UpdateVersionHelper.CompareVersions("3.0.0", "v4.0.0"));
        Assert.True(UpdateVersionHelper.CompareVersions("4.0.0", "4.1.0-preview"));
        Assert.False(UpdateVersionHelper.CompareVersions("4.0.0", "v4.0.0"));
        Assert.False(UpdateVersionHelper.CompareVersions("4.0.1", "v4.0.0"));
    }

    [Fact]
    public async Task UpdateVersionHelper_ParsesAndVerifiesSha256Sums()
    {
        var payload = Encoding.UTF8.GetBytes("DienChiNhanh-Release-Test");
        await using var stream = new MemoryStream(payload);
        var sha = await UpdateVersionHelper.ComputeSha256HexAsync(stream);

        var sumsText = $"{sha}  DienChiNhanh.Desktop.exe\n000000  Other.exe\n";
        var parsed = UpdateVersionHelper.ParseSha256Sums(sumsText);

        Assert.True(parsed.TryGetValue("DienChiNhanh.Desktop.exe", out var extracted));
        Assert.Equal(sha, extracted);
    }

    [Fact]
    public async Task Api_AiAskAndOcrEndpoints_AuthorizeAndReturnResults()
    {
        await using var scope = await SqlServerTestScope.CreateInitializedAsync();
        var dynamicFactory = (DynamicAppDbContextFactory)scope.ContextFactory;
        await using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<DynamicAppDbContextFactory>();
                services.RemoveAll<IDbContextFactory<AppDbContext>>();
                services.AddSingleton(dynamicFactory);
                services.AddSingleton<IDbContextFactory<AppDbContext>>(dynamicFactory);
            });
        });

        using var client = factory.CreateClient();
        var loginRes = await client.PostAsJsonAsync("/api/auth/login", new { username = "ghidien", password = "123456" });
        Assert.Equal(HttpStatusCode.OK, loginRes.StatusCode);
        var loginPayload = await loginRes.Content.ReadFromJsonAsync<JsonElement>(JsonOptions);
        var token = loginPayload.GetProperty("token").GetString();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var askRes = await client.PostAsJsonAsync("/api/ai/ask", new AiQueryRequest(
            Question: "Tổng quan tình hình chi nhánh kỳ 11/2026",
            DefaultYear: 2026,
            DefaultMonth: 11), JsonOptions);
        Assert.Equal(HttpStatusCode.OK, askRes.StatusCode);
        var aiReply = await askRes.Content.ReadFromJsonAsync<AiQueryResponse>(JsonOptions);
        Assert.NotNull(aiReply);
        Assert.Contains("11/2026", aiReply!.Answer);

        var ocrRes = await client.PostAsJsonAsync("/api/ai/ocr-meter", new MeterOcrRequest(
            ImageBase64: Convert.ToBase64String(Encoding.UTF8.GetBytes("meter-img")),
            MimeType: "image/png",
            OldIndex: 1250,
            PreviousConsumptionKwh: 120,
            FileName: "KH001_1385.png"), JsonOptions);
        Assert.Equal(HttpStatusCode.OK, ocrRes.StatusCode);
        var ocrResult = await ocrRes.Content.ReadFromJsonAsync<MeterOcrResult>(JsonOptions);
        Assert.NotNull(ocrResult);
        Assert.Equal(1385, ocrResult!.DetectedIndex);
        Assert.False(ocrResult.IsSuspicious);
    }

    [Fact]
    public async Task CustomerMeterService_DeleteMeter_DeletesUnusedAndBlocksHistory()
    {
        await using var scope = await SqlServerTestScope.CreateInitializedAsync();
        var customerService = new CustomerMeterService(scope.ContextFactory);
        var readingService = new ReadingService(scope.ContextFactory);

        // 1. Công tơ chưa có lịch sử -> cho phép xóa (kèm xóa hộ nếu không còn công tơ khác)
        var created = await customerService.SaveAsync(new SaveCustomerMeterRequest(
            CustomerId: null,
            MeterId: null,
            CustomerCode: "KH901",
            FullName: "Hộ Thử Xóa Công Tơ",
            Address: "Số 1 Test",
            MeterSerialNumber: "CT-DEL-901",
            StartYear: 2026,
            StartMonth: 1,
            InitialIndex: 0));

        var deleted = await customerService.DeleteMeterAsync(created.MeterId);
        Assert.True(deleted.CustomerAlsoDeleted);
        Assert.Equal("KH901", deleted.CustomerCode);
        Assert.Empty(await customerService.SearchAsync("KH901"));

        // 2. Công tơ đã có lịch sử ghi điện -> phải chặn xóa
        var kh1 = Assert.Single(await customerService.SearchAsync("PE01001289"));
        await readingService.SaveDraftReadingAsync(kh1.MeterId, 2026, 11, kh1.InitialIndex + 50);

        await Assert.ThrowsAsync<DomainValidationException>(() =>
            customerService.DeleteMeterAsync(kh1.MeterId));
    }

    [Fact]
    public async Task Api_DeleteMeter_EnforcesRbacAndDeletesUnusedMeter()
    {
        await using var scope = await SqlServerTestScope.CreateInitializedAsync();
        var dynamicFactory = (DynamicAppDbContextFactory)scope.ContextFactory;
        await using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<DynamicAppDbContextFactory>();
                services.RemoveAll<IDbContextFactory<AppDbContext>>();
                services.AddSingleton(dynamicFactory);
                services.AddSingleton<IDbContextFactory<AppDbContext>>(dynamicFactory);
            });
        });

        // Tạo công tơ chưa có lịch sử
        var customerService = new CustomerMeterService(scope.ContextFactory);
        var temp = await customerService.SaveAsync(new SaveCustomerMeterRequest(
            CustomerId: null,
            MeterId: null,
            CustomerCode: "KH902",
            FullName: "Hộ API Delete",
            Address: "Số 2 Test",
            MeterSerialNumber: "CT-DEL-902",
            StartYear: 2026,
            StartMonth: 1,
            InitialIndex: 10));

        // Thu ngân không được xóa công tơ -> 403
        using var cashierClient = factory.CreateClient();
        var cashierLogin = await cashierClient.PostAsJsonAsync("/api/auth/login", new { username = "thungan", password = "123456" });
        var cashierToken = (await cashierLogin.Content.ReadFromJsonAsync<JsonElement>(JsonOptions)).GetProperty("token").GetString();
        cashierClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", cashierToken);
        var forbiddenRes = await cashierClient.DeleteAsync($"/api/meters/{temp.MeterId}");
        Assert.Equal(HttpStatusCode.Forbidden, forbiddenRes.StatusCode);

        // NV Ghi điện / Admin được phép xóa công tơ chưa phát sinh lịch sử -> 200
        using var readerClient = factory.CreateClient();
        var readerLogin = await readerClient.PostAsJsonAsync("/api/auth/login", new { username = "ghidien", password = "123456" });
        var readerToken = (await readerLogin.Content.ReadFromJsonAsync<JsonElement>(JsonOptions)).GetProperty("token").GetString();
        readerClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", readerToken);
        var okRes = await readerClient.DeleteAsync($"/api/meters/{temp.MeterId}");
        Assert.Equal(HttpStatusCode.OK, okRes.StatusCode);

        var deleted = await okRes.Content.ReadFromJsonAsync<DeleteMeterResultDto>(JsonOptions);
        Assert.NotNull(deleted);
        Assert.True(deleted!.CustomerAlsoDeleted);
        Assert.Empty(await customerService.SearchAsync("KH902"));
    }

    [Fact]
    public async Task CustomerMeterService_DeleteMeter_ForceCascadeDeletesCustomerWithHistoryAndContracts()
    {
        await using var scope = await SqlServerTestScope.CreateInitializedAsync();
        var customerService = new CustomerMeterService(scope.ContextFactory);
        var readingService = new ReadingService(scope.ContextFactory);
        var invoiceService = new InvoiceService(scope.ContextFactory);
        var paymentService = new PaymentService(scope.ContextFactory);

        // 1. Khách hàng mẫu có hợp đồng nhưng chưa có chỉ số (PE01001296) -> xóa thường vẫn được và tự xóa hợp đồng
        var unusedSeed = Assert.Single(await customerService.SearchAsync("PE01001296"));
        var unusedDeleted = await customerService.DeleteMeterAsync(unusedSeed.MeterId);
        Assert.True(unusedDeleted.CustomerAlsoDeleted);
        Assert.Empty(await customerService.SearchAsync("PE01001296"));

        // 2. Khách hàng PE01001289 (gắn với tài khoản 'khachhang', hợp đồng, chỉ số, hóa đơn và thanh toán) -> force=true qua API
        var kh = Assert.Single(await customerService.SearchAsync("PE01001289"));
        var reading = await readingService.SaveDraftReadingAsync(kh.MeterId, 2026, 11, kh.InitialIndex + 100);
        var invoice = await invoiceService.IssueAsync(reading.Id);
        await paymentService.RecordFullPaymentAsync(invoice.InvoiceId, note: "Thanh toán trước khi test xóa");

        var dynamicFactory = (DynamicAppDbContextFactory)scope.ContextFactory;
        await using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<DynamicAppDbContextFactory>();
                services.RemoveAll<IDbContextFactory<AppDbContext>>();
                services.AddSingleton(dynamicFactory);
                services.AddSingleton<IDbContextFactory<AppDbContext>>(dynamicFactory);
            });
        });

        using var adminClient = factory.CreateClient();
        var loginRes = await adminClient.PostAsJsonAsync("/api/auth/login", new { username = "admin", password = "admin123" });
        var token = (await loginRes.Content.ReadFromJsonAsync<JsonElement>(JsonOptions)).GetProperty("token").GetString();
        adminClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var forceDeleteRes = await adminClient.DeleteAsync($"/api/meters/{kh.MeterId}?force=true");
        Assert.Equal(HttpStatusCode.OK, forceDeleteRes.StatusCode);

        var forceResult = await forceDeleteRes.Content.ReadFromJsonAsync<DeleteMeterResultDto>(JsonOptions);
        Assert.NotNull(forceResult);
        Assert.True(forceResult!.CustomerAlsoDeleted);
        Assert.Empty(await customerService.SearchAsync("PE01001289"));

        await using var verifyDb = await scope.ContextFactory.CreateDbContextAsync();
        Assert.Null(await verifyDb.Customers.FirstOrDefaultAsync(c => c.Code == "PE01001289"));
        var linkedUser = await verifyDb.AppUsers.FirstOrDefaultAsync(u => u.Username == "khachhang");
        Assert.NotNull(linkedUser);
        Assert.Null(linkedUser!.CustomerId);
    }

    [Fact]
    public void AiProviderHelper_NormalizesOpenAiEndpointAndParsesModels()
    {
        Assert.Equal("https://api.xingchiapi.com", GeminiApiHelper.NormalizeOpenAiBaseUrl("https://api.xingchiapi.com/"));
        Assert.Equal("https://api.xingchiapi.com", GeminiApiHelper.NormalizeOpenAiBaseUrl("https://api.xingchiapi.com/v1"));
        Assert.Equal("https://api.xingchiapi.com", GeminiApiHelper.NormalizeOpenAiBaseUrl("https://api.xingchiapi.com/v1/chat/completions"));
        Assert.Equal("https://api.xingchiapi.com", GeminiApiHelper.NormalizeOpenAiBaseUrl("https://api.xingchiapi.com/v1/responses"));
        Assert.Equal("https://api.xingchiapi.com", GeminiApiHelper.NormalizeOpenAiBaseUrl("https://api.xingchiapi.com/v1/messages"));
        Assert.Equal("https://api.xingchiapi.com", GeminiApiHelper.NormalizeOpenAiBaseUrl("https://api.xingchiapi.com/v1beta"));
        Assert.Equal("https://api.xingchiapi.com/antigravity", GeminiApiHelper.NormalizeOpenAiBaseUrl("https://api.xingchiapi.com/antigravity/v1/chat/completions"));
        Assert.Equal("https://api.xingchiapi.com/antigravity", GeminiApiHelper.NormalizeOpenAiBaseUrl("https://api.xingchiapi.com/antigravity/v1beta"));
        Assert.Throws<DomainValidationException>(() => GeminiApiHelper.NormalizeOpenAiBaseUrl("ftp://invalid-host"));

        const string openAiModelsJson = """
        {
          "object": "list",
          "data": [
            { "id": "gpt-4o-mini", "object": "model" },
            { "id": "claude-3-5-sonnet", "object": "model" },
            { "id": "gpt-4o-mini", "object": "model" }
          ]
        }
        """;

        var openAiModels = GeminiApiHelper.ParseModelsJson(GeminiApiHelper.ProviderOpenAi, openAiModelsJson);
        Assert.Equal(["claude-3-5-sonnet", "gpt-4o-mini"], openAiModels);

        const string codexCatalogJson = """
        {
          "models": [
            { "slug": "gpt-5.1-codex" },
            { "slug": "gpt-4o-mini" }
          ]
        }
        """;

        var codexModels = GeminiApiHelper.ParseModelsJson(GeminiApiHelper.ProviderOpenAi, codexCatalogJson);
        Assert.Equal(["gpt-4o-mini", "gpt-5.1-codex"], codexModels);

        const string geminiModelsJson = """
        {
          "models": [
            { "name": "models/antigravity-preview-05-2026", "supportedGenerationMethods": ["generateContent"] },
            { "name": "models/gemini-2.5-flash", "supportedGenerationMethods": ["generateContent"] },
            { "name": "models/embedding-001", "supportedGenerationMethods": ["embedContent"] }
          ]
        }
        """;

        var geminiModels = GeminiApiHelper.ParseModelsJson(GeminiApiHelper.ProviderGemini, geminiModelsJson);
        Assert.Equal(["antigravity-preview-05-2026", "gemini-2.5-flash"], geminiModels);
        Assert.Equal("gemini-2.5-flash", GeminiApiHelper.PickRecommendedModel(GeminiApiHelper.ProviderGemini, geminiModels));
    }

    [Fact]
    public void AiProviderHelper_ExtractsChatResponsesAnthropicGeminiAndErrors()
    {
        // OpenAI Chat: JSON + array + SSE
        const string openAiChatJson = """
        {
          "choices": [
            { "message": { "role": "assistant", "content": "  KẾT NỐI OK  " } }
          ]
        }
        """;
        Assert.Equal("KẾT NỐI OK", GeminiApiHelper.TryExtractOpenAiChatText(openAiChatJson));

        const string openAiPartsJson = """
        {
          "choices": [
            { "message": { "content": [ { "type": "text", "text": "Xin " }, { "type": "text", "text": "chào" } ] } }
          ]
        }
        """;
        Assert.Equal("Xin chào", GeminiApiHelper.TryExtractOpenAiChatText(openAiPartsJson));

        const string openAiSse = """
        data: {"choices":[{"delta":{"content":"Xin "}}]}

        data: {"choices":[{"delta":{"content":"chào!"}}]}

        data: [DONE]
        """;
        Assert.Equal("Xin chào!", GeminiApiHelper.TryExtractOpenAiChatText(openAiSse));

        // OpenAI Responses: JSON + SSE
        const string responsesJson = """
        {
          "output": [
            { "type": "message", "content": [ { "type": "output_text", "text": "OK từ Responses" } ] }
          ]
        }
        """;
        Assert.Equal("OK từ Responses", GeminiApiHelper.TryExtractOpenAiResponsesText(responsesJson));

        const string responsesSse = """
        event: response.output_text.delta
        data: {"type":"response.output_text.delta","delta":"Chào "}

        event: response.output_text.delta
        data: {"type":"response.output_text.delta","delta":"Codex"}

        data: [DONE]
        """;
        Assert.Equal("Chào Codex", GeminiApiHelper.TryExtractOpenAiResponsesText(responsesSse));

        // Anthropic Messages: JSON + SSE
        const string anthropicJson = """
        {
          "content": [
            { "type": "thinking", "thinking": "..." },
            { "type": "text", "text": "OK từ Claude" }
          ]
        }
        """;
        Assert.Equal("OK từ Claude", GeminiApiHelper.TryExtractAnthropicText(anthropicJson));

        const string anthropicSse = """
        event: content_block_delta
        data: {"type":"content_block_delta","delta":{"type":"text_delta","text":"Claude "}}

        event: content_block_delta
        data: {"type":"content_block_delta","delta":{"type":"text_delta","text":"Stream"}}
        """;
        Assert.Equal("Claude Stream", GeminiApiHelper.TryExtractAnthropicText(anthropicSse));

        // Gemini Native: bỏ qua phần "thought": true và lấy câu trả lời thật
        const string geminiThinkingJson = """
        {
          "candidates": [
            {
              "content": {
                "parts": [
                  { "thought": true, "text": "Đang suy nghĩ nội bộ..." },
                  { "text": "KẾT NỐI OK" }
                ]
              }
            }
          ]
        }
        """;
        Assert.Equal("KẾT NỐI OK", GeminiApiHelper.TryExtractGeminiText(geminiThinkingJson));

        // Trích xuất lỗi: Sub2API top-level message, nested error.message, và mảng lỗi
        Assert.Equal("Invalid API key", GeminiApiHelper.TryExtractRemoteError("""{"code":"INVALID_API_KEY","message":"Invalid API key"}"""));
        Assert.Equal("Free tier blocked", GeminiApiHelper.TryExtractRemoteError("""{"error":{"code":403,"message":"Free tier blocked"}}"""));
        Assert.Equal("Array wrapped error", GeminiApiHelper.TryExtractRemoteError("""[{"error":{"code":403,"message":"Array wrapped error"}}]"""));
    }

    [Fact]
    public async Task Api_AiTestEndpoint_ReturnsDiagnosticWhenMissingKey()
    {
        await using var scope = await SqlServerTestScope.CreateInitializedAsync();
        var dynamicFactory = (DynamicAppDbContextFactory)scope.ContextFactory;
        await using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<DynamicAppDbContextFactory>();
                services.RemoveAll<IDbContextFactory<AppDbContext>>();
                services.AddSingleton(dynamicFactory);
                services.AddSingleton<IDbContextFactory<AppDbContext>>(dynamicFactory);
            });
        });

        using var client = factory.CreateClient();
        var loginRes = await client.PostAsJsonAsync("/api/auth/login", new { username = "ghidien", password = "123456" });
        Assert.Equal(HttpStatusCode.OK, loginRes.StatusCode);
        var loginPayload = await loginRes.Content.ReadFromJsonAsync<JsonElement>(JsonOptions);
        var token = loginPayload.GetProperty("token").GetString();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var testRes = await client.PostAsJsonAsync("/api/ai/test", new AiConnectionTestRequest(
            Provider: GeminiApiHelper.ProviderOpenAi,
            ApiBaseUrl: "https://api.xingchiapi.com",
            ApiKey: null,
            Model: "gpt-4o-mini",
            ApiProtocol: GeminiApiHelper.ProtocolAuto), JsonOptions);

        Assert.Equal(HttpStatusCode.OK, testRes.StatusCode);
        var testPayload = await testRes.Content.ReadFromJsonAsync<AiConnectionTestResponse>(JsonOptions);
        Assert.NotNull(testPayload);
        Assert.False(testPayload!.Ok);
        Assert.Contains("API Key", testPayload.Error ?? string.Empty);
    }

    [Fact]
    public void UpdateVersionHelper_ParsesGitHubReleaseJsonAndSelectsDesktopAsset()
    {
        const string releaseJson = """
        {
          "tag_name": "v4.1.0",
          "name": "Phát hành v4.1.0",
          "html_url": "https://github.com/myphan247377-sudo/CHINHANHDIEN/releases/tag/v4.1.0",
          "body": "Cải tiến giao diện và trợ lý AI",
          "published_at": "2026-12-02T10:24:37Z",
          "assets": [
            {
              "name": "DienChiNhanh.Api.exe",
              "size": 57086585,
              "browser_download_url": "https://github.com/myphan247377-sudo/CHINHANHDIEN/releases/download/v4.1.0/DienChiNhanh.Api.exe"
            },
            {
              "name": "DienChiNhanh.Desktop.exe",
              "size": 72382129,
              "browser_download_url": "https://github.com/myphan247377-sudo/CHINHANHDIEN/releases/download/v4.1.0/DienChiNhanh.Desktop.exe"
            },
            {
              "name": "SHA256SUMS.txt",
              "size": 180,
              "browser_download_url": "https://github.com/myphan247377-sudo/CHINHANHDIEN/releases/download/v4.1.0/SHA256SUMS.txt"
            }
          ]
        }
        """;

        var olderClient = UpdateVersionHelper.ParseGitHubReleaseJson(
            releaseJson,
            "4.0.0",
            "https://github.com/myphan247377-sudo/CHINHANHDIEN/releases");

        Assert.True(olderClient.HasUpdate);
        Assert.Equal("4.1.0", olderClient.LatestVersion);
        Assert.Equal("DienChiNhanh.Desktop.exe", olderClient.DownloadAssetName);
        Assert.Equal(72382129L, olderClient.DownloadSizeBytes);
        Assert.EndsWith("/DienChiNhanh.Desktop.exe", olderClient.DownloadUrl);
        Assert.EndsWith("/SHA256SUMS.txt", olderClient.ChecksumUrl);

        var sameClient = UpdateVersionHelper.ParseGitHubReleaseJson(
            releaseJson,
            "4.1.0",
            "https://github.com/myphan247377-sudo/CHINHANHDIEN/releases");
        Assert.False(sameClient.HasUpdate);

        // Setup.exe được ưu tiên hơn DienChiNhanh.Desktop.exe nếu cùng tồn tại trong Release
        const string setupReleaseJson = """
        {
          "tag_name": "v4.2.0",
          "assets": [
            {
              "name": "DienChiNhanh.Desktop.exe",
              "size": 72000000,
              "browser_download_url": "https://example.com/DienChiNhanh.Desktop.exe"
            },
            {
              "name": "DienChiNhanh-win-Setup.exe",
              "size": 75000000,
              "browser_download_url": "https://example.com/DienChiNhanh-win-Setup.exe"
            }
          ]
        }
        """;

        var setupResult = UpdateVersionHelper.ParseGitHubReleaseJson(
            setupReleaseJson,
            "4.1.0",
            "https://github.com/myphan247377-sudo/CHINHANHDIEN/releases");
        Assert.Equal("DienChiNhanh-win-Setup.exe", setupResult.DownloadAssetName);
        Assert.Equal(75000000L, setupResult.DownloadSizeBytes);
    }

    [Fact]
    public void UpdateVersionHelper_BuildsSafeSelfUpdatePowerShellScript()
    {
        var script = UpdateVersionHelper.BuildSelfUpdatePowerShellScript();
        Assert.Contains("$ProcessId", script);
        Assert.Contains("$SourcePath", script);
        Assert.Contains("$TargetPath", script);
        Assert.Contains("Get-Process -Id $ProcessId", script);
        Assert.Contains("Copy-Item -LiteralPath $SourcePath -Destination $TargetPath -Force", script);
        Assert.Contains("Start-Process -FilePath $launchPath", script);
    }
}
