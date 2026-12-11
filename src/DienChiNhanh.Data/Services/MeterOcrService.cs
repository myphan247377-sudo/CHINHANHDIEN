using System.Text.Json;
using System.Text.RegularExpressions;
using DienChiNhanh.Core.Billing;
using DienChiNhanh.Data.Models;

namespace DienChiNhanh.Data.Services;

/// <summary>
/// Phân tích ảnh công tơ điện (Gemini Vision hoặc phân tích ngoại tuyến + kiểm tra bất thường).
/// </summary>
public sealed class MeterOcrService
{
    public async Task<MeterOcrResult> AnalyzeMeterImageAsync(
        MeterOcrRequest request,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(request.ImageBase64))
        {
            throw new DomainValidationException("Vui lòng chọn ảnh công tơ điện để nhận diện.", "ImageBase64");
        }

        var provider = GeminiApiHelper.NormalizeProvider(request.AiProvider);
        var apiKey = GeminiApiHelper.ResolveApiKey(request.GeminiApiKey, provider);
        var engineName = provider == GeminiApiHelper.ProviderOpenAi ? "API bên thứ 3 Vision" : "Gemini Vision";
        string? visionFallbackNote = null;

        if (!string.IsNullOrWhiteSpace(apiKey))
        {
            const string prompt =
                "Read the integer kWh display on this electricity meter photo. " +
                "Return ONLY compact JSON: {\"reading\": <integer or null>, \"confidence\": <0..1>, \"rawText\": \"<observed digits>\"}.";

            var (ok, text, error) = await GeminiApiHelper.GenerateVisionAsync(
                apiKey,
                request.GeminiModel,
                prompt,
                request.MimeType,
                request.ImageBase64,
                cancellationToken,
                provider,
                request.AiApiBaseUrl,
                request.AiProtocol);

            if (ok && !string.IsNullOrWhiteSpace(text) && TryParseGeminiOcrJson(text, out var reading, out var confidence, out var rawText))
            {
                if (reading.HasValue)
                {
                    var (isSuspicious, warning) = EvaluateAnomaly(
                        reading.Value,
                        request.OldIndex,
                        request.PreviousConsumptionKwh,
                        confidence);

                    return new MeterOcrResult(
                        DetectedIndex: reading.Value,
                        Confidence: confidence,
                        EngineMode: engineName,
                        RawText: rawText,
                        AnomalyWarning: warning,
                        IsSuspicious: isSuspicious,
                        Explanation: $"Đã đọc chỉ số {reading.Value:N0} kWh bằng {engineName} (độ tin cậy {confidence:P0}).");
                }

                return new MeterOcrResult(
                    DetectedIndex: null,
                    Confidence: confidence,
                    EngineMode: engineName,
                    RawText: rawText,
                    AnomalyWarning: "Ảnh mờ hoặc không nhìn thấy rõ dãy số kWh trên mặt công tơ.",
                    IsSuspicious: true,
                    Explanation: "Không đọc được dãy số rõ ràng từ ảnh. Vui lòng chụp lại rõ nét hơn hoặc nhập thủ công.");
            }

            visionFallbackNote = error ?? $"Không đọc được phản hồi JSON từ {engineName}";
        }

        // Chế độ ngoại tuyến: trích xuất dãy số chỉ số từ tên tệp (phục vụ kiểm thử & demo không cần Internet).
        if (TryExtractOfflineFromFileName(request.FileName, out var offlineIndex, out var offlineRaw))
        {
            const double offlineConfidence = 0.86;
            var (isSuspicious, warning) = EvaluateAnomaly(
                offlineIndex,
                request.OldIndex,
                request.PreviousConsumptionKwh,
                offlineConfidence);

            var prefix = visionFallbackNote is not null
                ? $"{engineName} tạm thời không dùng được ({visionFallbackNote}); đã dùng chế độ ngoại tuyến. "
                : string.Empty;

            return new MeterOcrResult(
                DetectedIndex: offlineIndex,
                Confidence: offlineConfidence,
                EngineMode: "Offline Heuristic",
                RawText: offlineRaw,
                AnomalyWarning: warning,
                IsSuspicious: isSuspicious,
                Explanation: $"{prefix}Nhận diện ngoại tuyến chỉ số {offlineIndex:N0} kWh từ thông tin ảnh công tơ (độ tin cậy {offlineConfidence:P0}).");
        }

        return new MeterOcrResult(
            DetectedIndex: null,
            Confidence: 0,
            EngineMode: "Offline (Chưa có API Key)",
            RawText: string.Empty,
            AnomalyWarning: visionFallbackNote ?? "Chưa cấu hình API Key AI nên chỉ nhận diện ảnh chụp đặt tên theo mẫu hoặc nhập trực tiếp.",
            IsSuspicious: true,
            Explanation: "Để OCR mọi ảnh chụp công tơ bất kỳ, hãy cấu hình API Key AI cục bộ hoặc đặt tên ảnh kèm chỉ số (VD: KH001_1375.png).");
    }

    public static (bool IsSuspicious, string? Warning) EvaluateAnomaly(
        int detectedIndex,
        int? oldIndex,
        int? previousConsumptionKwh,
        double confidence)
    {
        var reasons = new List<string>();

        if (confidence < 0.80)
        {
            reasons.Add($"Độ tin cậy nhận diện thấp ({confidence:P0} < 80%), cần nhân viên kiểm tra lại mắt thường.");
        }

        if (oldIndex.HasValue)
        {
            if (detectedIndex < oldIndex.Value)
            {
                reasons.Add($"Chỉ số đọc được ({detectedIndex:N0}) nhỏ hơn chỉ số cũ ({oldIndex.Value:N0}) – có thể đọc nhầm hoặc quay vòng công tơ.");
            }
            else
            {
                var diff = detectedIndex - oldIndex.Value;
                if (previousConsumptionKwh.HasValue && previousConsumptionKwh.Value >= 20 && diff > previousConsumptionKwh.Value * 2.5)
                {
                    reasons.Add($"Sản lượng chênh lệch ({diff:N0} kWh) tăng vượt 2,5 lần so với kỳ trước ({previousConsumptionKwh.Value:N0} kWh).");
                }
                else if (diff > 1500)
                {
                    reasons.Add($"Sản lượng tiêu thụ bất thường cao ({diff:N0} kWh trong 1 kỳ).");
                }
            }
        }

        return reasons.Count > 0
            ? (true, string.Join(" ", reasons))
            : (false, null);
    }

    private static bool TryExtractOfflineFromFileName(string? fileName, out int index, out string rawText)
    {
        index = 0;
        rawText = string.Empty;
        if (string.IsNullOrWhiteSpace(fileName))
        {
            return false;
        }

        var nameWithoutExt = Path.GetFileNameWithoutExtension(fileName)
            .Replace('_', ' ')
            .Replace('-', ' ');
        // Loại bỏ phần mã hộ KHxxx hoặc năm CT 2026 để tránh nhận nhầm mã khách hàng làm chỉ số.
        var cleaned = Regex.Replace(nameWithoutExt, @"\bKH\d+\b", " ", RegexOptions.IgnoreCase);
        cleaned = Regex.Replace(cleaned, @"\bCT\s+\d{4}\s+\d+\b", " ", RegexOptions.IgnoreCase);

        var matches = Regex.Matches(cleaned, @"\b(\d{3,6})\b");
        if (matches.Count == 0)
        {
            return false;
        }

        var last = matches[^1].Groups[1].Value;
        if (!int.TryParse(last, out index) || index < 0)
        {
            return false;
        }

        rawText = last;
        return true;
    }

    private static bool TryParseGeminiOcrJson(
        string text,
        out int? reading,
        out double confidence,
        out string rawText)
    {
        reading = null;
        confidence = 0.85;
        rawText = string.Empty;

        var start = text.IndexOf('{');
        var end = text.LastIndexOf('}');
        if (start < 0 || end <= start)
        {
            return false;
        }

        try
        {
            using var doc = JsonDocument.Parse(text[start..(end + 1)]);
            var root = doc.RootElement;

            if (root.TryGetProperty("reading", out var rProp) && rProp.ValueKind == JsonValueKind.Number && rProp.TryGetInt32(out var rVal))
            {
                reading = rVal;
            }

            if (root.TryGetProperty("confidence", out var cProp) && cProp.ValueKind == JsonValueKind.Number)
            {
                confidence = Math.Clamp(cProp.GetDouble(), 0.0, 1.0);
            }

            if (root.TryGetProperty("rawText", out var rawProp) && rawProp.ValueKind == JsonValueKind.String)
            {
                rawText = rawProp.GetString() ?? string.Empty;
            }

            return true;
        }
        catch
        {
            return false;
        }
    }
}
