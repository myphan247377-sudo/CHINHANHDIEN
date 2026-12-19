using DienChiNhanh.Core.Billing;
using DienChiNhanh.Core.Entities;
using DienChiNhanh.Data.Models;
using Microsoft.EntityFrameworkCore;

namespace DienChiNhanh.Data.Services;

/// <summary>
/// Use case quản lý ghi chỉ số điện theo kỳ, cộng dồn đổi công tơ và nhập hàng loạt từ CSV.
/// </summary>
public sealed class ReadingService
{
    private readonly IDbContextFactory<AppDbContext> _contextFactory;

    public ReadingService(IDbContextFactory<AppDbContext> contextFactory)
    {
        _contextFactory = contextFactory;
    }

    public async Task<IReadOnlyList<ReadingEntryDto>> GetEntriesForPeriodAsync(
        int year,
        int month,
        string? searchText = null,
        CancellationToken cancellationToken = default)
    {
        PeriodHelper.ValidatePeriod(year, month);
        await using var db = await _contextFactory.CreateDbContextAsync(cancellationToken);

        var period = await db.BillingPeriods
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.Year == year && p.Month == month, cancellationToken);

        var (prevYear, prevMonth) = PeriodHelper.GetPreviousPeriod(year, month);
        var prevPeriod = await db.BillingPeriods
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.Year == prevYear && p.Month == prevMonth, cancellationToken);

        var metersQuery = db.Meters
            .AsNoTracking()
            .Include(m => m.Customer)
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(searchText))
        {
            var term = searchText.Trim().ToLowerInvariant();
            metersQuery = metersQuery.Where(m =>
                m.SerialNumber.ToLower().Contains(term) ||
                m.Customer.Code.ToLower().Contains(term) ||
                m.Customer.FullName.ToLower().Contains(term));
        }

        var meters = await metersQuery
            .OrderBy(m => m.Customer.Code)
            .ThenBy(m => m.SerialNumber)
            .ToListAsync(cancellationToken);

        var currentReadings = period is null
            ? new Dictionary<int, MeterReading>()
            : await db.MeterReadings
                .AsNoTracking()
                .Include(r => r.Invoice)
                .Where(r => r.BillingPeriodId == period.Id)
                .ToDictionaryAsync(r => r.MeterId, cancellationToken);

        var prevReadings = prevPeriod is null
            ? new Dictionary<int, MeterReading>()
            : await db.MeterReadings
                .AsNoTracking()
                .Where(r => r.BillingPeriodId == prevPeriod.Id)
                .ToDictionaryAsync(r => r.MeterId, cancellationToken);

        var replacementsMap = await db.MeterReplacements
            .AsNoTracking()
            .Where(r => r.PeriodYear == year && r.PeriodMonth == month)
            .ToDictionaryAsync(r => r.NewMeterId, r => r.OldMeterKwh, cancellationToken);

        var result = new List<ReadingEntryDto>();
        foreach (var meter in meters)
        {
            currentReadings.TryGetValue(meter.Id, out var currentReading);

            // Chỉ ẩn công tơ ngừng sử dụng nếu kỳ này chưa có bản ghi lịch sử.
            if ((!meter.IsActive || !meter.Customer.IsActive) && currentReading is null)
            {
                continue;
            }

            int? oldIndex = null;
            string? blockingReason = null;
            var carryoverKwh = 0;

            var cmp = PeriodHelper.ComparePeriods(year, month, meter.StartYear, meter.StartMonth);
            if (cmp < 0)
            {
                blockingReason = $"Công tơ bắt đầu từ kỳ {PeriodHelper.FormatPeriod(meter.StartYear, meter.StartMonth)}.";
            }
            else if (cmp == 0)
            {
                oldIndex = meter.InitialIndex;
                replacementsMap.TryGetValue(meter.Id, out carryoverKwh);
            }
            else
            {
                if (prevReadings.TryGetValue(meter.Id, out var prevReading) &&
                    prevReading.Status == ReadingStatus.Issued)
                {
                    oldIndex = prevReading.NewIndex;
                }
                else
                {
                    blockingReason = $"Thiếu chỉ số đã phát hành của kỳ {PeriodHelper.FormatPeriod(prevYear, prevMonth)}.";
                }
            }

            if (currentReading is not null)
            {
                oldIndex = currentReading.OldIndex;
                carryoverKwh = currentReading.CarryoverKwh;
            }

            result.Add(new ReadingEntryDto(
                MeterId: meter.Id,
                CustomerId: meter.CustomerId,
                CustomerCode: meter.Customer.Code,
                CustomerName: meter.Customer.FullName,
                CustomerAddress: meter.Customer.Address,
                MeterSerialNumber: meter.SerialNumber,
                StartYear: meter.StartYear,
                StartMonth: meter.StartMonth,
                ReadingId: currentReading?.Id,
                OldIndex: oldIndex,
                NewIndex: currentReading?.NewIndex,
                ConsumptionKwh: currentReading?.ConsumptionKwh,
                Status: currentReading?.Status,
                InvoiceId: currentReading?.Invoice?.Id,
                BlockingReason: blockingReason,
                CarryoverKwh: carryoverKwh,
                CustomerType: meter.Customer.CustomerType,
                RowVersion: RowVersionHelper.Encode(currentReading?.RowVersion)));
        }

        return result;
    }

    public Task<MeterReading> SaveDraftReadingAsync(
        int meterId,
        int year,
        int month,
        int newIndex,
        CancellationToken cancellationToken = default) =>
        SaveDraftReadingAsync(meterId, year, month, newIndex, null, cancellationToken);

    public async Task<MeterReading> SaveDraftReadingAsync(
        int meterId,
        int year,
        int month,
        int newIndex,
        string? expectedRowVersion,
        CancellationToken cancellationToken = default)
    {
        PeriodHelper.ValidatePeriod(year, month);

        if (newIndex < 0)
        {
            throw new DomainValidationException("Chỉ số mới phải là số nguyên không âm.", "NewIndex");
        }

        await using var db = await _contextFactory.CreateDbContextAsync(cancellationToken);

        var meter = await db.Meters
            .Include(m => m.Customer)
            .FirstOrDefaultAsync(m => m.Id == meterId, cancellationToken)
            ?? throw new DomainValidationException("Không tìm thấy công tơ được chọn.", "MeterId");

        var period = await db.BillingPeriods
            .FirstOrDefaultAsync(p => p.Year == year && p.Month == month, cancellationToken);

        MeterReading? existingReading = null;
        if (period is not null)
        {
            existingReading = await db.MeterReadings
                .FirstOrDefaultAsync(r => r.MeterId == meterId && r.BillingPeriodId == period.Id, cancellationToken);
        }

        const string concurrencyMessage =
            "Chỉ số công tơ kỳ này vừa được người khác cập nhật hoặc phát hành. Vui lòng tải lại bảng ghi trước khi lưu.";

        if (existingReading is not null && existingReading.Status == ReadingStatus.Issued)
        {
            throw new DomainValidationException(
                "Chỉ số kỳ này đã phát hành hóa đơn và bị khóa, không thể chỉnh sửa.",
                "NewIndex");
        }

        if (existingReading is not null)
        {
            RowVersionHelper.ApplyExpectedRowVersion(
                db,
                existingReading,
                existingReading.RowVersion,
                expectedRowVersion,
                concurrencyMessage);
        }

        if (existingReading?.NewIndexCd != null || existingReading?.NewIndexTd != null)
            throw new DomainValidationException("Dùng ghi chỉ số nâng cao để sửa công tơ ba khung giờ.");

        if (existingReading is null && (!meter.IsActive || !meter.Customer.IsActive))
        {
            throw new DomainValidationException(
                "Hộ hoặc công tơ đã ngừng sử dụng, không thể ghi chỉ số mới.",
                "MeterId");
        }

        var cmp = PeriodHelper.ComparePeriods(year, month, meter.StartYear, meter.StartMonth);
        if (cmp < 0)
        {
            throw new DomainValidationException(
                $"Kỳ ghi ({PeriodHelper.FormatPeriod(year, month)}) nhỏ hơn tháng bắt đầu của công tơ ({PeriodHelper.FormatPeriod(meter.StartYear, meter.StartMonth)}).",
                "Period");
        }

        int oldIndex;
        int? prevConsumption = null;
        var carryoverKwh = 0;

        if (cmp == 0)
        {
            oldIndex = meter.InitialIndex;
            carryoverKwh = await db.MeterReplacements
                .AsNoTracking()
                .Where(r => r.NewMeterId == meterId && r.PeriodYear == year && r.PeriodMonth == month)
                .Select(r => r.OldMeterKwh)
                .FirstOrDefaultAsync(cancellationToken);
        }
        else
        {
            var (prevYear, prevMonth) = PeriodHelper.GetPreviousPeriod(year, month);
            var prevPeriod = await db.BillingPeriods
                .AsNoTracking()
                .FirstOrDefaultAsync(p => p.Year == prevYear && p.Month == prevMonth, cancellationToken);

            var prevReading = prevPeriod is null
                ? null
                : await db.MeterReadings
                    .AsNoTracking()
                    .FirstOrDefaultAsync(
                        r => r.MeterId == meterId && r.BillingPeriodId == prevPeriod.Id,
                        cancellationToken);

            if (prevReading is null || prevReading.Status != ReadingStatus.Issued)
            {
                throw new DomainValidationException(
                    $"Thiếu chỉ số đã phát hành của kỳ {PeriodHelper.FormatPeriod(prevYear, prevMonth)}. Không thể dùng chỉ số nháp làm đầu kỳ kế tiếp.",
                    "Period");
            }

            oldIndex = prevReading.NewIndex;
            prevConsumption = prevReading.ConsumptionKwh;
        }

        if (newIndex < oldIndex)
        {
            throw new DomainValidationException(
                $"Chỉ số mới ({newIndex:N0}) phải lớn hơn hoặc bằng chỉ số cũ ({oldIndex:N0}).",
                "NewIndex");
        }

        var consumption = TariffCalculator.CalculateConsumption(
            oldIndex,
            newIndex,
            meter.DialDigits,
            meter.Multiplier,
            isRollover: false) + carryoverKwh;

        var (approvalStatus, deviationPct, anomalyReason) =
            InspectionService.EvaluateAnomaly(consumption, prevConsumption);

        if (period is null)
        {
            var startDate = new DateOnly(year, month, 1);
            period = new BillingPeriod
            {
                Year = year,
                Month = month,
                FromDate = startDate,
                ToDate = startDate.AddMonths(1).AddDays(-1)
            };
            db.BillingPeriods.Add(period);
            await db.SaveChangesAsync(cancellationToken);
        }

        if (existingReading is null)
        {
            existingReading = new MeterReading
            {
                MeterId = meterId,
                BillingPeriodId = period.Id,
                OldIndex = oldIndex,
                NewIndex = newIndex,
                CarryoverKwh = carryoverKwh,
                ConsumptionKwh = consumption,
                Status = ReadingStatus.Draft,
                ApprovalStatus = approvalStatus,
                DeviationPercent = deviationPct,
                AnomalyReason = anomalyReason,
                UpdatedAt = DateTime.UtcNow
            };
            db.MeterReadings.Add(existingReading);
        }
        else
        {
            existingReading.OldIndex = oldIndex;
            existingReading.NewIndex = newIndex;
            existingReading.CarryoverKwh = carryoverKwh;
            existingReading.ConsumptionKwh = consumption;
            existingReading.ApprovalStatus = approvalStatus;
            existingReading.DeviationPercent = deviationPct;
            existingReading.AnomalyReason = anomalyReason;
            existingReading.ApprovedBy = string.Empty;
            existingReading.ApprovedAt = null;
            existingReading.UpdatedAt = DateTime.UtcNow;
        }

        await RowVersionHelper.SaveChangesWithConcurrencyAsync(db, concurrencyMessage, cancellationToken);
        return existingReading;
    }

    public async Task<ReadingImportResultDto> ImportDraftReadingsAsync(
        int year,
        int month,
        IReadOnlyList<ReadingImportRowInput> rows,
        CancellationToken cancellationToken = default)
    {
        PeriodHelper.ValidatePeriod(year, month);

        await using var db = await _contextFactory.CreateDbContextAsync(cancellationToken);
        var activeMeters = await db.Meters
            .AsNoTracking()
            .Include(m => m.Customer)
            .Where(m => m.IsActive && m.Customer.IsActive)
            .ToListAsync(cancellationToken);

        var byCode = activeMeters
            .GroupBy(m => m.Customer.Code.Trim().ToUpperInvariant())
            .ToDictionary(g => g.Key, g => g.First().Id);

        var bySerial = activeMeters
            .ToDictionary(m => m.SerialNumber.Trim().ToUpperInvariant(), m => m.Id);

        var importedCount = 0;
        var skippedCount = 0;
        var errors = new List<ReadingImportErrorDto>();

        foreach (var row in rows)
        {
            var key = (row.CustomerCodeOrSerial ?? string.Empty).Trim().ToUpperInvariant();
            if (string.IsNullOrWhiteSpace(key))
            {
                skippedCount++;
                errors.Add(new ReadingImportErrorDto(row.LineNumber, "(Trống)", "Thiếu mã khách hàng hoặc số sê-ri công tơ."));
                continue;
            }

            if (!byCode.TryGetValue(key, out var meterId) && !bySerial.TryGetValue(key, out meterId))
            {
                skippedCount++;
                errors.Add(new ReadingImportErrorDto(row.LineNumber, key, $"Không tìm thấy công tơ đang hoạt động cho mã/sê-ri '{key}'."));
                continue;
            }

            try
            {
                await SaveDraftReadingAsync(meterId, year, month, row.NewIndex, cancellationToken);
                importedCount++;
            }
            catch (DomainValidationException ex)
            {
                skippedCount++;
                errors.Add(new ReadingImportErrorDto(row.LineNumber, key, ex.Message));
            }
        }

        return new ReadingImportResultDto(importedCount, skippedCount, errors);
    }
}
