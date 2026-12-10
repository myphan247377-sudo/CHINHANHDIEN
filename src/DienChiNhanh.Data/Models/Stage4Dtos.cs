namespace DienChiNhanh.Data.Models;

public sealed record MeterOcrRequest(
    string ImageBase64,
    string MimeType,
    int? OldIndex,
    int? PreviousConsumptionKwh = null,
    string? FileName = null,
    string? GeminiApiKey = null,
    string? GeminiModel = null,
    string? AiProvider = null,
    string? AiApiBaseUrl = null,
    string? AiProtocol = null);

public sealed record MeterOcrResult(
    int? DetectedIndex,
    double Confidence,
    string EngineMode,
    string RawText,
    string? AnomalyWarning,
    bool IsSuspicious,
    string Explanation);

public sealed record AppVersionCheckResult(
    string CurrentVersion,
    string LatestVersion,
    bool HasUpdate,
    string ReleaseUrl,
    string? ReleaseName,
    string? ReleaseNotes,
    string? DownloadUrl,
    string? DownloadAssetName,
    string? ChecksumUrl,
    string? PublishedAt,
    long? DownloadSizeBytes = null);

public sealed record AppUpdateProgressDto(
    string Stage,
    int Percent,
    long DownloadedBytes,
    long TotalBytes,
    string Message);
