using System.Reflection;
using System.Text.Json;
using Microsoft.Data.SqlClient;

namespace DienChiNhanh.Data;

public sealed record DatabaseConnectionSettings(
    string Server = "xphanvanmy.mssql.somee.com",
    string Database = "xphanvanmy",
    bool UseWindowsAuth = false,
    string Username = "xphanvanmy_SQLLogin_1",
    string Password = "hk9es1of8o",
    bool TrustServerCertificate = true,
    string ConnectionMode = "DirectSql",
    string ApiBaseUrl = "http://localhost:5088");

/// <summary>
/// Quản lý cấu hình kết nối Microsoft SQL Server cho ứng dụng và công cụ EF Migrations.
/// </summary>
public static class DatabaseConfig
{
    private const string EmbeddedDefaultConfigName = "DienChiNhanh.Desktop.Assets.default-db-config.json";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    public static string GetConfigDirectory()
    {
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return Path.Combine(localAppData, "DienChiNhanh");
    }

    public static string GetConfigFilePath() =>
        Path.Combine(GetConfigDirectory(), "db-config.json");

    public static DatabaseConnectionSettings LoadSettings()
    {
        var envConn = Environment.GetEnvironmentVariable("DIENCHINHANH_CONNECTION_STRING");
        if (!string.IsNullOrWhiteSpace(envConn))
        {
            return ParseConnectionString(envConn);
        }

        var configPath = GetConfigFilePath();
        if (File.Exists(configPath))
        {
            try
            {
                var json = File.ReadAllText(configPath);
                var loaded = JsonSerializer.Deserialize<DatabaseConnectionSettings>(json, JsonOptions);
                if (loaded is not null && (!string.IsNullOrWhiteSpace(loaded.Server) && !string.IsNullOrWhiteSpace(loaded.Database) || string.Equals(loaded.ConnectionMode, "ApiServer", StringComparison.OrdinalIgnoreCase)))
                {
                    return NormalizeSettings(loaded);
                }
            }
            catch
            {
                // Bỏ qua tệp cấu hình hỏng, tiếp tục kiểm tra nguồn dự phòng.
            }
        }

        var appSettingsPath = Path.Combine(AppContext.BaseDirectory, "appsettings.json");
        if (File.Exists(appSettingsPath))
        {
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(appSettingsPath));
                if (doc.RootElement.TryGetProperty("ConnectionStrings", out var cs) &&
                    cs.TryGetProperty("DefaultConnection", out var defConn) &&
                    defConn.ValueKind == JsonValueKind.String)
                {
                    var raw = defConn.GetString();
                    if (!string.IsNullOrWhiteSpace(raw))
                    {
                        return ParseConnectionString(raw);
                    }
                }

                var flat = JsonSerializer.Deserialize<DatabaseConnectionSettings>(doc.RootElement.GetRawText(), JsonOptions);
                if (flat is not null && (!string.IsNullOrWhiteSpace(flat.Server) && !string.IsNullOrWhiteSpace(flat.Database) || string.Equals(flat.ConnectionMode, "ApiServer", StringComparison.OrdinalIgnoreCase)))
                {
                    return NormalizeSettings(flat);
                }
            }
            catch
            {
                // Bỏ qua nếu appsettings.json không hợp lệ.
            }
        }

        try
        {
            var entryAssembly = Assembly.GetEntryAssembly();
            using var embeddedStream = entryAssembly?.GetManifestResourceStream(EmbeddedDefaultConfigName);
            if (embeddedStream is not null)
            {
                var embedded = JsonSerializer.Deserialize<DatabaseConnectionSettings>(embeddedStream, JsonOptions);
                if (embedded is not null && (!string.IsNullOrWhiteSpace(embedded.Server) && !string.IsNullOrWhiteSpace(embedded.Database) || string.Equals(embedded.ConnectionMode, "ApiServer", StringComparison.OrdinalIgnoreCase)))
                {
                    return NormalizeSettings(embedded);
                }
            }
        }
        catch
        {
            // Bỏ qua nếu cấu hình nhúng không hợp lệ.
        }

        return new DatabaseConnectionSettings();
    }

    public static void SaveSettings(DatabaseConnectionSettings settings)
    {
        var dir = GetConfigDirectory();
        Directory.CreateDirectory(dir);
        var normalized = NormalizeSettings(settings);
        var json = JsonSerializer.Serialize(normalized, JsonOptions);
        File.WriteAllText(GetConfigFilePath(), json);
    }

    public static DatabaseConnectionSettings NormalizeSettings(DatabaseConnectionSettings settings)
    {
        var mode = string.Equals(settings.ConnectionMode, "ApiServer", StringComparison.OrdinalIgnoreCase)
            ? "ApiServer"
            : "DirectSql";
        var apiBaseUrl = string.IsNullOrWhiteSpace(settings.ApiBaseUrl)
            ? "http://localhost:5088"
            : settings.ApiBaseUrl.Trim().TrimEnd('/');

        return settings with
        {
            ConnectionMode = mode,
            ApiBaseUrl = apiBaseUrl
        };
    }

    public static string BuildConnectionString(
        DatabaseConnectionSettings settings,
        bool connectToMaster = false)
    {
        var builder = new SqlConnectionStringBuilder
        {
            DataSource = string.IsNullOrWhiteSpace(settings.Server) ? "." : settings.Server.Trim(),
            InitialCatalog = connectToMaster
                ? "master"
                : string.IsNullOrWhiteSpace(settings.Database) ? "DienChiNhanh" : settings.Database.Trim(),
            IntegratedSecurity = settings.UseWindowsAuth,
            TrustServerCertificate = settings.TrustServerCertificate,
            MultipleActiveResultSets = true,
            ConnectTimeout = 30
        };

        if (!settings.UseWindowsAuth)
        {
            builder.UserID = settings.Username.Trim();
            builder.Password = settings.Password;
        }

        return builder.ConnectionString;
    }

    public static DatabaseConnectionSettings ParseConnectionString(string connectionString)
    {
        var builder = new SqlConnectionStringBuilder(connectionString);
        return new DatabaseConnectionSettings(
            Server: string.IsNullOrWhiteSpace(builder.DataSource) ? "." : builder.DataSource,
            Database: string.IsNullOrWhiteSpace(builder.InitialCatalog) ? "DienChiNhanh" : builder.InitialCatalog,
            UseWindowsAuth: builder.IntegratedSecurity,
            Username: builder.UserID ?? string.Empty,
            Password: builder.Password ?? string.Empty,
            TrustServerCertificate: builder.TrustServerCertificate);
    }
}
