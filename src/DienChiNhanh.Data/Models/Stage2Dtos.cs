using DienChiNhanh.Core.Entities;

namespace DienChiNhanh.Data.Models;

public sealed record UserDto(
    int Id,
    string Username,
    string FullName,
    UserRole Role,
    bool IsActive,
    DateTime CreatedAt,
    int? CustomerId = null,
    string? CustomerCode = null,
    string? CustomerName = null,
    string? CurrentPassword = null);

public sealed record SaveUserRequest(
    int? Id,
    string Username,
    string FullName,
    UserRole Role,
    string? Password,
    int? CustomerId = null);

public sealed record ChangeUserPasswordRequest(string NewPassword);

public sealed record AuditLogDto(
    int Id,
    DateTime Timestamp,
    string Username,
    string ActorFullName,
    string ActorRole,
    string Action,
    string EntityType,
    string EntityKey,
    string Summary,
    string? OldDataJson = null,
    string? NewDataJson = null);

public sealed record ReplaceMeterRequest(
    int OldMeterId,
    int PeriodYear,
    int PeriodMonth,
    int OldMeterFinalIndex,
    string NewMeterSerialNumber,
    int NewMeterInitialIndex,
    string Reason);

public sealed record MeterReplacementDto(
    int Id,
    int CustomerId,
    string CustomerCode,
    string CustomerName,
    int OldMeterId,
    string OldMeterSerial,
    int NewMeterId,
    string NewMeterSerial,
    int PeriodYear,
    int PeriodMonth,
    int OldMeterStartIndex,
    int OldMeterFinalIndex,
    int OldMeterKwh,
    int NewMeterInitialIndex,
    string Reason,
    DateTime ReplacedAt);

public sealed record ReadingImportRowInput(
    int LineNumber,
    string CustomerCodeOrSerial,
    int NewIndex);

public sealed record ReadingImportErrorDto(
    int LineNumber,
    string Identifier,
    string Message);

public sealed record ReadingImportResultDto(
    int ImportedCount,
    int SkippedCount,
    IReadOnlyList<ReadingImportErrorDto> Errors);
