using DienChiNhanh.Core.Billing;
using DienChiNhanh.Core.Entities;
using DienChiNhanh.Data.Models;
using Microsoft.EntityFrameworkCore;

namespace DienChiNhanh.Data.Services;

/// <summary>
/// Use case ghi chỉ số nâng cao (3 khung giờ, quay vòng 10^k, HSN), đồng bộ AMR/Offline Batch,
/// phát hiện bất thường ±30% / SL=0 và quy trình Phiếu phúc tra bắt buộc trước khi tính tiền.
/// </summary>
public sealed class InspectionService
{
    public const decimal DefaultAnomalyThresholdPercent = 30.0m;

    private readonly IDbContextFactory<AppDbContext> _contextFactory;

    public InspectionService(IDbContextFactory<AppDbContext> contextFactory)
    {
        _contextFactory = contextFactory;
    }

    public async Task<MeterReading> SaveAdvancedReadingAsync(
        SaveAdvancedReadingRequest request,
        CancellationToken cancellationToken = default)
    {
        PeriodHelper.ValidatePeriod(request.Year, request.Month);
        if (request.NewIndex < 0)
        {
            throw new DomainValidationException("Chỉ số mới phải là số nguyên không âm.", "NewIndex");
        }

        await using var db = await _contextFactory.CreateDbContextAsync(cancellationToken);

        var meter = await db.Meters
            .Include(m => m.Customer)
            .FirstOrDefaultAsync(m => m.Id == request.MeterId, cancellationToken)
            ?? throw new DomainValidationException("Không tìm thấy công tơ được chọn.", "MeterId");

        if (!meter.IsActive || !meter.Customer.IsActive)
            throw new DomainValidationException("Công tơ hoặc khách hàng đã ngừng hoạt động.");
        if (request.NewIndexCd.HasValue != request.NewIndexTd.HasValue)
            throw new DomainValidationException("Phải nhập cả chỉ số cao điểm và thấp điểm.");

        var period = await db.BillingPeriods
            .FirstOrDefaultAsync(p => p.Year == request.Year && p.Month == request.Month, cancellationToken);

        MeterReading? existing = period is null
            ? null
            : await db.MeterReadings
                .FirstOrDefaultAsync(r => r.MeterId == request.MeterId && r.BillingPeriodId == period.Id, cancellationToken);

        const string concurrencyMessage =
            "Chỉ số công tơ kỳ này vừa được người khác cập nhật hoặc phát hành.";

        if (existing is not null && existing.Status == ReadingStatus.Issued)
        {
            throw new DomainValidationException(
                "Chỉ số kỳ này đã phát hành hóa đơn và bị khóa, không thể chỉnh sửa.",
                "NewIndex");
        }

        if (existing is not null)
        {
            RowVersionHelper.ApplyExpectedRowVersion(
                db,
                existing,
                existing.RowVersion,
                request.ExpectedRowVersion,
                concurrencyMessage);
        }

        var cmp = PeriodHelper.ComparePeriods(request.Year, request.Month, meter.StartYear, meter.StartMonth);
        if (cmp < 0)
        {
            throw new DomainValidationException(
                $"Kỳ ghi ({PeriodHelper.FormatPeriod(request.Year, request.Month)}) nhỏ hơn kỳ bắt đầu công tơ.",
                "Period");
        }

        int oldIndex;
        int? oldCd = null;
        int? oldTd = null;
        int? prevConsumption = null;
        var carryoverKwh = 0;

        if (cmp == 0)
        {
            oldIndex = meter.InitialIndex;
            carryoverKwh = await db.MeterReplacements
                .AsNoTracking()
                .Where(r => r.NewMeterId == request.MeterId && r.PeriodYear == request.Year && r.PeriodMonth == request.Month)
                .Select(r => r.OldMeterKwh)
                .FirstOrDefaultAsync(cancellationToken);
        }
        else
        {
            var (prevYear, prevMonth) = PeriodHelper.GetPreviousPeriod(request.Year, request.Month);
            var prevPeriod = await db.BillingPeriods
                .AsNoTracking()
                .FirstOrDefaultAsync(p => p.Year == prevYear && p.Month == prevMonth, cancellationToken);

            var prevReading = prevPeriod is null
                ? null
                : await db.MeterReadings
                    .AsNoTracking()
                    .FirstOrDefaultAsync(r => r.MeterId == request.MeterId && r.BillingPeriodId == prevPeriod.Id, cancellationToken);

            if (prevReading is null || prevReading.Status != ReadingStatus.Issued)
            {
                throw new DomainValidationException(
                    $"Thiếu chỉ số đã phát hành của kỳ {PeriodHelper.FormatPeriod(prevYear, prevMonth)}.",
                    "Period");
            }

            oldIndex = prevReading.NewIndex;
            oldCd = prevReading.NewIndexCd;
            oldTd = prevReading.NewIndexTd;
            prevConsumption = prevReading.ConsumptionKwh;
        }

        int consumption;
        if (request.NewIndexCd.HasValue && request.NewIndexTd.HasValue)
        {
            var bt = TariffCalculator.CalculateConsumption(oldIndex, request.NewIndex, meter.DialDigits, meter.Multiplier, request.IsRollover);
            var cd = TariffCalculator.CalculateConsumption(oldCd ?? 0, request.NewIndexCd.Value, meter.DialDigits, meter.Multiplier, request.IsRollover);
            var td = TariffCalculator.CalculateConsumption(oldTd ?? 0, request.NewIndexTd.Value, meter.DialDigits, meter.Multiplier, request.IsRollover);
            consumption = bt + cd + td + carryoverKwh;
        }
        else
        {
            consumption = TariffCalculator.CalculateConsumption(
                oldIndex,
                request.NewIndex,
                meter.DialDigits,
                meter.Multiplier,
                request.IsRollover) + carryoverKwh;
        }

        var (approvalStatus, deviationPct, anomalyReason) = EvaluateAnomaly(consumption, prevConsumption);

        if (period is null)
        {
            var startDate = new DateOnly(request.Year, request.Month, 1);
            period = new BillingPeriod
            {
                Year = request.Year,
                Month = request.Month,
                FromDate = startDate,
                ToDate = startDate.AddMonths(1).AddDays(-1)
            };
            db.BillingPeriods.Add(period);
            await db.SaveChangesAsync(cancellationToken);
        }

        if (existing is null)
        {
            existing = new MeterReading
            {
                MeterId = request.MeterId,
                BillingPeriodId = period.Id,
                OldIndex = oldIndex,
                NewIndex = request.NewIndex,
                OldIndexCd = oldCd,
                NewIndexCd = request.NewIndexCd,
                OldIndexTd = oldTd,
                NewIndexTd = request.NewIndexTd,
                IsRollover = request.IsRollover,
                CarryoverKwh = carryoverKwh,
                ConsumptionKwh = consumption,
                PhotoUrl = (request.PhotoUrl ?? string.Empty).Trim(),
                Status = ReadingStatus.Draft,
                ApprovalStatus = approvalStatus,
                DeviationPercent = deviationPct,
                AnomalyReason = anomalyReason,
                UpdatedAt = DateTime.UtcNow
            };
            db.MeterReadings.Add(existing);
        }
        else
        {
            existing.OldIndex = oldIndex;
            existing.NewIndex = request.NewIndex;
            existing.OldIndexCd = oldCd;
            existing.NewIndexCd = request.NewIndexCd;
            existing.OldIndexTd = oldTd;
            existing.NewIndexTd = request.NewIndexTd;
            existing.IsRollover = request.IsRollover;
            existing.CarryoverKwh = carryoverKwh;
            existing.ConsumptionKwh = consumption;
            existing.PhotoUrl = (request.PhotoUrl ?? existing.PhotoUrl).Trim();
            existing.ApprovalStatus = approvalStatus;
            existing.DeviationPercent = deviationPct;
            existing.AnomalyReason = anomalyReason;
            existing.UpdatedAt = DateTime.UtcNow;
        }

        await RowVersionHelper.SaveChangesWithConcurrencyAsync(db, concurrencyMessage, cancellationToken);
        return existing;
    }

    public async Task<BatchReadingSyncResult> SyncOfflineBatchAsync(
        BatchReadingSyncRequest request,
        CancellationToken cancellationToken = default)
    {
        PeriodHelper.ValidatePeriod(request.Year, request.Month);
        var readingIds = new List<int>();
        var errors = new List<string>();
        var savedCount = 0;
        var anomalyCount = 0;
        var skippedCount = 0;

        foreach (var item in request.Items)
        {
            try
            {
                await using var checkDb = await _contextFactory.CreateDbContextAsync(cancellationToken);
                var existing = await checkDb.MeterReadings
                    .AsNoTracking()
                    .Include(r => r.BillingPeriod)
                    .FirstOrDefaultAsync(r =>
                        r.MeterId == item.MeterId &&
                        r.BillingPeriod.Year == request.Year &&
                        r.BillingPeriod.Month == request.Month,
                        cancellationToken);

                if (existing is not null &&
                    (existing.Status == ReadingStatus.Issued ||
                     (existing.NewIndex == item.NewIndex &&
                      existing.NewIndexCd == item.NewIndexCd &&
                      existing.NewIndexTd == item.NewIndexTd)))
                {
                    skippedCount++;
                    readingIds.Add(existing.Id);
                    continue;
                }

                var saved = await SaveAdvancedReadingAsync(new SaveAdvancedReadingRequest(
                    MeterId: item.MeterId,
                    Year: request.Year,
                    Month: request.Month,
                    NewIndex: item.NewIndex,
                    NewIndexCd: item.NewIndexCd,
                    NewIndexTd: item.NewIndexTd,
                    IsRollover: item.IsRollover,
                    PhotoUrl: item.PhotoUrl), cancellationToken);

                savedCount++;
                readingIds.Add(saved.Id);
                if (saved.ApprovalStatus == ReadingApprovalStatus.AnomalyWarning)
                {
                    anomalyCount++;
                }
            }
            catch (DomainValidationException ex)
            {
                skippedCount++;
                errors.Add($"Công tơ ID={item.MeterId}: {ex.Message}");
            }
        }

        return new BatchReadingSyncResult(savedCount, anomalyCount, skippedCount, readingIds, errors);
    }

    public async Task<BatchReadingSyncResult> SyncAmrReadingsAsync(
        int year,
        int month,
        int? readingRouteId = null,
        CancellationToken cancellationToken = default)
    {
        PeriodHelper.ValidatePeriod(year, month);
        await using var db = await _contextFactory.CreateDbContextAsync(cancellationToken);

        var amrMeters = await db.Meters
            .AsNoTracking()
            .Include(m => m.Contract)
            .Include(m => m.Customer)
            .Where(m => m.IsActive && m.Customer.IsActive && m.IsAmr &&
                        (!readingRouteId.HasValue || (m.Contract != null && m.Contract.ReadingRouteId == readingRouteId.Value)))
            .ToListAsync(cancellationToken);

        var items = new List<BatchReadingItem>();
        var (prevYear, prevMonth) = PeriodHelper.GetPreviousPeriod(year, month);
        var prevReadings = await db.MeterReadings
            .AsNoTracking()
            .Include(r => r.BillingPeriod)
            .Where(r => r.BillingPeriod.Year == prevYear && r.BillingPeriod.Month == prevMonth && r.Status == ReadingStatus.Issued)
            .ToDictionaryAsync(r => r.MeterId, cancellationToken);

        foreach (var meter in amrMeters)
        {
            var cmp = PeriodHelper.ComparePeriods(year, month, meter.StartYear, meter.StartMonth);
            if (cmp < 0)
            {
                continue;
            }

            int baseBt;
            int baseCd = 0;
            int baseTd = 0;

            if (cmp == 0)
            {
                baseBt = meter.InitialIndex;
            }
            else if (prevReadings.TryGetValue(meter.Id, out var prev))
            {
                baseBt = prev.NewIndex;
                baseCd = prev.NewIndexCd ?? 0;
                baseTd = prev.NewIndexTd ?? 0;
            }
            else
            {
                continue;
            }

            if (meter.PhaseType == 3)
            {
                items.Add(new BatchReadingItem(
                    MeterId: meter.Id,
                    NewIndex: baseBt + 1000,
                    NewIndexCd: baseCd + 400,
                    NewIndexTd: baseTd + 400,
                    PhotoUrl: $"amr://auto/{meter.SerialNumber}/{year}{month:00}"));
            }
            else
            {
                items.Add(new BatchReadingItem(
                    MeterId: meter.Id,
                    NewIndex: baseBt + 280,
                    PhotoUrl: $"amr://auto/{meter.SerialNumber}/{year}{month:00}"));
            }
        }

        return await SyncOfflineBatchAsync(new BatchReadingSyncRequest(year, month, items), cancellationToken);
    }

    public async Task<IReadOnlyList<AnomalyReadingDto>> GetAnomaliesAsync(
        int year,
        int month,
        CancellationToken cancellationToken = default)
    {
        PeriodHelper.ValidatePeriod(year, month);
        await using var db = await _contextFactory.CreateDbContextAsync(cancellationToken);

        var list = await db.MeterReadings
            .AsNoTracking()
            .Include(r => r.Meter)
                .ThenInclude(m => m.Customer)
            .Include(r => r.BillingPeriod)
            .Include(r => r.InspectionTickets)
            .Where(r => r.BillingPeriod.Year == year &&
                        r.BillingPeriod.Month == month &&
                        r.ApprovalStatus == ReadingApprovalStatus.AnomalyWarning)
            .OrderBy(r => r.Meter.Customer.Code)
            .ToListAsync(cancellationToken);

        return list.Select(r => new AnomalyReadingDto(
            ReadingId: r.Id,
            MeterId: r.MeterId,
            CustomerCode: r.Meter.Customer.Code,
            CustomerName: r.Meter.Customer.FullName,
            MeterSerialNumber: r.Meter.SerialNumber,
            Year: r.BillingPeriod.Year,
            Month: r.BillingPeriod.Month,
            OldIndex: r.OldIndex,
            NewIndex: r.NewIndex,
            ConsumptionKwh: r.ConsumptionKwh,
            DeviationPercent: r.DeviationPercent,
            AnomalyReason: r.AnomalyReason,
            PhotoUrl: r.PhotoUrl,
            ApprovalStatus: r.ApprovalStatus,
            OpenTicketId: r.InspectionTickets.FirstOrDefault(t => t.Status != InspectionTicketStatus.Approved)?.Id))
            .ToList();
    }

    public async Task<InspectionTicketDto> CreateInspectionTicketAsync(
        CreateInspectionTicketRequest request,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(request.Reason))
        {
            throw new DomainValidationException("Lý do phúc tra không được để trống.", "Reason");
        }

        await using var db = await _contextFactory.CreateDbContextAsync(cancellationToken);
        var reading = await db.MeterReadings
            .Include(r => r.Meter)
                .ThenInclude(m => m.Customer)
            .FirstOrDefaultAsync(r => r.Id == request.MeterReadingId, cancellationToken)
            ?? throw new DomainValidationException("Không tìm thấy bản ghi chỉ số cần phúc tra.");

        var ticket = new InspectionTicket
        {
            MeterReadingId = reading.Id,
            TicketCode = $"PT-{DateTime.UtcNow:yyyyMMddHHmmss}-{reading.Id}",
            Reason = request.Reason.Trim(),
            AssignedTo = string.IsNullOrWhiteSpace(request.AssignedTo) ? "ghidien" : request.AssignedTo.Trim(),
            Status = InspectionTicketStatus.Open,
            CreatedAt = DateTime.UtcNow
        };

        db.InspectionTickets.Add(ticket);
        await db.SaveChangesAsync(cancellationToken);

        return new InspectionTicketDto(
            Id: ticket.Id,
            MeterReadingId: ticket.MeterReadingId,
            TicketCode: ticket.TicketCode,
            CustomerCode: reading.Meter.Customer.Code,
            CustomerName: reading.Meter.Customer.FullName,
            Reason: ticket.Reason,
            AssignedTo: ticket.AssignedTo,
            FieldFindings: ticket.FieldFindings,
            ConfirmedIndex: ticket.ConfirmedIndex,
            EvidencePhotoUrl: ticket.EvidencePhotoUrl,
            Status: ticket.Status,
            CreatedAt: ticket.CreatedAt,
            ResolvedAt: ticket.ResolvedAt,
            ResolvedBy: ticket.ResolvedBy);
    }

    public async Task<MeterReading> ApproveReadingAsync(
        ApproveReadingRequest request,
        CancellationToken cancellationToken = default)
    {
        await using var db = await _contextFactory.CreateDbContextAsync(cancellationToken);

        var reading = await db.MeterReadings
            .Include(r => r.Meter)
            .Include(r => r.InspectionTickets)
            .FirstOrDefaultAsync(r => r.Id == request.ReadingId, cancellationToken)
            ?? throw new DomainValidationException("Không tìm thấy bản ghi chỉ số cần phê duyệt.");

        if (reading.Status == ReadingStatus.Issued)
        {
            throw new DomainValidationException("Chỉ số đã phát hành hóa đơn và khóa sổ.");
        }

        if (request.ConfirmedNewIndex.HasValue)
        {
            var rollover = request.IsRollover ?? reading.IsRollover;
            var recalc = TariffCalculator.CalculateConsumption(
                reading.OldIndex,
                request.ConfirmedNewIndex.Value,
                reading.Meter.DialDigits,
                reading.Meter.Multiplier,
                rollover) + reading.CarryoverKwh;

            reading.NewIndex = request.ConfirmedNewIndex.Value;
            reading.IsRollover = rollover;
            if (reading.NewIndexCd is int cd && reading.NewIndexTd is int td)
            {
                recalc += TariffCalculator.CalculateConsumption(reading.OldIndexCd ?? 0, cd, reading.Meter.DialDigits, reading.Meter.Multiplier, rollover)
                        + TariffCalculator.CalculateConsumption(reading.OldIndexTd ?? 0, td, reading.Meter.DialDigits, reading.Meter.Multiplier, rollover);
            }
            reading.ConsumptionKwh = recalc;
        }

        if (!string.IsNullOrWhiteSpace(request.EvidencePhotoUrl))
        {
            reading.PhotoUrl = request.EvidencePhotoUrl.Trim();
        }

        reading.ApprovalStatus = ReadingApprovalStatus.Approved;
        reading.ApprovedBy = string.IsNullOrWhiteSpace(request.ApprovedBy) ? "nvkd01" : request.ApprovedBy.Trim();
        reading.ApprovedAt = DateTime.UtcNow;
        reading.UpdatedAt = DateTime.UtcNow;

        foreach (var ticket in reading.InspectionTickets.Where(t => t.Status != InspectionTicketStatus.Approved))
        {
            ticket.FieldFindings = string.IsNullOrWhiteSpace(request.FieldFindings)
                ? "Đã kiểm tra thực tế và xác nhận chỉ số."
                : request.FieldFindings.Trim();
            ticket.ConfirmedIndex = reading.NewIndex;
            ticket.EvidencePhotoUrl = reading.PhotoUrl;
            ticket.Status = InspectionTicketStatus.Approved;
            ticket.ResolvedAt = DateTime.UtcNow;
            ticket.ResolvedBy = reading.ApprovedBy;
        }

        await db.SaveChangesAsync(cancellationToken);
        return reading;
    }

    public static (ReadingApprovalStatus Status, decimal? DeviationPercent, string Reason) EvaluateAnomaly(
        int consumptionKwh,
        int? prevConsumptionKwh)
    {
        if (consumptionKwh == 0)
        {
            return (ReadingApprovalStatus.AnomalyWarning, prevConsumptionKwh > 0 ? -100m : 0m,
                "Sản lượng kỳ này bằng 0 kWh (nghi kẹt công tơ hoặc đi vắng) – yêu cầu phúc tra.");
        }

        if (prevConsumptionKwh.HasValue && prevConsumptionKwh.Value > 0)
        {
            var pct = Math.Round((consumptionKwh - prevConsumptionKwh.Value) * 100m / prevConsumptionKwh.Value, 2, MidpointRounding.AwayFromZero);
            if (Math.Abs(pct) >= DefaultAnomalyThresholdPercent)
            {
                var sign = pct >= 0 ? "+" : string.Empty;
                return (ReadingApprovalStatus.AnomalyWarning, pct,
                    $"Sản lượng biến động {sign}{pct:0.##}% (vượt ngưỡng ±30% so với kỳ trước {prevConsumptionKwh.Value:N0} kWh) – yêu cầu phúc tra.");
            }

            return (ReadingApprovalStatus.Approved, pct, string.Empty);
        }

        return (ReadingApprovalStatus.Approved, null, string.Empty);
    }
}
