using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Text;
using System.Text.Json;
using DienChiNhanh.Core.Billing;
using DienChiNhanh.Data;
using DienChiNhanh.Data.Models;

namespace DienChiNhanh.Desktop.Services;

public sealed record AppDownloadUpdateResult(
    string FilePath,
    string FileName,
    string Sha256,
    bool ChecksumVerified,
    bool Launched,
    bool WillRestart = false,
    bool SelfReplaceScheduled = false,
    string Message = "");

/// <summary>
/// Kiểm tra, tải về theo tiến trình, xác thực SHA-256 và tự động cập nhật bản phát hành mới từ GitHub Releases.
/// </summary>
public sealed class AppUpdateService
{
    public const string GitHubOwner = "myphan732005-crypto";
    public const string GitHubRepo = "DIenChiNhanh";
    public const string ReleasesPageUrl = $"https://github.com/{GitHubOwner}/{GitHubRepo}/releases";
    private const string LatestReleaseApiUrl = $"https://api.github.com/repos/{GitHubOwner}/{GitHubRepo}/releases/latest";

    private static readonly HttpClient SharedHttp = CreateMetadataClient();
    private static readonly HttpClient DownloadHttp = CreateDownloadClient();

    private static HttpClient CreateMetadataClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd($"DienChiNhanh/{GetCurrentVersionString()}");
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return client;
    }

    private static HttpClient CreateDownloadClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromMinutes(15) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd($"DienChiNhanh/{GetCurrentVersionString()}");
        return client;
    }

    public static string GetCurrentVersionString()
    {
        var ver = Assembly.GetExecutingAssembly().GetName().Version;
        return ver is not null ? $"{ver.Major}.{ver.Minor}.{ver.Build}" : "4.2.0";
    }

    public async Task<AppVersionCheckResult> CheckForUpdateAsync(CancellationToken cancellationToken = default)
    {
        var currentVersion = GetCurrentVersionString();

        try
        {
            using var res = await SharedHttp.GetAsync(LatestReleaseApiUrl, cancellationToken);
            if (res.StatusCode == System.Net.HttpStatusCode.NotFound)
            {
                return new AppVersionCheckResult(
                    CurrentVersion: currentVersion,
                    LatestVersion: currentVersion,
                    HasUpdate: false,
                    ReleaseUrl: ReleasesPageUrl,
                    ReleaseName: "Chưa có bản Release nào được phát hành trên GitHub",
                    ReleaseNotes: "Kho lưu trữ chưa tạo tag phát hành (v*). Bạn đang dùng phiên bản mới nhất hiện có.",
                    DownloadUrl: null,
                    DownloadAssetName: null,
                    ChecksumUrl: null,
                    PublishedAt: null);
            }

            if (!res.IsSuccessStatusCode)
            {
                throw new DomainValidationException(
                    $"Không thể kiểm tra cập nhật từ GitHub (HTTP {(int)res.StatusCode}).");
            }

            var json = await res.Content.ReadAsStringAsync(cancellationToken);
            return UpdateVersionHelper.ParseGitHubReleaseJson(json, currentVersion, ReleasesPageUrl);
        }
        catch (DomainValidationException)
        {
            throw;
        }
        catch (JsonException ex)
        {
            throw new DomainValidationException($"Dữ liệu phát hành từ GitHub không hợp lệ: {ex.Message}");
        }
        catch (Exception ex)
        {
            throw new DomainValidationException($"Không thể kết nối GitHub Releases: {ex.Message}");
        }
    }

    public async Task<AppDownloadUpdateResult> DownloadAndVerifyAsync(
        string downloadUrl,
        string assetName,
        string? checksumUrl,
        bool launchInstaller,
        Action<AppUpdateProgressDto>? onProgress = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(downloadUrl) ||
            !downloadUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            throw new DomainValidationException("Đường dẫn tải bản cập nhật không hợp lệ.");
        }

        var safeName = Path.GetFileName(string.IsNullOrWhiteSpace(assetName) ? "DienChiNhanh-Update.exe" : assetName);
        var updatesDir = Path.Combine(DatabaseConfig.GetConfigDirectory(), "updates");
        Directory.CreateDirectory(updatesDir);
        var partPath = Path.Combine(updatesDir, $"{safeName}.part");
        var targetPath = Path.Combine(updatesDir, safeName);

        try
        {
            onProgress?.Invoke(new AppUpdateProgressDto(
                Stage: "downloading",
                Percent: 0,
                DownloadedBytes: 0,
                TotalBytes: 0,
                Message: $"Đang kết nối máy chủ tải {safeName}..."));

            using (var res = await DownloadHttp.GetAsync(downloadUrl, HttpCompletionOption.ResponseHeadersRead, cancellationToken))
            {
                res.EnsureSuccessStatusCode();
                var totalBytes = res.Content.Headers.ContentLength ?? 0;

                await using var remoteStream = await res.Content.ReadAsStreamAsync(cancellationToken);
                await using var fileStream = File.Create(partPath);

                var buffer = new byte[81920];
                long downloadedBytes = 0;
                var lastPercent = -1;
                var stopwatch = Stopwatch.StartNew();
                long lastReportMs = -200;

                while (true)
                {
                    var read = await remoteStream.ReadAsync(buffer, cancellationToken);
                    if (read <= 0)
                    {
                        break;
                    }

                    await fileStream.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                    downloadedBytes += read;

                    var percent = totalBytes > 0
                        ? Math.Clamp((int)Math.Floor(downloadedBytes * 95.0 / totalBytes), 0, 95)
                        : 0;
                    var elapsedMs = stopwatch.ElapsedMilliseconds;

                    if (percent != lastPercent || elapsedMs - lastReportMs >= 120)
                    {
                        lastPercent = percent;
                        lastReportMs = elapsedMs;
                        var progressText = totalBytes > 0
                            ? $"Đang tải bản cập nhật ({FormatMb(downloadedBytes)} / {FormatMb(totalBytes)} MB)..."
                            : $"Đang tải bản cập nhật ({FormatMb(downloadedBytes)} MB)...";

                        onProgress?.Invoke(new AppUpdateProgressDto(
                            Stage: "downloading",
                            Percent: percent,
                            DownloadedBytes: downloadedBytes,
                            TotalBytes: totalBytes,
                            Message: progressText));
                    }
                }
            }

            onProgress?.Invoke(new AppUpdateProgressDto(
                Stage: "verifying",
                Percent: 97,
                DownloadedBytes: 0,
                TotalBytes: 0,
                Message: "Đang kiểm tra toàn vẹn tệp SHA-256..."));

            string actualSha;
            await using (var verifyStream = File.OpenRead(partPath))
            {
                actualSha = await UpdateVersionHelper.ComputeSha256HexAsync(verifyStream, cancellationToken);
            }

            var checksumVerified = false;
            if (!string.IsNullOrWhiteSpace(checksumUrl))
            {
                var sumsRaw = await SharedHttp.GetStringAsync(checksumUrl, cancellationToken);
                var map = UpdateVersionHelper.ParseSha256Sums(sumsRaw);
                if (map.TryGetValue(safeName, out var expectedSha))
                {
                    if (!string.Equals(expectedSha, actualSha, StringComparison.OrdinalIgnoreCase))
                    {
                        TryDeleteFile(partPath);
                        throw new DomainValidationException(
                            $"Kiểm tra SHA-256 thất bại cho tệp '{safeName}'. Bản tải về đã bị xóa để đảm bảo an toàn.");
                    }

                    checksumVerified = true;
                }
            }

            File.Move(partPath, targetPath, overwrite: true);

            if (!launchInstaller)
            {
                const string savedOnlyMsg = "Đã tải và xác thực xong tệp bản cập nhật mới.";
                onProgress?.Invoke(new AppUpdateProgressDto("completed", 100, 0, 0, savedOnlyMsg));
                return new AppDownloadUpdateResult(
                    FilePath: targetPath,
                    FileName: safeName,
                    Sha256: actualSha,
                    ChecksumVerified: checksumVerified,
                    Launched: false,
                    WillRestart: false,
                    SelfReplaceScheduled: false,
                    Message: savedOnlyMsg);
            }

            if (safeName.Contains("Setup", StringComparison.OrdinalIgnoreCase))
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = targetPath,
                    UseShellExecute = true
                });

                const string setupMsg = "Đã tải xong bộ cài đặt mới và đang khởi chạy trình cài đặt; ứng dụng sẽ tự đóng để cập nhật.";
                onProgress?.Invoke(new AppUpdateProgressDto("completed", 100, 0, 0, setupMsg));
                return new AppDownloadUpdateResult(
                    FilePath: targetPath,
                    FileName: safeName,
                    Sha256: actualSha,
                    ChecksumVerified: checksumVerified,
                    Launched: true,
                    WillRestart: true,
                    SelfReplaceScheduled: false,
                    Message: setupMsg);
            }

            if (CanSelfReplaceCurrentExecutable(out var currentExePath))
            {
                var scriptPath = Path.Combine(updatesDir, "apply-update.ps1");
                await File.WriteAllTextAsync(
                    scriptPath,
                    UpdateVersionHelper.BuildSelfUpdatePowerShellScript(),
                    new UTF8Encoding(encoderShouldEmitUTF8Identifier: true),
                    cancellationToken);

                var psi = new ProcessStartInfo
                {
                    FileName = "powershell.exe",
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    WindowStyle = ProcessWindowStyle.Hidden
                };
                psi.ArgumentList.Add("-NoProfile");
                psi.ArgumentList.Add("-NonInteractive");
                psi.ArgumentList.Add("-WindowStyle");
                psi.ArgumentList.Add("Hidden");
                psi.ArgumentList.Add("-ExecutionPolicy");
                psi.ArgumentList.Add("Bypass");
                psi.ArgumentList.Add("-File");
                psi.ArgumentList.Add(scriptPath);
                psi.ArgumentList.Add("-ProcessId");
                psi.ArgumentList.Add(Environment.ProcessId.ToString(CultureInfo.InvariantCulture));
                psi.ArgumentList.Add("-SourcePath");
                psi.ArgumentList.Add(targetPath);
                psi.ArgumentList.Add("-TargetPath");
                psi.ArgumentList.Add(currentExePath);

                Process.Start(psi);

                const string applyingMsg = "Đang tự thay thế phiên bản mới và khởi động lại ứng dụng...";
                onProgress?.Invoke(new AppUpdateProgressDto("applying", 100, 0, 0, applyingMsg));
                return new AppDownloadUpdateResult(
                    FilePath: targetPath,
                    FileName: safeName,
                    Sha256: actualSha,
                    ChecksumVerified: checksumVerified,
                    Launched: true,
                    WillRestart: true,
                    SelfReplaceScheduled: true,
                    Message: applyingMsg);
            }

            Process.Start(new ProcessStartInfo
            {
                FileName = targetPath,
                WorkingDirectory = updatesDir,
                UseShellExecute = true
            });

            var launchedNewMsg = $"Đã tải bản mới về '{targetPath}' và đang mở phiên bản mới.";
            onProgress?.Invoke(new AppUpdateProgressDto("completed", 100, 0, 0, launchedNewMsg));
            return new AppDownloadUpdateResult(
                FilePath: targetPath,
                FileName: safeName,
                Sha256: actualSha,
                ChecksumVerified: checksumVerified,
                Launched: true,
                WillRestart: false,
                SelfReplaceScheduled: false,
                Message: launchedNewMsg);
        }
        catch
        {
            TryDeleteFile(partPath);
            throw;
        }
    }

    private static bool CanSelfReplaceCurrentExecutable(out string currentExePath)
    {
        currentExePath = Environment.ProcessPath ?? string.Empty;
        if (string.IsNullOrWhiteSpace(currentExePath) ||
            !File.Exists(currentExePath) ||
            !currentExePath.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (string.Equals(Path.GetFileName(currentExePath), "dotnet.exe", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var dir = Path.GetDirectoryName(currentExePath);
        if (string.IsNullOrWhiteSpace(dir))
        {
            return false;
        }

        var probe = Path.Combine(dir, $".dcn-update-{Guid.NewGuid():N}.tmp");
        try
        {
            File.WriteAllText(probe, "ok");
            File.Delete(probe);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static string FormatMb(long bytes) =>
        (bytes / (1024.0 * 1024.0)).ToString("0.0", CultureInfo.InvariantCulture);

    private static void TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch
        {
            // Bỏ qua lỗi dọn tệp tạm.
        }
    }
}
