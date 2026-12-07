using DienChiNhanh.Core.Entities;
using DienChiNhanh.Data.Models;
using Microsoft.EntityFrameworkCore;

namespace DienChiNhanh.Data.Services;

/// <summary>
/// Use case ghi nhận bất biến (INSERT-only) và tra cứu nhật ký kiểm toán nghiệp vụ &amp; bảo mật.
/// </summary>
public sealed class AuditService
{
    private readonly IDbContextFactory<AppDbContext> _contextFactory;

    public AuditService(IDbContextFactory<AppDbContext> contextFactory)
    {
        _contextFactory = contextFactory;
    }

    public async Task LogAsync(
        string username,
        string actorFullName,
        string actorRole,
        string action,
        string entityType,
        string entityKey,
        string summary,
        CancellationToken cancellationToken = default) =>
        await LogWithDiffAsync(username, actorFullName, actorRole, action, entityType, entityKey, summary, null, null, cancellationToken);

    public async Task LogWithDiffAsync(
        string username,
        string actorFullName,
        string actorRole,
        string action,
        string entityType,
        string entityKey,
        string summary,
        string? oldDataJson = null,
        string? newDataJson = null,
        CancellationToken cancellationToken = default)
    {
        await using var db = await _contextFactory.CreateDbContextAsync(cancellationToken);

        db.AuditLogs.Add(new AuditLog
        {
            Timestamp = DateTime.Now,
            Username = Truncate(username, 50),
            ActorFullName = Truncate(actorFullName, 120),
            ActorRole = Truncate(actorRole, 40),
            Action = Truncate(action, 80),
            EntityType = Truncate(entityType, 50),
            EntityKey = Truncate(entityKey, 80),
            Summary = Truncate(summary, 400),
            OldDataJson = oldDataJson,
            NewDataJson = newDataJson
        });

        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<AuditLogDto>> QueryAsync(
        string? searchText = null,
        string? action = null,
        int limit = 200,
        CancellationToken cancellationToken = default)
    {
        if (limit < 1 || limit > 1000)
        {
            limit = 200;
        }

        await using var db = await _contextFactory.CreateDbContextAsync(cancellationToken);

        var query = db.AuditLogs.AsNoTracking().AsQueryable();

        if (!string.IsNullOrWhiteSpace(action))
        {
            var act = action.Trim();
            query = query.Where(a => a.Action == act);
        }

        if (!string.IsNullOrWhiteSpace(searchText))
        {
            var term = searchText.Trim().ToLowerInvariant();
            query = query.Where(a =>
                a.Username.ToLower().Contains(term) ||
                a.ActorFullName.ToLower().Contains(term) ||
                a.EntityKey.ToLower().Contains(term) ||
                a.Summary.ToLower().Contains(term) ||
                a.Action.ToLower().Contains(term));
        }

        var rows = await query
            .OrderByDescending(a => a.Timestamp)
            .ThenByDescending(a => a.Id)
            .Take(limit)
            .ToListAsync(cancellationToken);

        return rows.Select(a => new AuditLogDto(
            Id: a.Id,
            Timestamp: a.Timestamp,
            Username: a.Username,
            ActorFullName: a.ActorFullName,
            ActorRole: a.ActorRole,
            Action: a.Action,
            EntityType: a.EntityType,
            EntityKey: a.EntityKey,
            Summary: a.Summary,
            OldDataJson: a.OldDataJson,
            NewDataJson: a.NewDataJson))
            .ToList();
    }

    private static string Truncate(string? value, int maxLength)
    {
        var v = (value ?? string.Empty).Trim();
        return v.Length <= maxLength ? v : v[..maxLength];
    }
}
