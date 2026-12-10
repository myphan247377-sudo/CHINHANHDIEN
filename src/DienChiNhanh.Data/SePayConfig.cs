using System.Text.Json;
using DienChiNhanh.Data.Models;

namespace DienChiNhanh.Data;

public sealed record SePaySettings(
    string ApiToken = "",
    string BankId = "TPB",
    string BankName = "TPBank",
    string AccountNumber = "10007032005",
    string AccountHolderName = "PHAN VAN MY",
    string WebhookApiKey = "");

public sealed record SePaySettingsViewDto(
    bool HasApiToken,
    string MaskedApiToken,
    string BankId,
    string BankName,
    string AccountNumber,
    string AccountHolderName,
    bool HasWebhookApiKey,
    string MaskedWebhookApiKey,
    string ConfigPath);

/// <summary>
/// Quản lý cấu hình kết nối SePay API/Webhook cục bộ (tách biệt khỏi Git để bảo vệ API Token).
/// </summary>
public static class SePayConfig
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    public static string GetConfigFilePath() =>
        Path.Combine(DatabaseConfig.GetConfigDirectory(), "sepay-config.json");

    public static SePaySettings LoadSettings()
    {
        var baseSettings = LoadFromFiles();
        var envToken = Environment.GetEnvironmentVariable("SEPAY_API_TOKEN");
        var envWebhookKey = Environment.GetEnvironmentVariable("SEPAY_WEBHOOK_API_KEY");
        var envAccount = Environment.GetEnvironmentVariable("SEPAY_ACCOUNT_NUMBER");
        var envBankId = Environment.GetEnvironmentVariable("SEPAY_BANK_ID");
        var envBankName = Environment.GetEnvironmentVariable("SEPAY_BANK_NAME");
        var envHolder = Environment.GetEnvironmentVariable("SEPAY_ACCOUNT_HOLDER_NAME");

        if (string.IsNullOrWhiteSpace(envToken) &&
            string.IsNullOrWhiteSpace(envWebhookKey) &&
            string.IsNullOrWhiteSpace(envAccount) &&
            string.IsNullOrWhiteSpace(envBankId) &&
            string.IsNullOrWhiteSpace(envBankName) &&
            string.IsNullOrWhiteSpace(envHolder))
        {
            return baseSettings;
        }

        return NormalizeSettings(baseSettings with
        {
            ApiToken = !string.IsNullOrWhiteSpace(envToken) ? envToken.Trim() : baseSettings.ApiToken,
            WebhookApiKey = !string.IsNullOrWhiteSpace(envWebhookKey) ? envWebhookKey.Trim() : baseSettings.WebhookApiKey,
            AccountNumber = !string.IsNullOrWhiteSpace(envAccount) ? envAccount.Trim() : baseSettings.AccountNumber,
            BankId = !string.IsNullOrWhiteSpace(envBankId) ? envBankId.Trim() : baseSettings.BankId,
            BankName = !string.IsNullOrWhiteSpace(envBankName) ? envBankName.Trim() : baseSettings.BankName,
            AccountHolderName = !string.IsNullOrWhiteSpace(envHolder) ? envHolder.Trim() : baseSettings.AccountHolderName
        });
    }

    public static SePaySettingsViewDto LoadView() => ToViewDto(LoadSettings());

    public static SePaySettingsViewDto SaveSettings(SaveSePaySettingsRequest request)
    {
        var current = LoadFromFiles();
        var nextToken = request.ClearApiToken
            ? string.Empty
            : (!string.IsNullOrWhiteSpace(request.ApiToken) ? request.ApiToken.Trim() : current.ApiToken);
        var nextWebhookKey = request.ClearWebhookApiKey
            ? string.Empty
            : (!string.IsNullOrWhiteSpace(request.WebhookApiKey) ? request.WebhookApiKey.Trim() : current.WebhookApiKey);

        var updated = NormalizeSettings(new SePaySettings(
            ApiToken: nextToken,
            BankId: !string.IsNullOrWhiteSpace(request.BankId) ? request.BankId.Trim() : current.BankId,
            BankName: !string.IsNullOrWhiteSpace(request.BankName) ? request.BankName.Trim() : current.BankName,
            AccountNumber: !string.IsNullOrWhiteSpace(request.AccountNumber) ? request.AccountNumber.Trim() : current.AccountNumber,
            AccountHolderName: !string.IsNullOrWhiteSpace(request.AccountHolderName) ? request.AccountHolderName.Trim() : current.AccountHolderName,
            WebhookApiKey: nextWebhookKey));

        var configPath = GetConfigFilePath();
        Directory.CreateDirectory(Path.GetDirectoryName(configPath)!);
        File.WriteAllText(configPath, JsonSerializer.Serialize(updated, JsonOptions));

        return ToViewDto(updated);
    }

    public static string MaskSecret(string? secret)
    {
        if (string.IsNullOrWhiteSpace(secret))
        {
            return string.Empty;
        }

        var trimmed = secret.Trim();
        if (trimmed.Length <= 8)
        {
            return new string('*', trimmed.Length);
        }

        return $"{trimmed[..4]}...{trimmed[^4..]}";
    }

    private static SePaySettings LoadFromFiles()
    {
        var configPath = GetConfigFilePath();
        if (File.Exists(configPath))
        {
            try
            {
                var loaded = JsonSerializer.Deserialize<SePaySettings>(File.ReadAllText(configPath), JsonOptions);
                if (loaded is not null)
                {
                    return NormalizeSettings(loaded);
                }
            }
            catch
            {
                // Bỏ qua tệp cấu hình hỏng, tiếp tục kiểm tra nguồn dự phòng.
            }
        }

        foreach (var fileName in new[] { "appsettings.Local.json", "appsettings.json" })
        {
            var path = Path.Combine(AppContext.BaseDirectory, fileName);
            if (!File.Exists(path))
            {
                continue;
            }

            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(path));
                if (doc.RootElement.TryGetProperty("SePay", out var section) && section.ValueKind == JsonValueKind.Object)
                {
                    var loaded = JsonSerializer.Deserialize<SePaySettings>(section.GetRawText(), JsonOptions);
                    if (loaded is not null)
                    {
                        return NormalizeSettings(loaded);
                    }
                }
            }
            catch
            {
                // Bỏ qua nếu JSON lỗi.
            }
        }

        return NormalizeSettings(new SePaySettings());
    }

    private static SePaySettings NormalizeSettings(SePaySettings settings) =>
        new(
            ApiToken: (settings.ApiToken ?? string.Empty).Trim(),
            BankId: string.IsNullOrWhiteSpace(settings.BankId) ? "TPB" : settings.BankId.Trim().ToUpperInvariant(),
            BankName: string.IsNullOrWhiteSpace(settings.BankName) ? "TPBank" : settings.BankName.Trim(),
            AccountNumber: string.IsNullOrWhiteSpace(settings.AccountNumber) ? "10007032005" : settings.AccountNumber.Trim(),
            AccountHolderName: string.IsNullOrWhiteSpace(settings.AccountHolderName) ? "PHAN VAN MY" : settings.AccountHolderName.Trim(),
            WebhookApiKey: (settings.WebhookApiKey ?? string.Empty).Trim());

    private static SePaySettingsViewDto ToViewDto(SePaySettings settings) =>
        new(
            HasApiToken: !string.IsNullOrWhiteSpace(settings.ApiToken),
            MaskedApiToken: MaskSecret(settings.ApiToken),
            BankId: settings.BankId,
            BankName: settings.BankName,
            AccountNumber: settings.AccountNumber,
            AccountHolderName: settings.AccountHolderName,
            HasWebhookApiKey: !string.IsNullOrWhiteSpace(settings.WebhookApiKey),
            MaskedWebhookApiKey: MaskSecret(settings.WebhookApiKey),
            ConfigPath: GetConfigFilePath());
}
