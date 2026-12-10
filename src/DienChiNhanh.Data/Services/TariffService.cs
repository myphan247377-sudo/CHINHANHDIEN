using DienChiNhanh.Core.Billing;
using DienChiNhanh.Core.Entities;
using DienChiNhanh.Data.Models;
using Microsoft.EntityFrameworkCore;

namespace DienChiNhanh.Data.Services;

/// <summary>
/// Use case quản lý phiên bản biểu giá điện theo nhóm khách hàng, quyết định BCT và khóa chỉnh sửa khi đã sử dụng.
/// </summary>
public sealed class TariffService
{
    private readonly IDbContextFactory<AppDbContext> _contextFactory;

    public TariffService(IDbContextFactory<AppDbContext> contextFactory)
    {
        _contextFactory = contextFactory;
    }

    public async Task<IReadOnlyList<TariffVersionDto>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await _contextFactory.CreateDbContextAsync(cancellationToken);

        var versions = await db.TariffVersions
            .AsNoTracking()
            .Include(v => v.Tiers)
                .ThenInclude(t => t.TariffGroup)
            .OrderBy(v => v.CustomerType)
            .ThenByDescending(v => v.EffectiveFrom)
            .ToListAsync(cancellationToken);

        var usedIds = await db.Invoices
            .AsNoTracking()
            .Select(i => i.TariffVersionId)
            .Distinct()
            .ToHashSetAsync(cancellationToken);

        return versions.Select(v =>
        {
            var displayTiers = SelectDisplayTiers(v);
            return new TariffVersionDto(
                Id: v.Id,
                EffectiveFrom: v.EffectiveFrom,
                SourceLabel: v.SourceLabel,
                VatBasisPoints: v.VatBasisPoints,
                IsLocked: usedIds.Contains(v.Id),
                Tiers: displayTiers,
                CustomerType: v.CustomerType,
                RowVersion: RowVersionHelper.Encode(v.RowVersion));
        }).ToList();
    }

    public async Task<TariffVersionDto> SaveAsync(
        SaveTariffVersionRequest request,
        CancellationToken cancellationToken = default)
    {
        var sourceLabel = (request.SourceLabel ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(sourceLabel))
        {
            throw new DomainValidationException("Nhãn nguồn biểu giá không được để trống.", "SourceLabel");
        }

        var orderedTiers = TariffCalculator.ValidateTariff(
            new TariffSpec(request.VatBasisPoints, request.Tiers));

        await using var db = await _contextFactory.CreateDbContextAsync(cancellationToken);

        var duplicateDate = await db.TariffVersions.AnyAsync(
            v => v.CustomerType == request.CustomerType &&
                 v.EffectiveFrom == request.EffectiveFrom &&
                 (!request.Id.HasValue || v.Id != request.Id.Value),
            cancellationToken);

        if (duplicateDate)
        {
            var groupLabel = request.CustomerType == CustomerType.Business ? "Kinh doanh" : "Sinh hoạt";
            throw new DomainValidationException(
                $"Đã tồn tại biểu giá nhóm {groupLabel} có ngày hiệu lực {CurrencyFormatter.FormatDate(request.EffectiveFrom)}.",
                "EffectiveFrom");
        }

        var defaultGroupCode = request.CustomerType == CustomerType.Business ? "KD_KHAC" : "SH";
        var defaultGroupId = await db.TariffGroups
            .AsNoTracking()
            .Where(g => g.Code == defaultGroupCode)
            .Select(g => (int?)g.Id)
            .FirstOrDefaultAsync(cancellationToken);

        const string concurrencyMessage =
            "Biểu giá điện vừa được người khác cập nhật hoặc đã khóa. Vui lòng tải lại trang biểu giá.";

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            TariffVersion entity;
            if (request.Id.HasValue)
            {
                var isUsed = await db.Invoices.AnyAsync(i => i.TariffVersionId == request.Id.Value, cancellationToken);
                if (isUsed)
                {
                    throw new DomainValidationException(
                        "Phiên bản biểu giá này đã được dùng phát hành hóa đơn nên đã khóa sửa. Vui lòng tạo phiên bản mới cho kỳ sau.",
                        "Tariff");
                }

                entity = await db.TariffVersions
                    .Include(v => v.Tiers)
                    .FirstOrDefaultAsync(v => v.Id == request.Id.Value, cancellationToken)
                    ?? throw new DomainValidationException("Không tìm thấy phiên bản biểu giá cần sửa.");

                RowVersionHelper.ApplyExpectedRowVersion(
                    db,
                    entity,
                    entity.RowVersion,
                    request.RowVersion,
                    concurrencyMessage);

                entity.CustomerType = request.CustomerType;
                entity.EffectiveFrom = request.EffectiveFrom;
                entity.SourceLabel = sourceLabel;
                entity.VatBasisPoints = request.VatBasisPoints;
                db.Entry(entity).Property(x => x.SourceLabel).IsModified = true;

                // Chỉ thay thế các bậc thuộc nhóm mục tiêu, giữ nguyên các nhóm Stage 5 khác (SX, KD_LUUTRU, HCSN...)
                var tiersToReplace = entity.Tiers
                    .Where(t => t.TariffGroupId is null || t.TariffGroupId == defaultGroupId)
                    .ToList();
                db.TariffTiers.RemoveRange(tiersToReplace);
                await db.SaveChangesAsync(cancellationToken);

                var replacementTiers = BuildTierEntities(entity.Id, defaultGroupId, orderedTiers);
                db.TariffTiers.AddRange(replacementTiers);
            }
            else
            {
                entity = new TariffVersion
                {
                    CustomerType = request.CustomerType,
                    DecisionNumber = sourceLabel.Length <= 40 ? sourceLabel : sourceLabel[..40],
                    EffectiveFrom = request.EffectiveFrom,
                    SourceLabel = sourceLabel,
                    VatBasisPoints = request.VatBasisPoints,
                    IsActive = true,
                    CreatedAt = DateTime.UtcNow,
                    Tiers = BuildTierEntities(0, defaultGroupId, orderedTiers)
                };

                db.TariffVersions.Add(entity);
            }

            await RowVersionHelper.SaveChangesWithConcurrencyAsync(db, concurrencyMessage, cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            return new TariffVersionDto(
                Id: entity.Id,
                EffectiveFrom: entity.EffectiveFrom,
                SourceLabel: entity.SourceLabel,
                VatBasisPoints: entity.VatBasisPoints,
                IsLocked: false,
                Tiers: orderedTiers,
                CustomerType: entity.CustomerType,
                RowVersion: RowVersionHelper.Encode(entity.RowVersion));
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }
    }

    private static List<TariffTierSpec> SelectDisplayTiers(TariffVersion v)
    {
        var tiers = v.Tiers.AsEnumerable();
        if (tiers.Any(t => t.TariffGroup is not null))
        {
            if (v.CustomerType == CustomerType.Household)
            {
                tiers = tiers.Where(t => t.TariffGroup is null || t.TariffGroup.Code == "SH");
            }
            else
            {
                tiers = tiers.Where(t => t.TariffGroup is null || t.TariffGroup.Code == "KD_KHAC");
            }
        }

        return tiers
            .OrderBy(t => t.TierOrder)
            .Select(t => new TariffTierSpec(t.TierOrder, t.UpperBoundKwh, t.UnitPriceVnd))
            .ToList();
    }

    private static List<TariffTier> BuildTierEntities(
        int tariffVersionId,
        int? groupId,
        IReadOnlyList<TariffTierSpec> orderedTiers)
    {
        var prevUpper = 0;
        var list = new List<TariffTier>(orderedTiers.Count);
        foreach (var t in orderedTiers)
        {
            list.Add(new TariffTier
            {
                TariffVersionId = tariffVersionId,
                TariffGroupId = groupId,
                VoltageLevel = VoltageLevel.Low,
                TimeSlot = TariffTimeSlot.TieredOrFlat,
                TierOrder = t.TierOrder,
                FromKwh = prevUpper == 0 ? 0 : prevUpper + 1,
                UpperBoundKwh = t.UpperBoundKwh,
                UnitPriceVnd = t.UnitPriceVnd,
                UnitPriceDecimal = t.UnitPriceVnd
            });

            if (t.UpperBoundKwh.HasValue)
            {
                prevUpper = t.UpperBoundKwh.Value;
            }
        }

        return list;
    }
}
