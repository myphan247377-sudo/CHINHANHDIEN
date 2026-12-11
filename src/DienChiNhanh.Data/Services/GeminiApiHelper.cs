using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using DienChiNhanh.Core.Billing;

namespace DienChiNhanh.Data.Services;

/// <summary>
/// Helper dùng chung để gọi Google Gemini hoặc API bên thứ 3 đa giao thức (OpenAI Chat, OpenAI Responses, Anthropic Messages, Gemini Native).
/// </summary>
public static class GeminiApiHelper
{
    public const string ProviderGemini = "Gemini";
    public const string ProviderOpenAi = "OpenAICompatible";
    public const string DefaultModel = "gemini-2.5-flash";
    public const string DefaultGeminiBaseUrl = "https://generativelanguage.googleapis.com";

    public const string ProtocolAuto = "Auto";
    public const string ProtocolOpenAiChat = "OpenAiChat";
    public const string ProtocolOpenAiResponses = "OpenAiResponses";
    public const string ProtocolAnthropicMessages = "AnthropicMessages";
    public const string ProtocolGeminiNative = "GeminiNative";

    private static readonly string[] EndpointSuffixes =
    [
        "/v1/chat/completions",
        "/v1/responses",
        "/v1/messages",
        "/v1/models",
        "/v1beta/models",
        "/chat/completions",
        "/responses",
        "/messages",
        "/models",
        "/v1beta",
        "/v1"
    ];

    private static readonly string[] PreferredGeminiModels =
    [
        "gemini-2.5-flash",
        "gemini-2.5-flash-lite",
        "gemini-2.0-flash",
        "gemini-flash-latest",
        "gemini-2.5-pro",
        "gemini-3-flash-preview"
    ];

    private static readonly string[] PreferredOpenAiModels =
    [
        "gpt-4o-mini",
        "gpt-4o",
        "gpt-4.1-mini",
        "gpt-4.1",
        "gpt-5-mini",
        "gpt-5",
        "claude-sonnet-4",
        "claude-3-5-sonnet",
        "gemini-2.5-flash",
        "deepseek-chat"
    ];

    private static readonly string[] ExcludedGeminiFragments =
        ["tts", "image", "embedding", "robotics", "computer-use", "lyria", "deep-research", "antigravity", "transcribe"];

    private static readonly string[] ExcludedOpenAiFragments =
        ["embedding", "tts", "whisper", "dall-e", "moderation", "realtime", "audio", "image", "lyria"];

    private static readonly HttpClient SharedHttp = CreateSharedHttpClient();

    private static HttpClient CreateSharedHttpClient()
    {
        var client = new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(90)
        };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("DienChiNhanh/5.0.11");
        client.DefaultRequestHeaders.Accept.ParseAdd("application/json");
        return client;
    }

    private sealed record ProtocolCallOutcome(
        bool Ok,
        string? Text,
        string? Error,
        string EndpointUsed,
        string ProtocolUsed,
        bool IsTransportError = false);

    public static string NormalizeProvider(string? provider) =>
        string.Equals(provider, ProviderOpenAi, StringComparison.OrdinalIgnoreCase) ||
        string.Equals(provider, "openai", StringComparison.OrdinalIgnoreCase)
            ? ProviderOpenAi
            : ProviderGemini;

    public static string NormalizeProtocol(string? protocol)
    {
        if (string.Equals(protocol, ProtocolOpenAiChat, StringComparison.OrdinalIgnoreCase))
        {
            return ProtocolOpenAiChat;
        }
        if (string.Equals(protocol, ProtocolOpenAiResponses, StringComparison.OrdinalIgnoreCase))
        {
            return ProtocolOpenAiResponses;
        }
        if (string.Equals(protocol, ProtocolAnthropicMessages, StringComparison.OrdinalIgnoreCase))
        {
            return ProtocolAnthropicMessages;
        }
        if (string.Equals(protocol, ProtocolGeminiNative, StringComparison.OrdinalIgnoreCase))
        {
            return ProtocolGeminiNative;
        }
        return ProtocolAuto;
    }

    public static string? ResolveApiKey(string? explicitKey, string? provider = null)
    {
        if (!string.IsNullOrWhiteSpace(explicitKey))
        {
            return explicitKey.Trim();
        }

        if (NormalizeProvider(provider) == ProviderGemini)
        {
            var env = Environment.GetEnvironmentVariable("GEMINI_API_KEY");
            return string.IsNullOrWhiteSpace(env) ? null : env.Trim();
        }

        return null;
    }

    public static string NormalizeOpenAiBaseUrl(string? rawBaseUrl)
    {
        var trimmed = (rawBaseUrl ?? string.Empty).Trim().TrimEnd('/');
        if (string.IsNullOrWhiteSpace(trimmed))
        {
            throw new DomainValidationException("Vui lòng nhập địa chỉ API Endpoint (ví dụ: https://api.xingchiapi.com).", "ApiBaseUrl");
        }

        foreach (var suffix in EndpointSuffixes)
        {
            if (trimmed.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
            {
                trimmed = trimmed[..^suffix.Length].TrimEnd('/');
                break;
            }
        }

        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            throw new DomainValidationException("API Endpoint phải là URL hợp lệ bắt đầu bằng http:// hoặc https://.", "ApiBaseUrl");
        }

        return trimmed;
    }

    public static string NormalizeGeminiBaseUrl(string? rawBaseUrl) =>
        string.IsNullOrWhiteSpace(rawBaseUrl)
            ? DefaultGeminiBaseUrl
            : NormalizeOpenAiBaseUrl(rawBaseUrl);

    public static IReadOnlyList<string> ParseModelsJson(string provider, string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        var models = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (NormalizeProvider(provider) == ProviderOpenAi)
        {
            if (root.TryGetProperty("data", out var dataArr) && dataArr.ValueKind == JsonValueKind.Array)
            {
                AddOpenAiModelEntries(models, dataArr);
            }
            else if (root.TryGetProperty("models", out var altArr) && altArr.ValueKind == JsonValueKind.Array)
            {
                AddOpenAiModelEntries(models, altArr);
            }
        }
        else if (root.TryGetProperty("models", out var geminiArr) && geminiArr.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in geminiArr.EnumerateArray())
            {
                if (item.TryGetProperty("supportedGenerationMethods", out var methodsProp) &&
                    methodsProp.ValueKind == JsonValueKind.Array)
                {
                    var supportsGenerate = methodsProp.EnumerateArray()
                        .Any(m => m.ValueKind == JsonValueKind.String &&
                                  string.Equals(m.GetString(), "generateContent", StringComparison.OrdinalIgnoreCase));
                    if (!supportsGenerate)
                    {
                        continue;
                    }
                }

                if (item.TryGetProperty("name", out var nameProp) && nameProp.ValueKind == JsonValueKind.String)
                {
                    var rawName = StripModelPrefix(nameProp.GetString());
                    if (!string.IsNullOrWhiteSpace(rawName))
                    {
                        models.Add(rawName);
                    }
                }
            }
        }

        return models.OrderBy(m => m, StringComparer.OrdinalIgnoreCase).ToList();
    }

    public static string? PickRecommendedModel(string provider, IReadOnlyList<string> models)
    {
        if (models.Count == 0)
        {
            return null;
        }

        if (NormalizeProvider(provider) == ProviderGemini)
        {
            var preferred = FindFirstPreferred(models, PreferredGeminiModels);
            if (preferred is not null)
            {
                return preferred;
            }

            var suitable = models.FirstOrDefault(m =>
                m.StartsWith("gemini-", StringComparison.OrdinalIgnoreCase) &&
                !ContainsAnyFragment(m, ExcludedGeminiFragments));

            return suitable ?? models[0];
        }

        var preferredOpenAi = FindFirstPreferred(models, PreferredOpenAiModels);
        if (preferredOpenAi is not null)
        {
            return preferredOpenAi;
        }

        var suitableOpenAi = models.FirstOrDefault(m => !ContainsAnyFragment(m, ExcludedOpenAiFragments));
        return suitableOpenAi ?? models[0];
    }

    public static async Task<(string EndpointUsed, IReadOnlyList<string> Models)> FetchModelsAsync(
        string provider,
        string? baseUrl,
        string? apiKey,
        CancellationToken cancellationToken)
    {
        var normalizedProvider = NormalizeProvider(provider);
        var key = ResolveApiKey(apiKey, normalizedProvider);
        if (string.IsNullOrWhiteSpace(key))
        {
            throw new DomainValidationException("Vui lòng nhập API Key trước khi tải danh sách model.", "ApiKey");
        }

        if (normalizedProvider == ProviderOpenAi)
        {
            return await FetchOpenAiCompatibleModelsAsync(baseUrl, key, cancellationToken);
        }

        var geminiBase = NormalizeGeminiBaseUrl(baseUrl);
        var endpointUrl = $"{geminiBase}/v1beta/models";
        var (gOk, gBody, gStatus, gTransportErr) = await SendGeminiGetAsync(endpointUrl, key, cancellationToken);
        if (!gOk || string.IsNullOrWhiteSpace(gBody))
        {
            var reason = gTransportErr ? (gBody ?? "Lỗi kết nối mạng") : $"HTTP {(int)gStatus}: {TryExtractRemoteError(gBody)}";
            throw new DomainValidationException($"Không tải được danh sách model Gemini ({reason}).");
        }

        return (endpointUrl, ParseModelsJson(ProviderGemini, gBody));
    }

    public static async Task<(bool Ok, string? Text, string? Error)> GenerateTextAsync(
        string apiKey,
        string? model,
        string prompt,
        CancellationToken cancellationToken,
        string? provider = null,
        string? apiBaseUrl = null,
        string? apiProtocol = null)
    {
        var res = await GenerateTextDetailedAsync(apiKey, model, prompt, cancellationToken, provider, apiBaseUrl, apiProtocol);
        return (res.Ok, res.Text, res.Error);
    }

    public static async Task<(bool Ok, string? Text, string? Error, string EndpointUsed, string ProtocolUsed)> GenerateTextDetailedAsync(
        string apiKey,
        string? model,
        string prompt,
        CancellationToken cancellationToken,
        string? provider = null,
        string? apiBaseUrl = null,
        string? apiProtocol = null)
    {
        var normalizedProvider = NormalizeProvider(provider);
        if (normalizedProvider == ProviderGemini)
        {
            var modelName = string.IsNullOrWhiteSpace(model) ? DefaultModel : model.Trim();
            var outcome = await SendGeminiGenerateContentAsync(
                apiKey,
                modelName,
                BuildGeminiTextPayload(prompt),
                apiBaseUrl,
                cancellationToken);
            return (outcome.Ok, outcome.Text, outcome.Error, outcome.EndpointUsed, outcome.ProtocolUsed);
        }

        var cleanModel = model?.Trim();
        if (string.IsNullOrWhiteSpace(cleanModel))
        {
            return (false, null, "Chưa chọn Model cho API bên thứ 3.", string.Empty, NormalizeProtocol(apiProtocol));
        }

        string cleanBase;
        try
        {
            cleanBase = NormalizeOpenAiBaseUrl(apiBaseUrl);
        }
        catch (DomainValidationException ex)
        {
            return (false, null, ex.Message, string.Empty, NormalizeProtocol(apiProtocol));
        }

        var chatMessages = new object[] { new { role = "user", content = prompt } };
        var res = await ExecuteOpenAiWithProtocolAsync(
            cleanBase,
            apiKey,
            cleanModel,
            apiProtocol,
            proto => proto switch
            {
                ProtocolOpenAiChat => SendOpenAiChatAsync(cleanBase, apiKey, cleanModel, chatMessages, cancellationToken),
                ProtocolOpenAiResponses => SendOpenAiResponsesTextAsync(cleanBase, apiKey, cleanModel, prompt, cancellationToken),
                ProtocolAnthropicMessages => SendAnthropicMessagesAsync(cleanBase, apiKey, cleanModel, chatMessages, cancellationToken),
                ProtocolGeminiNative => SendGeminiGenerateContentAsync(apiKey, cleanModel, BuildGeminiTextPayload(prompt), cleanBase, cancellationToken),
                _ => SendOpenAiChatAsync(cleanBase, apiKey, cleanModel, chatMessages, cancellationToken)
            });

        return (res.Ok, res.Text, res.Error, res.EndpointUsed, res.ProtocolUsed);
    }

    public static async Task<(bool Ok, string? Text, string? Error)> GenerateVisionAsync(
        string apiKey,
        string? model,
        string prompt,
        string mimeType,
        string base64Data,
        CancellationToken cancellationToken,
        string? provider = null,
        string? apiBaseUrl = null,
        string? apiProtocol = null)
    {
        var res = await GenerateVisionDetailedAsync(
            apiKey, model, prompt, mimeType, base64Data, cancellationToken, provider, apiBaseUrl, apiProtocol);
        return (res.Ok, res.Text, res.Error);
    }

    public static async Task<(bool Ok, string? Text, string? Error, string EndpointUsed, string ProtocolUsed)> GenerateVisionDetailedAsync(
        string apiKey,
        string? model,
        string prompt,
        string mimeType,
        string base64Data,
        CancellationToken cancellationToken,
        string? provider = null,
        string? apiBaseUrl = null,
        string? apiProtocol = null)
    {
        var cleanMime = string.IsNullOrWhiteSpace(mimeType) ? "image/png" : mimeType;
        var cleanBase64 = StripDataUrlPrefix(base64Data);
        var normalizedProvider = NormalizeProvider(provider);

        if (normalizedProvider == ProviderGemini)
        {
            var modelName = string.IsNullOrWhiteSpace(model) ? DefaultModel : model.Trim();
            var outcome = await SendGeminiGenerateContentAsync(
                apiKey,
                modelName,
                BuildGeminiVisionPayload(prompt, cleanMime, cleanBase64),
                apiBaseUrl,
                cancellationToken);
            return (outcome.Ok, outcome.Text, outcome.Error, outcome.EndpointUsed, outcome.ProtocolUsed);
        }

        var cleanModel = model?.Trim();
        if (string.IsNullOrWhiteSpace(cleanModel))
        {
            return (false, null, "Chưa chọn Model cho API bên thứ 3.", string.Empty, NormalizeProtocol(apiProtocol));
        }

        string cleanBase;
        try
        {
            cleanBase = NormalizeOpenAiBaseUrl(apiBaseUrl);
        }
        catch (DomainValidationException ex)
        {
            return (false, null, ex.Message, string.Empty, NormalizeProtocol(apiProtocol));
        }

        var dataUrl = $"data:{cleanMime};base64,{cleanBase64}";
        var openAiChatMessages = new object[]
        {
            new
            {
                role = "user",
                content = new object[]
                {
                    new { type = "text", text = prompt },
                    new { type = "image_url", image_url = new { url = dataUrl } }
                }
            }
        };
        var anthropicMessages = new object[]
        {
            new
            {
                role = "user",
                content = new object[]
                {
                    new { type = "text", text = prompt },
                    new
                    {
                        type = "image",
                        source = new
                        {
                            type = "base64",
                            media_type = cleanMime,
                            data = cleanBase64
                        }
                    }
                }
            }
        };
        var responsesInput = new object[]
        {
            new
            {
                role = "user",
                content = new object[]
                {
                    new { type = "input_text", text = prompt },
                    new { type = "input_image", image_url = dataUrl }
                }
            }
        };

        var res = await ExecuteOpenAiWithProtocolAsync(
            cleanBase,
            apiKey,
            cleanModel,
            apiProtocol,
            proto => proto switch
            {
                ProtocolOpenAiChat => SendOpenAiChatAsync(cleanBase, apiKey, cleanModel, openAiChatMessages, cancellationToken),
                ProtocolOpenAiResponses => SendOpenAiResponsesAsync(cleanBase, apiKey, cleanModel, responsesInput, cancellationToken),
                ProtocolAnthropicMessages => SendAnthropicMessagesAsync(cleanBase, apiKey, cleanModel, anthropicMessages, cancellationToken),
                ProtocolGeminiNative => SendGeminiGenerateContentAsync(apiKey, cleanModel, BuildGeminiVisionPayload(prompt, cleanMime, cleanBase64), cleanBase, cancellationToken),
                _ => SendOpenAiChatAsync(cleanBase, apiKey, cleanModel, openAiChatMessages, cancellationToken)
            });

        return (res.Ok, res.Text, res.Error, res.EndpointUsed, res.ProtocolUsed);
    }

    private static async Task<(string EndpointUsed, IReadOnlyList<string> Models)> FetchOpenAiCompatibleModelsAsync(
        string? baseUrl,
        string key,
        CancellationToken cancellationToken)
    {
        var cleanBase = NormalizeOpenAiBaseUrl(baseUrl);
        var attempts = new[]
        {
            $"{cleanBase}/v1/models",
            $"{cleanBase}/v1/models?client_version=0.158.0",
            $"{cleanBase}/models"
        };

        var lastEndpoint = attempts[0];
        var lastStatus = HttpStatusCode.ServiceUnavailable;
        string? lastBody = null;
        var anyTransportError = false;

        foreach (var endpoint in attempts)
        {
            lastEndpoint = endpoint;
            var (ok, body, status, isTransportError) = await SendGetAsync(endpoint, key, cancellationToken);
            lastStatus = status;
            lastBody = body;

            if (isTransportError)
            {
                anyTransportError = true;
                break;
            }

            if (ok && !string.IsNullOrWhiteSpace(body))
            {
                var parsed = ParseModelsJson(ProviderOpenAi, body);
                if (parsed.Count > 0 || endpoint == attempts[0])
                {
                    return (endpoint, parsed);
                }
            }
            else if (status != HttpStatusCode.NotFound &&
                     status != HttpStatusCode.MethodNotAllowed &&
                     status != HttpStatusCode.BadRequest)
            {
                // Thử thêm endpoint Gemini Native ở bước dưới nếu key là key Gemini proxy
                break;
            }
        }

        if (!anyTransportError)
        {
            var geminiEndpoint = $"{cleanBase}/v1beta/models";
            var (gOk, gBody, gStatus, _) = await SendGeminiGetAsync(geminiEndpoint, key, cancellationToken);
            if (gOk && !string.IsNullOrWhiteSpace(gBody))
            {
                var parsedGemini = ParseModelsJson(ProviderGemini, gBody);
                if (parsedGemini.Count > 0)
                {
                    return (geminiEndpoint, parsedGemini);
                }
            }
            else if (lastStatus == HttpStatusCode.NotFound && gStatus != HttpStatusCode.NotFound)
            {
                lastEndpoint = geminiEndpoint;
                lastStatus = gStatus;
                lastBody = gBody;
            }
        }

        var errorText = anyTransportError
            ? (lastBody ?? "Lỗi kết nối mạng")
            : $"HTTP {(int)lastStatus}: {TryExtractRemoteError(lastBody)}";
        throw new DomainValidationException($"Không tải được danh sách model từ {lastEndpoint} ({errorText})");
    }

    private static async Task<ProtocolCallOutcome> ExecuteOpenAiWithProtocolAsync(
        string cleanBase,
        string apiKey,
        string model,
        string? apiProtocol,
        Func<string, Task<ProtocolCallOutcome>> invoker)
    {
        var normalizedProtocol = NormalizeProtocol(apiProtocol);
        if (normalizedProtocol != ProtocolAuto)
        {
            return await invoker(normalizedProtocol);
        }

        var candidates = BuildAutoProtocolCandidates(model);
        var failures = new List<string>();
        ProtocolCallOutcome? primaryFailure = null;

        foreach (var candidate in candidates)
        {
            var outcome = await invoker(candidate);
            if (outcome.Ok)
            {
                return outcome;
            }

            primaryFailure ??= outcome;
            failures.Add($"{candidate}: {outcome.Error}");

            if (outcome.IsTransportError)
            {
                return outcome;
            }
        }

        if (failures.Count <= 1 && primaryFailure is not null)
        {
            return primaryFailure;
        }

        return new ProtocolCallOutcome(
            Ok: false,
            Text: null,
            Error: string.Join(" | ", failures),
            EndpointUsed: primaryFailure?.EndpointUsed ?? cleanBase,
            ProtocolUsed: primaryFailure?.ProtocolUsed ?? ProtocolOpenAiChat);
    }

    private static IReadOnlyList<string> BuildAutoProtocolCandidates(string model)
    {
        if (model.StartsWith("claude", StringComparison.OrdinalIgnoreCase))
        {
            return [ProtocolOpenAiChat, ProtocolAnthropicMessages, ProtocolOpenAiResponses];
        }

        if (model.StartsWith("gemini", StringComparison.OrdinalIgnoreCase) ||
            model.StartsWith("gemma", StringComparison.OrdinalIgnoreCase) ||
            model.StartsWith("antigravity", StringComparison.OrdinalIgnoreCase))
        {
            return [ProtocolOpenAiChat, ProtocolGeminiNative, ProtocolOpenAiResponses];
        }

        return [ProtocolOpenAiChat, ProtocolOpenAiResponses, ProtocolAnthropicMessages];
    }

    private static async Task<ProtocolCallOutcome> SendOpenAiChatAsync(
        string cleanBase,
        string apiKey,
        string model,
        object[] messages,
        CancellationToken cancellationToken)
    {
        var primaryUrl = $"{cleanBase}/v1/chat/completions";
        var payloadJson = JsonSerializer.Serialize(new
        {
            model,
            messages,
            stream = false
        });

        var (ok, status, body, isTransportError) = await SendPostAsync(
            primaryUrl,
            payloadJson,
            req => req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey),
            cancellationToken);

        var urlUsed = primaryUrl;
        if (!ok && !isTransportError && status == HttpStatusCode.NotFound)
        {
            var fallbackUrl = $"{cleanBase}/chat/completions";
            urlUsed = fallbackUrl;
            (ok, status, body, isTransportError) = await SendPostAsync(
                fallbackUrl,
                payloadJson,
                req => req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey),
                cancellationToken);
        }

        if (isTransportError)
        {
            return new ProtocolCallOutcome(false, null, $"Không thể gọi API bên thứ 3: {body}", urlUsed, ProtocolOpenAiChat, IsTransportError: true);
        }

        if (!ok)
        {
            return new ProtocolCallOutcome(false, null, $"API trả về HTTP {(int)status}: {TryExtractRemoteError(body)}", urlUsed, ProtocolOpenAiChat);
        }

        var text = TryExtractOpenAiChatText(body ?? string.Empty);
        return string.IsNullOrWhiteSpace(text)
            ? new ProtocolCallOutcome(false, null, "Phản hồi OpenAI Chat không có nội dung trả lời.", urlUsed, ProtocolOpenAiChat)
            : new ProtocolCallOutcome(true, text.Trim(), null, urlUsed, ProtocolOpenAiChat);
    }

    private static Task<ProtocolCallOutcome> SendOpenAiResponsesTextAsync(
        string cleanBase,
        string apiKey,
        string model,
        string prompt,
        CancellationToken cancellationToken) =>
        SendOpenAiResponsesAsync(cleanBase, apiKey, model, prompt, cancellationToken);

    private static async Task<ProtocolCallOutcome> SendOpenAiResponsesAsync(
        string cleanBase,
        string apiKey,
        string model,
        object input,
        CancellationToken cancellationToken)
    {
        var url = $"{cleanBase}/v1/responses";
        var nonStreamJson = JsonSerializer.Serialize(new
        {
            model,
            input,
            store = false,
            stream = false
        });

        var (ok, status, body, isTransportError) = await SendPostAsync(
            url,
            nonStreamJson,
            req => req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey),
            cancellationToken);

        // Một số gateway (như Sub2API Codex) yêu cầu stream = true với /v1/responses
        if (!ok && !isTransportError && status == HttpStatusCode.BadRequest &&
            !string.IsNullOrWhiteSpace(body) &&
            body.Contains("stream", StringComparison.OrdinalIgnoreCase))
        {
            var streamJson = JsonSerializer.Serialize(new
            {
                model,
                input,
                store = false,
                stream = true
            });

            (ok, status, body, isTransportError) = await SendPostAsync(
                url,
                streamJson,
                req => req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey),
                cancellationToken);
        }

        if (isTransportError)
        {
            return new ProtocolCallOutcome(false, null, $"Không thể gọi /v1/responses: {body}", url, ProtocolOpenAiResponses, IsTransportError: true);
        }

        if (!ok)
        {
            return new ProtocolCallOutcome(false, null, $"Responses API trả về HTTP {(int)status}: {TryExtractRemoteError(body)}", url, ProtocolOpenAiResponses);
        }

        var text = TryExtractOpenAiResponsesText(body ?? string.Empty);
        return string.IsNullOrWhiteSpace(text)
            ? new ProtocolCallOutcome(false, null, "Phản hồi Responses API rỗng.", url, ProtocolOpenAiResponses)
            : new ProtocolCallOutcome(true, text.Trim(), null, url, ProtocolOpenAiResponses);
    }

    private static async Task<ProtocolCallOutcome> SendAnthropicMessagesAsync(
        string cleanBase,
        string apiKey,
        string model,
        object[] messages,
        CancellationToken cancellationToken)
    {
        var url = $"{cleanBase}/v1/messages";
        var payloadJson = JsonSerializer.Serialize(new
        {
            model,
            max_tokens = 1024,
            messages
        });

        var (ok, status, body, isTransportError) = await SendPostAsync(
            url,
            payloadJson,
            req =>
            {
                req.Headers.TryAddWithoutValidation("x-api-key", apiKey);
                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
                req.Headers.TryAddWithoutValidation("anthropic-version", "2023-06-01");
            },
            cancellationToken);

        if (isTransportError)
        {
            return new ProtocolCallOutcome(false, null, $"Không thể gọi Anthropic API: {body}", url, ProtocolAnthropicMessages, IsTransportError: true);
        }

        if (!ok)
        {
            return new ProtocolCallOutcome(false, null, $"Anthropic API trả về HTTP {(int)status}: {TryExtractRemoteError(body)}", url, ProtocolAnthropicMessages);
        }

        var text = TryExtractAnthropicText(body ?? string.Empty);
        return string.IsNullOrWhiteSpace(text)
            ? new ProtocolCallOutcome(false, null, "Phản hồi Anthropic Messages rỗng.", url, ProtocolAnthropicMessages)
            : new ProtocolCallOutcome(true, text.Trim(), null, url, ProtocolAnthropicMessages);
    }

    private static async Task<ProtocolCallOutcome> SendGeminiGenerateContentAsync(
        string apiKey,
        string modelName,
        object payload,
        string? apiBaseUrl,
        CancellationToken cancellationToken)
    {
        string geminiBase;
        try
        {
            geminiBase = NormalizeGeminiBaseUrl(apiBaseUrl);
        }
        catch (DomainValidationException ex)
        {
            return new ProtocolCallOutcome(false, null, ex.Message, apiBaseUrl ?? DefaultGeminiBaseUrl, ProtocolGeminiNative);
        }

        var endpointBase = $"{geminiBase}/v1beta/models/{Uri.EscapeDataString(modelName)}:generateContent";
        var payloadJson = JsonSerializer.Serialize(payload);

        var (ok, status, body, isTransportError) = await SendPostAsync(
            endpointBase,
            payloadJson,
            req => req.Headers.TryAddWithoutValidation("x-goog-api-key", apiKey),
            cancellationToken);

        if (!ok && !isTransportError && status == HttpStatusCode.Unauthorized)
        {
            var queryUrl = $"{endpointBase}?key={Uri.EscapeDataString(apiKey)}";
            (ok, status, body, isTransportError) = await SendPostAsync(queryUrl, payloadJson, null, cancellationToken);
        }

        if (isTransportError)
        {
            return new ProtocolCallOutcome(false, null, $"Không thể gọi Gemini API: {body}", endpointBase, ProtocolGeminiNative, IsTransportError: true);
        }

        if (!ok)
        {
            var remoteErr = TryExtractRemoteError(body);
            if (status == HttpStatusCode.Forbidden &&
                remoteErr.Contains("free tier is not available for this project", StringComparison.OrdinalIgnoreCase))
            {
                remoteErr += " (Dự án Google Cloud chứa API Key này chưa bật gói trả phí / bị Google khóa Free Tier — hãy bật Billing tại aistudio.google.com/billing hoặc tạo Key mới thuộc dự án AI Studio khác.)";
            }

            return new ProtocolCallOutcome(false, null, $"Gemini API trả về HTTP {(int)status}: {remoteErr}", endpointBase, ProtocolGeminiNative);
        }

        var text = TryExtractGeminiText(body ?? string.Empty);
        return string.IsNullOrWhiteSpace(text)
            ? new ProtocolCallOutcome(false, null, "Phản hồi Gemini không chứa nội dung văn bản.", endpointBase, ProtocolGeminiNative)
            : new ProtocolCallOutcome(true, text.Trim(), null, endpointBase, ProtocolGeminiNative);
    }

    private static async Task<(bool Ok, string? Body, HttpStatusCode Status, bool IsTransportError)> SendGetAsync(
        string url,
        string? bearerToken,
        CancellationToken cancellationToken)
    {
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, url);
            if (!string.IsNullOrWhiteSpace(bearerToken))
            {
                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearerToken);
            }

            using var res = await SharedHttp.SendAsync(req, cancellationToken);
            var body = await res.Content.ReadAsStringAsync(cancellationToken);
            return (res.IsSuccessStatusCode, body, res.StatusCode, false);
        }
        catch (Exception ex)
        {
            return (false, ex.Message, HttpStatusCode.ServiceUnavailable, true);
        }
    }

    private static async Task<(bool Ok, string? Body, HttpStatusCode Status, bool IsTransportError)> SendGeminiGetAsync(
        string baseUrlWithPath,
        string apiKey,
        CancellationToken cancellationToken)
    {
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, baseUrlWithPath);
            req.Headers.TryAddWithoutValidation("x-goog-api-key", apiKey);

            using var res = await SharedHttp.SendAsync(req, cancellationToken);
            var body = await res.Content.ReadAsStringAsync(cancellationToken);
            if (res.StatusCode == HttpStatusCode.Unauthorized)
            {
                var sep = baseUrlWithPath.Contains('?') ? "&" : "?";
                using var retryReq = new HttpRequestMessage(HttpMethod.Get, $"{baseUrlWithPath}{sep}key={Uri.EscapeDataString(apiKey)}");
                using var retryRes = await SharedHttp.SendAsync(retryReq, cancellationToken);
                var retryBody = await retryRes.Content.ReadAsStringAsync(cancellationToken);
                return (retryRes.IsSuccessStatusCode, retryBody, retryRes.StatusCode, false);
            }

            return (res.IsSuccessStatusCode, body, res.StatusCode, false);
        }
        catch (Exception ex)
        {
            return (false, ex.Message, HttpStatusCode.ServiceUnavailable, true);
        }
    }

    private static async Task<(bool Ok, HttpStatusCode Status, string? Body, bool IsTransportError)> SendPostAsync(
        string url,
        string jsonPayload,
        Action<HttpRequestMessage>? configureHeaders,
        CancellationToken cancellationToken)
    {
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Post, url)
            {
                Content = new StringContent(jsonPayload, Encoding.UTF8, "application/json")
            };
            configureHeaders?.Invoke(req);

            using var res = await SharedHttp.SendAsync(req, cancellationToken);
            var body = await res.Content.ReadAsStringAsync(cancellationToken);
            return (res.IsSuccessStatusCode, res.StatusCode, body, false);
        }
        catch (Exception ex)
        {
            return (false, HttpStatusCode.ServiceUnavailable, ex.Message, true);
        }
    }

    public static string? TryExtractOpenAiChatText(string body)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return null;
        }

        if (LooksLikeSse(body))
        {
            var deltaSb = new StringBuilder();
            var reasoningSb = new StringBuilder();
            foreach (var dataJson in EnumerateSseDataPayloads(body))
            {
                try
                {
                    using var chunk = JsonDocument.Parse(dataJson);
                    if (!chunk.RootElement.TryGetProperty("choices", out var choices) || choices.GetArrayLength() == 0)
                    {
                        continue;
                    }

                    var first = choices[0];
                    if (first.TryGetProperty("delta", out var delta) && delta.ValueKind == JsonValueKind.Object)
                    {
                        var piece = ReadContentOrPartsText(delta, "content");
                        if (!string.IsNullOrEmpty(piece))
                        {
                            deltaSb.Append(piece);
                        }
                        else if (delta.TryGetProperty("reasoning_content", out var rcProp) && rcProp.ValueKind == JsonValueKind.String)
                        {
                            reasoningSb.Append(rcProp.GetString());
                        }
                    }
                    else if (first.TryGetProperty("message", out var msg))
                    {
                        var full = ExtractTextFromOpenAiMessage(msg);
                        if (!string.IsNullOrWhiteSpace(full))
                        {
                            return full.Trim();
                        }
                    }
                }
                catch
                {
                    // Bỏ qua chunk SSE không hợp lệ.
                }
            }

            var sseResult = deltaSb.Length > 0 ? deltaSb.ToString() : reasoningSb.ToString();
            return string.IsNullOrWhiteSpace(sseResult) ? null : sseResult.Trim();
        }

        try
        {
            using var doc = JsonDocument.Parse(body);
            if (!doc.RootElement.TryGetProperty("choices", out var choices) || choices.GetArrayLength() == 0)
            {
                return null;
            }

            var first = choices[0];
            if (first.TryGetProperty("message", out var message))
            {
                var extracted = ExtractTextFromOpenAiMessage(message);
                if (!string.IsNullOrWhiteSpace(extracted))
                {
                    return extracted.Trim();
                }
            }

            if (first.TryGetProperty("text", out var textProp) && textProp.ValueKind == JsonValueKind.String)
            {
                var legacyText = textProp.GetString();
                if (!string.IsNullOrWhiteSpace(legacyText))
                {
                    return legacyText.Trim();
                }
            }
        }
        catch
        {
            // ignore malformed JSON
        }

        return null;
    }

    public static string? TryExtractOpenAiResponsesText(string body)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return null;
        }

        if (LooksLikeSse(body))
        {
            var deltaSb = new StringBuilder();
            string? completedText = null;
            foreach (var dataJson in EnumerateSseDataPayloads(body))
            {
                try
                {
                    using var doc = JsonDocument.Parse(dataJson);
                    var root = doc.RootElement;
                    var evtType = root.TryGetProperty("type", out var tProp) && tProp.ValueKind == JsonValueKind.String
                        ? tProp.GetString()
                        : null;

                    if (string.Equals(evtType, "response.output_text.delta", StringComparison.OrdinalIgnoreCase) &&
                        root.TryGetProperty("delta", out var dProp) &&
                        dProp.ValueKind == JsonValueKind.String)
                    {
                        deltaSb.Append(dProp.GetString());
                    }
                    else if (string.Equals(evtType, "response.completed", StringComparison.OrdinalIgnoreCase) &&
                             root.TryGetProperty("response", out var respProp))
                    {
                        completedText = ExtractTextFromResponsesObject(respProp);
                    }
                    else
                    {
                        var direct = ExtractTextFromResponsesObject(root);
                        if (!string.IsNullOrWhiteSpace(direct))
                        {
                            completedText = direct;
                        }
                    }
                }
                catch
                {
                    // Bỏ qua chunk SSE không hợp lệ.
                }
            }

            var finalText = deltaSb.Length > 0 ? deltaSb.ToString() : completedText;
            return string.IsNullOrWhiteSpace(finalText) ? null : finalText.Trim();
        }

        try
        {
            using var doc = JsonDocument.Parse(body);
            var text = ExtractTextFromResponsesObject(doc.RootElement);
            return string.IsNullOrWhiteSpace(text) ? null : text.Trim();
        }
        catch
        {
            return null;
        }
    }

    public static string? TryExtractAnthropicText(string body)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return null;
        }

        if (LooksLikeSse(body))
        {
            var sb = new StringBuilder();
            foreach (var dataJson in EnumerateSseDataPayloads(body))
            {
                try
                {
                    using var doc = JsonDocument.Parse(dataJson);
                    var root = doc.RootElement;
                    if (root.TryGetProperty("type", out var tProp) &&
                        string.Equals(tProp.GetString(), "content_block_delta", StringComparison.OrdinalIgnoreCase) &&
                        root.TryGetProperty("delta", out var deltaProp) &&
                        deltaProp.TryGetProperty("text", out var textProp) &&
                        textProp.ValueKind == JsonValueKind.String)
                    {
                        sb.Append(textProp.GetString());
                    }
                }
                catch
                {
                    // Bỏ qua chunk SSE không hợp lệ.
                }
            }

            return sb.Length > 0 ? sb.ToString().Trim() : null;
        }

        try
        {
            using var doc = JsonDocument.Parse(body);
            if (!doc.RootElement.TryGetProperty("content", out var contentArr) || contentArr.ValueKind != JsonValueKind.Array)
            {
                return null;
            }

            var sb = new StringBuilder();
            foreach (var block in contentArr.EnumerateArray())
            {
                var blockType = block.TryGetProperty("type", out var btProp) && btProp.ValueKind == JsonValueKind.String
                    ? btProp.GetString()
                    : "text";
                if (string.Equals(blockType, "text", StringComparison.OrdinalIgnoreCase) &&
                    block.TryGetProperty("text", out var textProp) &&
                    textProp.ValueKind == JsonValueKind.String)
                {
                    sb.Append(textProp.GetString());
                }
            }

            var result = sb.ToString();
            return string.IsNullOrWhiteSpace(result) ? null : result.Trim();
        }
        catch
        {
            return null;
        }
    }

    public static string? TryExtractGeminiText(string body)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return null;
        }

        if (LooksLikeSse(body))
        {
            var answerSb = new StringBuilder();
            var fallbackSb = new StringBuilder();
            foreach (var dataJson in EnumerateSseDataPayloads(body))
            {
                AppendGeminiChunkParts(dataJson, answerSb, fallbackSb);
            }

            var text = answerSb.Length > 0 ? answerSb.ToString() : fallbackSb.ToString();
            return string.IsNullOrWhiteSpace(text) ? null : text.Trim();
        }

        var directAnswer = new StringBuilder();
        var directFallback = new StringBuilder();
        AppendGeminiChunkParts(body, directAnswer, directFallback);
        var directText = directAnswer.Length > 0 ? directAnswer.ToString() : directFallback.ToString();
        return string.IsNullOrWhiteSpace(directText) ? null : directText.Trim();
    }

    public static string TryExtractRemoteError(string? body)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return "Không có chi tiết lỗi.";
        }

        try
        {
            using var doc = JsonDocument.Parse(body);
            var target = doc.RootElement.ValueKind == JsonValueKind.Array && doc.RootElement.GetArrayLength() > 0
                ? doc.RootElement[0]
                : doc.RootElement;

            if (target.ValueKind == JsonValueKind.Object)
            {
                if (target.TryGetProperty("error", out var errProp))
                {
                    if (errProp.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(errProp.GetString()))
                    {
                        return TruncateRemoteError(errProp.GetString()!);
                    }

                    if (errProp.ValueKind == JsonValueKind.Object &&
                        errProp.TryGetProperty("message", out var errMsgProp) &&
                        errMsgProp.ValueKind == JsonValueKind.String &&
                        !string.IsNullOrWhiteSpace(errMsgProp.GetString()))
                    {
                        return TruncateRemoteError(errMsgProp.GetString()!);
                    }
                }

                if (target.TryGetProperty("message", out var topMsgProp) &&
                    topMsgProp.ValueKind == JsonValueKind.String &&
                    !string.IsNullOrWhiteSpace(topMsgProp.GetString()))
                {
                    return TruncateRemoteError(topMsgProp.GetString()!);
                }

                if (target.TryGetProperty("detail", out var detailProp) &&
                    detailProp.ValueKind == JsonValueKind.String &&
                    !string.IsNullOrWhiteSpace(detailProp.GetString()))
                {
                    return TruncateRemoteError(detailProp.GetString()!);
                }
            }
        }
        catch
        {
            // ignore non-json
        }

        return TruncateRemoteError(body.Trim());
    }

    private static string TruncateRemoteError(string text) =>
        text.Length > 400 ? text[..400] + "..." : text;

    private static void AddOpenAiModelEntries(HashSet<string> models, JsonElement array)
    {
        foreach (var item in array.EnumerateArray())
        {
            if (item.ValueKind == JsonValueKind.String)
            {
                var id = StripModelPrefix(item.GetString());
                if (!string.IsNullOrWhiteSpace(id))
                {
                    models.Add(id);
                }
                continue;
            }

            if (item.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            var candidate = ReadFirstStringProperty(item, "id", "slug", "name");
            var clean = StripModelPrefix(candidate);
            if (!string.IsNullOrWhiteSpace(clean))
            {
                models.Add(clean);
            }
        }
    }

    private static string? ReadFirstStringProperty(JsonElement obj, params string[] names)
    {
        foreach (var propName in names)
        {
            if (obj.TryGetProperty(propName, out var prop) && prop.ValueKind == JsonValueKind.String)
            {
                var val = prop.GetString()?.Trim();
                if (!string.IsNullOrWhiteSpace(val))
                {
                    return val;
                }
            }
        }

        return null;
    }

    private static string? StripModelPrefix(string? rawName)
    {
        var trimmed = rawName?.Trim();
        if (string.IsNullOrWhiteSpace(trimmed))
        {
            return null;
        }

        return trimmed.StartsWith("models/", StringComparison.OrdinalIgnoreCase)
            ? trimmed["models/".Length..]
            : trimmed;
    }

    private static string? FindFirstPreferred(IReadOnlyList<string> models, string[] preferredOrder)
    {
        foreach (var candidate in preferredOrder)
        {
            var match = models.FirstOrDefault(m => string.Equals(m, candidate, StringComparison.OrdinalIgnoreCase));
            if (match is not null)
            {
                return match;
            }
        }

        return null;
    }

    private static bool ContainsAnyFragment(string value, string[] fragments) =>
        fragments.Any(f => value.Contains(f, StringComparison.OrdinalIgnoreCase));

    private static object BuildGeminiTextPayload(string prompt) => new
    {
        contents = new[]
        {
            new
            {
                parts = new object[]
                {
                    new { text = prompt }
                }
            }
        }
    };

    private static object BuildGeminiVisionPayload(string prompt, string cleanMime, string cleanBase64) => new
    {
        contents = new[]
        {
            new
            {
                parts = new object[]
                {
                    new { text = prompt },
                    new
                    {
                        inline_data = new
                        {
                            mime_type = cleanMime,
                            data = cleanBase64
                        }
                    }
                }
            }
        }
    };

    private static string? ExtractTextFromOpenAiMessage(JsonElement message)
    {
        if (message.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        var contentText = ReadContentOrPartsText(message, "content");
        if (!string.IsNullOrWhiteSpace(contentText))
        {
            return contentText;
        }

        if (message.TryGetProperty("reasoning_content", out var rcProp) && rcProp.ValueKind == JsonValueKind.String)
        {
            return rcProp.GetString();
        }

        return null;
    }

    private static string? ReadContentOrPartsText(JsonElement obj, string propertyName)
    {
        if (!obj.TryGetProperty(propertyName, out var contentProp))
        {
            return null;
        }

        if (contentProp.ValueKind == JsonValueKind.String)
        {
            return contentProp.GetString();
        }

        if (contentProp.ValueKind == JsonValueKind.Array)
        {
            var sb = new StringBuilder();
            foreach (var part in contentProp.EnumerateArray())
            {
                if (part.TryGetProperty("text", out var tProp) && tProp.ValueKind == JsonValueKind.String)
                {
                    sb.Append(tProp.GetString());
                }
            }
            return sb.ToString();
        }

        return null;
    }

    private static string? ExtractTextFromResponsesObject(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        if (root.TryGetProperty("output_text", out var otProp) && otProp.ValueKind == JsonValueKind.String)
        {
            var direct = otProp.GetString();
            if (!string.IsNullOrWhiteSpace(direct))
            {
                return direct;
            }
        }

        if (root.TryGetProperty("output", out var outputArr) && outputArr.ValueKind == JsonValueKind.Array)
        {
            var sb = new StringBuilder();
            foreach (var item in outputArr.EnumerateArray())
            {
                if (!item.TryGetProperty("content", out var contentArr) || contentArr.ValueKind != JsonValueKind.Array)
                {
                    continue;
                }

                foreach (var block in contentArr.EnumerateArray())
                {
                    if (block.TryGetProperty("text", out var textProp) && textProp.ValueKind == JsonValueKind.String)
                    {
                        sb.Append(textProp.GetString());
                    }
                }
            }

            if (sb.Length > 0)
            {
                return sb.ToString();
            }
        }

        return null;
    }

    private static void AppendGeminiChunkParts(string json, StringBuilder answerSb, StringBuilder fallbackSb)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("candidates", out var candidates) ||
                candidates.GetArrayLength() == 0)
            {
                return;
            }

            var first = candidates[0];
            if (!first.TryGetProperty("content", out var content) ||
                !content.TryGetProperty("parts", out var parts) ||
                parts.ValueKind != JsonValueKind.Array)
            {
                return;
            }

            foreach (var part in parts.EnumerateArray())
            {
                if (!part.TryGetProperty("text", out var textProp) || textProp.ValueKind != JsonValueKind.String)
                {
                    continue;
                }

                var partText = textProp.GetString();
                if (string.IsNullOrEmpty(partText))
                {
                    continue;
                }

                fallbackSb.Append(partText);
                var isThought = part.TryGetProperty("thought", out var thoughtProp) && thoughtProp.ValueKind == JsonValueKind.True;
                if (!isThought)
                {
                    answerSb.Append(partText);
                }
            }
        }
        catch
        {
            // ignore malformed chunk
        }
    }

    private static bool LooksLikeSse(string body)
    {
        var trimmed = body.TrimStart();
        return trimmed.StartsWith("data:", StringComparison.OrdinalIgnoreCase) ||
               trimmed.StartsWith("event:", StringComparison.OrdinalIgnoreCase);
    }

    private static IEnumerable<string> EnumerateSseDataPayloads(string sseBody)
    {
        using var reader = new StringReader(sseBody);
        var dataSb = new StringBuilder();
        string? line;
        while ((line = reader.ReadLine()) is not null)
        {
            if (line.Length == 0)
            {
                if (dataSb.Length > 0)
                {
                    var payload = dataSb.ToString().Trim();
                    dataSb.Clear();
                    if (!string.IsNullOrWhiteSpace(payload) && !string.Equals(payload, "[DONE]", StringComparison.Ordinal))
                    {
                        yield return payload;
                    }
                }
                continue;
            }

            if (line.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
            {
                var slice = line.Length > 5 && line[5] == ' ' ? line[6..] : line[5..];
                if (dataSb.Length > 0)
                {
                    dataSb.AppendLine();
                }
                dataSb.Append(slice);
            }
        }

        if (dataSb.Length > 0)
        {
            var trailing = dataSb.ToString().Trim();
            if (!string.IsNullOrWhiteSpace(trailing) && !string.Equals(trailing, "[DONE]", StringComparison.Ordinal))
            {
                yield return trailing;
            }
        }
    }

    private static string StripDataUrlPrefix(string raw)
    {
        var idx = raw.IndexOf("base64,", StringComparison.OrdinalIgnoreCase);
        return idx >= 0 ? raw[(idx + 7)..].Trim() : raw.Trim();
    }
}
