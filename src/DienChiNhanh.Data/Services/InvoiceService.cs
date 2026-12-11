using DienChiNhanh.Core.Billing;
using DienChiNhanh.Core.Entities;
using DienChiNhanh.Data.Models;
using Microsoft.EntityFrameworkCore;

namespace DienChiNhanh.Data.Services;

/// <summary>
/// Use case xem trước, phát hành hóa đơn (transaction + snapshot) và tra cứu hóa đơn đã chốt.
/// </summary>
public sealed class InvoiceService
{
    private readonly IDbContextFactory<AppDbContext> _contextFactory;

    public InvoiceService(IDbContextFactory<AppDbContext> contextFactory)
    {
        _contextFactory = contextFactory;
    }

    public async Task<InvoicePreviewDto> PreviewByReadingAsync(
        int readingId,
        int? onlyCustomerId = null,
        CancellationToken cancellationToken = default)
    {
        await using var db = await _contextFactory.CreateDbContextAsync(cancellationToken);

        var reading = await db.MeterReadings
            .AsNoTracking()
            .Include(r => r.Meter)
                .ThenInclude(m => m.Customer)
            .Include(r => r.Meter)
                .ThenInclude(m => m.Contract)
                    .ThenInclude(c => c!.Purposes)
                        .ThenInclude(p => p.TariffGroup)
            .Include(r => r.BillingPeriod)
            .FirstOrDefaultAsync(r => r.Id == readingId, cancellationToken)
            ?? throw new DomainValidationException("Không tìm thấy bản ghi chỉ số để xem trước hóa đơn.");

        if (onlyCustomerId.HasValue && reading.Meter.CustomerId != onlyCustomerId.Value)
        {
            throw new DomainValidationException("Bạn chỉ có quyền xem hóa đơn thuộc hộ khách hàng của mình.", "CustomerId");
        }

        if (onlyCustomerId.HasValue)
        {
            throw new DomainValidationException("Hóa đơn kỳ này đang ở trạng thái nháp, chưa phát hành chính thức.", "InvoiceStatus");
        }

        if (reading.ApprovalStatus == ReadingApprovalStatus.AnomalyWarning)
        {
            throw new DomainValidationException(
                "Chỉ số đang ở trạng thái cảnh báo bất thường (±30% / 0 kWh), cần phúc tra và phê duyệt trước khi tính tiền.",
                "ApprovalStatus");
        }

        var customerType = reading.Meter.Customer.CustomerType;
        var (tariff, calculation) = await CalculateForReadingAsync(db, reading, cancellationToken);

        return new InvoicePreviewDto(
            ReadingId: reading.Id,
            MeterId: reading.MeterId,
            PeriodYear: reading.BillingPeriod.Year,
            PeriodMonth: reading.BillingPeriod.Month,
            CustomerCode: reading.Meter.Customer.Code,
            CustomerName: reading.Meter.Customer.FullName,
            CustomerAddress: reading.Meter.Customer.Address,
            MeterSerialNumber: reading.Meter.SerialNumber,
            OldIndex: reading.OldIndex,
            NewIndex: reading.NewIndex,
            ConsumptionKwh: reading.ConsumptionKwh,
            TariffVersionId: tariff.Id,
            TariffEffectiveFrom: tariff.EffectiveFrom,
            TariffSourceLabel: tariff.SourceLabel,
            Calculation: calculation,
            CarryoverKwh: reading.CarryoverKwh,
            CustomerType: customerType);
    }

    public Task<InvoiceDetailDto> IssueAsync(
        int readingId,
        CancellationToken cancellationToken = default) =>
        IssueInternalAsync(readingId, beforeCommitHook: null, cancellationToken);

    public async Task<BatchIssueResultDto> IssueAllDraftsInPeriodAsync(
        int year,
        int month,
        CancellationToken cancellationToken = default)
    {
        PeriodHelper.ValidatePeriod(year, month);
        await using var db = await _contextFactory.CreateDbContextAsync(cancellationToken);

        var draftReadingIds = await db.MeterReadings
            .AsNoTracking()
            .Include(r => r.BillingPeriod)
            .Include(r => r.Meter)
                .ThenInclude(m => m.Customer)
            .Include(r => r.Invoice)
            .Where(r => r.BillingPeriod.Year == year &&
                        r.BillingPeriod.Month == month &&
                        r.Status == ReadingStatus.Draft &&
                        r.Invoice == null)
            .OrderBy(r => r.Meter.Customer.Code)
            .Select(r => r.Id)
            .ToListAsync(cancellationToken);

        var issuedCount = 0;
        var failedCount = 0;
        long totalIssuedVnd = 0;
        var errors = new List<string>();

        foreach (var readingId in draftReadingIds)
        {
            try
            {
                var detail = await IssueAsync(readingId, cancellationToken);
                issuedCount++;
                totalIssuedVnd += detail.TotalVnd;
            }
            catch (DomainValidationException ex)
            {
                failedCount++;
                errors.Add(ex.Message);
            }
        }

        return new BatchIssueResultDto(
            IssuedCount: issuedCount,
            FailedCount: failedCount,
            TotalIssuedVnd: totalIssuedVnd,
            Errors: errors);
    }

    internal async Task<InvoiceDetailDto> IssueInternalAsync(
        int readingId,
        Func<AppDbContext, Task>? beforeCommitHook,
        CancellationToken cancellationToken = default)
    {
        await using var db = await _contextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        try
        {
            var reading = await db.MeterReadings
                .Include(r => r.Meter)
                    .ThenInclude(m => m.Customer)
                .Include(r => r.Meter)
                    .ThenInclude(m => m.Contract)
                        .ThenInclude(c => c!.Purposes)
                            .ThenInclude(p => p.TariffGroup)
                .Include(r => r.BillingPeriod)
                .FirstOrDefaultAsync(r => r.Id == readingId, cancellationToken)
                ?? throw new DomainValidationException("Không tìm thấy bản ghi chỉ số để phát hành hóa đơn.");

            if (reading.Status == ReadingStatus.Issued)
            {
                throw new DomainValidationException("Chỉ số này đã được phát hành hóa đơn trước đó.");
            }

            if (reading.ApprovalStatus == ReadingApprovalStatus.AnomalyWarning)
            {
                throw new DomainValidationException(
                    "Chỉ số đang ở trạng thái cảnh báo bất thường (±30% / 0 kWh), cần phúc tra và phê duyệt trước khi phát hành hóa đơn.",
                    "ApprovalStatus");
            }

            var alreadyExists = await db.Invoices.AnyAsync(
                i => i.InvoiceKind == InvoiceKind.Original &&
                     (i.MeterReadingId == reading.Id ||
                      (i.MeterId == reading.MeterId && i.BillingPeriodId == reading.BillingPeriodId)),
                cancellationToken);

            if (alreadyExists)
            {
                throw new DomainValidationException("Công tơ này đã có hóa đơn trong kỳ đã chọn.");
            }

            var customerType = reading.Meter.Customer.CustomerType;
            var (tariff, calculation) = await CalculateForReadingAsync(db, reading, cancellationToken);
            var issuedAt = DateTime.Now;
            var invoiceNumber = await GenerateNextInvoiceNumberAsync(
                db,
                reading.BillingPeriod.Year,
                reading.BillingPeriod.Month,
                cancellationToken);

            var invoice = new Invoice
            {
                InvoiceNumber = invoiceNumber,
                MeterReadingId = reading.Id,
                MeterId = reading.MeterId,
                ContractId = reading.Meter.ContractId,
                BillingPeriodId = reading.BillingPeriodId,
                TariffVersionId = tariff.Id,
                InvoiceKind = InvoiceKind.Original,
                SeriesSymbol = "1C26TĐL",
                DueDate = DateOnly.FromDateTime(issuedAt.AddDays(15)),
                InvoiceStatus = InvoiceStatus.Unpaid,
                CustomerCodeSnapshot = reading.Meter.Customer.Code,
                CustomerNameSnapshot = reading.Meter.Customer.FullName,
                CustomerAddressSnapshot = reading.Meter.Customer.Address,
                MeterSerialSnapshot = reading.Meter.SerialNumber,
                TariffSourceSnapshot = tariff.SourceLabel,
                CustomerTypeSnapshot = customerType,
                HouseholdCountSnapshot = reading.Meter.Contract?.HouseholdCount ?? 1,
                PeriodYear = reading.BillingPeriod.Year,
                PeriodMonth = reading.BillingPeriod.Month,
                OldIndex = reading.OldIndex,
                NewIndex = reading.NewIndex,
                CarryoverKwh = reading.CarryoverKwh,
                ConsumptionKwh = reading.ConsumptionKwh,
                SubtotalVnd = calculation.SubtotalVnd,
                SurchargeVnd = 0,
                RefundVnd = 0,
                VatBasisPoints = calculation.VatBasisPoints,
                VatAmountVnd = calculation.VatAmountVnd,
                TotalVnd = calculation.TotalVnd,
                IssuedAt = issuedAt,
                Lines = calculation.Lines.Select(line => new InvoiceLine
                {
                    TierOrder = line.TierOrder,
                    TierDescription = line.TierDescription,
                    FromKwh = line.FromKwh,
                    ToKwh = line.ToKwh,
                    Kwh = line.Kwh,
                    UnitPriceVnd = line.UnitPriceVnd,
                    UnitPriceDecimal = line.UnitPriceVnd,
                    LineAmountVnd = line.LineAmountVnd
                }).ToList()
            };

            db.Invoices.Add(invoice);
            reading.Status = ReadingStatus.Issued;
            reading.IssuedAt = issuedAt;
            reading.UpdatedAt = DateTime.UtcNow;

            await db.SaveChangesAsync(cancellationToken);

            if (beforeCommitHook is not null)
            {
                await beforeCommitHook(db);
            }

            await transaction.CommitAsync(cancellationToken);
            return MapDetail(invoice, payment: null);
        }
        catch (DomainValidationException)
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }
        catch (DbUpdateException)
        {
            await transaction.RollbackAsync(cancellationToken);
            throw new DomainValidationException(
                "Không thể phát hành hóa đơn do trùng bản ghi hoặc ràng buộc dữ liệu. Giao dịch đã được hoàn tác.");
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }
    }

    public async Task<IReadOnlyList<InvoiceListItemDto>> GetItemsByPeriodAsync(
        int year,
        int month,
        string? searchText = null,
        InvoiceListFilter filter = InvoiceListFilter.All,
        int? onlyCustomerId = null,
        CancellationToken cancellationToken = default)
    {
        PeriodHelper.ValidatePeriod(year, month);
        await using var db = await _contextFactory.CreateDbContextAsync(cancellationToken);

        var period = await db.BillingPeriods
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.Year == year && p.Month == month, cancellationToken);

        if (period is null)
        {
            return Array.Empty<InvoiceListItemDto>();
        }

        var readingsQuery = db.MeterReadings
            .AsNoTracking()
            .Include(r => r.Meter)
                .ThenInclude(m => m.Customer)
            .Include(r => r.Invoice)
                .ThenInclude(i => i!.Payment)
            .Where(r => r.BillingPeriodId == period.Id);

        if (onlyCustomerId.HasValue)
        {
            readingsQuery = readingsQuery.Where(r => r.Meter.CustomerId == onlyCustomerId.Value);
        }

        var readings = await readingsQuery
            .OrderBy(r => r.Meter.Customer.Code)
            .ToListAsync(cancellationToken);

        var term = string.IsNullOrWhiteSpace(searchText)
            ? null
            : searchText.Trim().ToLowerInvariant();

        var items = new List<InvoiceListItemDto>();
        foreach (var r in readings)
        {
            var inv = r.Invoice;
            if (onlyCustomerId.HasValue &&
                (inv is null ||
                 inv.InvoiceStatus == InvoiceStatus.Draft ||
                 inv.InvoiceStatus == InvoiceStatus.PendingTaxCode ||
                 inv.InvoiceStatus == InvoiceStatus.Adjusted))
            {
                continue;
            }

            var code = inv?.CustomerCodeSnapshot ?? r.Meter.Customer.Code;
            var name = inv?.CustomerNameSnapshot ?? r.Meter.Customer.FullName;
            var serial = inv?.MeterSerialSnapshot ?? r.Meter.SerialNumber;
            var customerType = inv?.CustomerTypeSnapshot ?? r.Meter.Customer.CustomerType;

            if (term is not null &&
                !code.ToLowerInvariant().Contains(term) &&
                !name.ToLowerInvariant().Contains(term) &&
                !serial.ToLowerInvariant().Contains(term) &&
                !(inv?.InvoiceNumber.ToLowerInvariant().Contains(term) ?? false))
            {
                continue;
            }

            var isPaid = inv?.Payment is not null;
            var isDraftInvoice = inv is null || inv.InvoiceStatus == InvoiceStatus.Draft;

            var matchesFilter = filter switch
            {
                InvoiceListFilter.DraftOnly => isDraftInvoice,
                InvoiceListFilter.UnpaidOnly => !isDraftInvoice && !isPaid,
                InvoiceListFilter.PaidOnly => !isDraftInvoice && isPaid,
                _ => true
            };

            if (!matchesFilter)
            {
                continue;
            }

            items.Add(new InvoiceListItemDto(
                InvoiceId: inv?.Id,
                ReadingId: r.Id,
                MeterId: r.MeterId,
                InvoiceNumber: inv?.InvoiceNumber,
                PeriodYear: year,
                PeriodMonth: month,
                CustomerCode: code,
                CustomerName: name,
                MeterSerialNumber: serial,
                OldIndex: inv?.OldIndex ?? r.OldIndex,
                NewIndex: inv?.NewIndex ?? r.NewIndex,
                ConsumptionKwh: inv?.ConsumptionKwh ?? r.ConsumptionKwh,
                TotalVnd: inv?.TotalVnd,
                ReadingStatus: r.Status,
                IsPaid: isPaid,
                IssuedAt: inv?.IssuedAt,
                PaidAt: inv?.Payment?.PaidAt,
                CustomerType: customerType));
        }

        return items;
    }

    public async Task<InvoiceDetailDto?> GetDetailAsync(
        int invoiceId,
        int? onlyCustomerId = null,
        CancellationToken cancellationToken = default)
    {
        await using var db = await _contextFactory.CreateDbContextAsync(cancellationToken);

        var invoice = await db.Invoices
            .AsNoTracking()
            .Include(i => i.Meter)
            .Include(i => i.Lines.OrderBy(l => l.TierOrder))
            .Include(i => i.Payment)
            .FirstOrDefaultAsync(i => i.Id == invoiceId, cancellationToken);

        if (invoice is null)
        {
            return null;
        }

        if (onlyCustomerId.HasValue && invoice.Meter.CustomerId != onlyCustomerId.Value)
        {
            throw new DomainValidationException("Bạn chỉ có quyền xem hóa đơn thuộc hộ khách hàng của mình.", "CustomerId");
        }

        if (onlyCustomerId.HasValue &&
            (invoice.InvoiceStatus == InvoiceStatus.Draft || invoice.InvoiceStatus == InvoiceStatus.PendingTaxCode))
        {
            return null;
        }

        return MapDetail(invoice, invoice.Payment);
    }

    public async Task<IReadOnlyList<PaidInvoiceHistoryItemDto>> GetPaidHistoryAsync(
        int? onlyCustomerId = null,
        string? searchText = null,
        CancellationToken cancellationToken = default)
    {
        await using var db = await _contextFactory.CreateDbContextAsync(cancellationToken);

        var query = db.Invoices
            .AsNoTracking()
            .Include(i => i.Meter)
            .Include(i => i.Payment)
            .Where(i =>
                i.Payment != null &&
                i.InvoiceStatus != InvoiceStatus.Draft &&
                i.InvoiceStatus != InvoiceStatus.PendingTaxCode &&
                i.InvoiceStatus != InvoiceStatus.Adjusted);

        if (onlyCustomerId.HasValue)
        {
            query = query.Where(i => i.Meter.CustomerId == onlyCustomerId.Value);
        }

        var rows = await query
            .OrderByDescending(i => i.Payment!.PaidAt)
            .ThenByDescending(i => i.PeriodYear)
            .ThenByDescending(i => i.PeriodMonth)
            .ToListAsync(cancellationToken);

        var term = string.IsNullOrWhiteSpace(searchText) ? null : searchText.Trim().ToLowerInvariant();
        var result = new List<PaidInvoiceHistoryItemDto>(rows.Count);
        foreach (var inv in rows)
        {
            var pay = inv.Payment!;
            if (term is not null)
            {
                var periodLabel = $"{inv.PeriodMonth:00}/{inv.PeriodYear:0000}";
                var matches =
                    inv.InvoiceNumber.ToLowerInvariant().Contains(term) ||
                    inv.CustomerCodeSnapshot.ToLowerInvariant().Contains(term) ||
                    inv.CustomerNameSnapshot.ToLowerInvariant().Contains(term) ||
                    inv.MeterSerialSnapshot.ToLowerInvariant().Contains(term) ||
                    periodLabel.Contains(term) ||
                    (!string.IsNullOrWhiteSpace(pay.BankReferenceCode) &&
                     pay.BankReferenceCode.ToLowerInvariant().Contains(term));
                if (!matches)
                {
                    continue;
                }
            }

            result.Add(new PaidInvoiceHistoryItemDto(
                InvoiceId: inv.Id,
                InvoiceNumber: inv.InvoiceNumber,
                PeriodYear: inv.PeriodYear,
                PeriodMonth: inv.PeriodMonth,
                CustomerCode: inv.CustomerCodeSnapshot,
                CustomerName: inv.CustomerNameSnapshot,
                CustomerAddress: inv.CustomerAddressSnapshot,
                MeterSerialNumber: inv.MeterSerialSnapshot,
                OldIndex: inv.OldIndex,
                NewIndex: inv.NewIndex,
                ConsumptionKwh: inv.ConsumptionKwh,
                SubtotalVnd: inv.SubtotalVnd,
                VatAmountVnd: inv.VatAmountVnd,
                TotalVnd: inv.TotalVnd,
                PaidAmountVnd: pay.AmountVnd,
                IssuedAt: inv.IssuedAt,
                PaidAt: pay.PaidAt,
                PaymentMethod: pay.PaymentMethod,
                BankReferenceCode: pay.BankReferenceCode,
                PaymentNote: pay.Note));
        }

        return result;
    }

    private static async Task<(TariffVersion Tariff, BillingCalculationResult Calculation)> CalculateForReadingAsync(
        AppDbContext db,
        MeterReading reading,
        CancellationToken cancellationToken)
    {
        var year = reading.BillingPeriod.Year;
        var month = reading.BillingPeriod.Month;
        var customerType = reading.Meter.Customer.CustomerType;
        var tariff = await FindApplicableTariffAsync(db, year, month, customerType, cancellationToken);

        var contract = reading.Meter.Contract;
        var householdCount = Math.Max(1, contract?.HouseholdCount ?? 1);
        var voltage = contract?.VoltageLevel ?? VoltageLevel.Low;
        var purposes = contract?.Purposes.Where(p => p.TariffGroup is not null).ToList() ?? [];
        var vatPercent = tariff.VatBasisPoints / 100m;

        if (purposes.Count == 0)
        {
            if (customerType == CustomerType.Household)
            {
                var rules = BuildTierRules(tariff, groupId: null, fallbackCode: "SH");
                var res = TariffCalculator.CalculateResidentialTiered(
                    reading.ConsumptionKwh,
                    rules,
                    householdCount,
                    dayRatio: 1.0m,
                    vatPercent: vatPercent);
                return (tariff, res);
            }

            return (tariff, TariffCalculator.Calculate(reading.ConsumptionKwh, ToTariffSpec(tariff, customerType)));
        }

        // Tương thích ngược: biểu giá Kinh doanh bậc thang tự tạo qua TariffService.SaveAsync
        if (purposes.Count == 1 &&
            customerType == CustomerType.Business &&
            tariff.CustomerType == CustomerType.Business)
        {
            var singleGroupId = purposes[0].TariffGroupId;
            var matchedTiers = tariff.Tiers
                .Where(t => t.TariffGroupId is null || t.TariffGroupId == singleGroupId)
                .ToList();
            if (matchedTiers.Count > 1 && matchedTiers.All(t => t.TimeSlot == TariffTimeSlot.TieredOrFlat))
            {
                return (tariff, TariffCalculator.Calculate(reading.ConsumptionKwh, ToTariffSpec(tariff, customerType)));
            }
        }

        var periodStart = PeriodHelper.GetPeriodStartDate(year, month);
        var allApplicableTariffs = await db.TariffVersions
            .AsNoTracking()
            .Include(v => v.Tiers)
                .ThenInclude(t => t.TariffGroup)
            .Where(v => v.EffectiveFrom <= periodStart)
            .OrderByDescending(v => v.EffectiveFrom)
            .ThenByDescending(v => v.Id)
            .ToListAsync(cancellationToken);

        var allocations = new List<PurposeTariffAllocation>(purposes.Count);
        foreach (var p in purposes)
        {
            var grp = p.TariffGroup;
            var groupTiers = tariff.Tiers.Where(t => t.TariffGroupId == p.TariffGroupId).ToList();
            var effectiveDecision = tariff.DecisionNumber;

            if (groupTiers.Count == 0)
            {
                var fallbackVersion = allApplicableTariffs.FirstOrDefault(v => v.Tiers.Any(t => t.TariffGroupId == p.TariffGroupId));
                if (fallbackVersion is not null)
                {
                    groupTiers = fallbackVersion.Tiers.Where(t => t.TariffGroupId == p.TariffGroupId).ToList();
                    if (!string.IsNullOrWhiteSpace(fallbackVersion.DecisionNumber))
                    {
                        effectiveDecision = fallbackVersion.DecisionNumber;
                    }
                }
            }

            if (groupTiers.Count == 0)
            {
                groupTiers = tariff.Tiers.ToList();
            }

            if (grp.PricingMode == TariffPricingMode.Tiered)
            {
                var prevUpper = 0;
                var ruleList = new List<TierRuleSpec>();
                foreach (var t in groupTiers.OrderBy(x => x.TierOrder))
                {
                    int? quota = t.UpperBoundKwh.HasValue ? t.UpperBoundKwh.Value - prevUpper : null;
                    var desc = string.IsNullOrWhiteSpace(effectiveDecision)
                        ? $"Bậc {t.TierOrder}"
                        : $"Bậc {t.TierOrder} ({effectiveDecision})";
                    ruleList.Add(new TierRuleSpec(
                        t.TierOrder,
                        quota,
                        t.UnitPriceDecimal > 0 ? t.UnitPriceDecimal : t.UnitPriceVnd,
                        desc));
                    if (t.UpperBoundKwh.HasValue)
                    {
                        prevUpper = t.UpperBoundKwh.Value;
                    }
                }

                allocations.Add(new PurposeTariffAllocation(
                    grp.Code, grp.Name, TariffPricingMode.Tiered, p.Percentage, Tiers: ruleList));
            }
            else if (grp.PricingMode == TariffPricingMode.ThreeTimeSlot)
            {
                var byVoltage = groupTiers.Where(t => t.VoltageLevel == voltage).ToList();
                if (byVoltage.Count == 0) byVoltage = groupTiers;

                decimal GetPrice(TariffTimeSlot slot)
                {
                    var found = byVoltage.FirstOrDefault(t => t.TimeSlot == slot) ?? byVoltage.FirstOrDefault();
                    return found is null ? 0m : (found.UnitPriceDecimal > 0 ? found.UnitPriceDecimal : found.UnitPriceVnd);
                }

                ThreeTimeSlotUsage? usage = null;
                if (reading.NewIndexCd.HasValue && reading.NewIndexTd.HasValue)
                {
                    var dialDigits = reading.Meter.DialDigits;
                    var multiplier = reading.Meter.Multiplier;
                    var bt = TariffCalculator.CalculateConsumption(
                        reading.OldIndex, reading.NewIndex, dialDigits, multiplier, reading.IsRollover);
                    var cd = TariffCalculator.CalculateConsumption(
                        reading.OldIndexCd ?? 0, reading.NewIndexCd.Value, dialDigits, multiplier, reading.IsRollover);
                    var td = TariffCalculator.CalculateConsumption(
                        reading.OldIndexTd ?? 0, reading.NewIndexTd.Value, dialDigits, multiplier, reading.IsRollover);
                    usage = new ThreeTimeSlotUsage(bt, td, cd);
                }

                allocations.Add(new PurposeTariffAllocation(
                    grp.Code,
                    grp.Name,
                    TariffPricingMode.ThreeTimeSlot,
                    p.Percentage,
                    NormalPrice: GetPrice(TariffTimeSlot.Normal),
                    OffPeakPrice: GetPrice(TariffTimeSlot.OffPeak),
                    PeakPrice: GetPrice(TariffTimeSlot.Peak),
                    TimeSlotUsage: usage));
            }
            else
            {
                var flat = groupTiers.FirstOrDefault();
                var price = flat is null ? 0m : (flat.UnitPriceDecimal > 0 ? flat.UnitPriceDecimal : flat.UnitPriceVnd);
                allocations.Add(new PurposeTariffAllocation(
                    grp.Code, grp.Name, TariffPricingMode.Flat, p.Percentage, FlatPrice: price));
            }
        }

        var periodEnd = reading.BillingPeriod.ToDate ?? periodStart.AddMonths(1).AddDays(-1);
        var advanced = TariffCalculator.CalculateAdvanced(new AdvancedBillingRequest(
            MeterSegments: [new MeterReadingSegment(0, reading.ConsumptionKwh)],
            TariffSegments:
            [
                new TariffPeriodSegment(
                    DecisionNumber: string.IsNullOrWhiteSpace(tariff.DecisionNumber) ? tariff.SourceLabel : tariff.DecisionNumber,
                    FromDate: periodStart,
                    ToDate: periodEnd,
                    StandardMonthDays: DateTime.DaysInMonth(year, month),
                    VatPercent: vatPercent,
                    Allocations: allocations)
            ],
            HouseholdCount: householdCount));

        return (tariff, advanced);
    }

    private static List<TierRuleSpec> BuildTierRules(TariffVersion tariff, int? groupId, string fallbackCode)
    {
        var tiers = tariff.Tiers.AsEnumerable();
        if (tiers.Any(t => t.TariffGroup is not null))
        {
            tiers = groupId.HasValue
                ? tiers.Where(t => t.TariffGroupId == groupId.Value)
                : tiers.Where(t => t.TariffGroup is null || t.TariffGroup.Code == fallbackCode);
        }

        var prevUpper = 0;
        var rules = new List<TierRuleSpec>();
        foreach (var t in tiers.OrderBy(x => x.TierOrder))
        {
            int? quota = t.UpperBoundKwh.HasValue ? t.UpperBoundKwh.Value - prevUpper : null;
            var desc = string.IsNullOrWhiteSpace(tariff.DecisionNumber)
                ? $"Bậc {t.TierOrder}"
                : $"Bậc {t.TierOrder} ({tariff.DecisionNumber})";
            rules.Add(new TierRuleSpec(
                t.TierOrder,
                quota,
                t.UnitPriceDecimal > 0 ? t.UnitPriceDecimal : t.UnitPriceVnd,
                desc));
            if (t.UpperBoundKwh.HasValue)
            {
                prevUpper = t.UpperBoundKwh.Value;
            }
        }

        return rules;
    }

    private static async Task<TariffVersion> FindApplicableTariffAsync(
        AppDbContext db,
        int year,
        int month,
        CustomerType customerType,
        CancellationToken cancellationToken)
    {
        var periodStart = PeriodHelper.GetPeriodStartDate(year, month);

        var candidates = await db.TariffVersions
            .AsNoTracking()
            .Include(v => v.Tiers)
                .ThenInclude(t => t.TariffGroup)
            .Where(v => v.EffectiveFrom <= periodStart)
            .OrderByDescending(v => v.EffectiveFrom)
            .ToListAsync(cancellationToken);

        var exact = candidates.FirstOrDefault(v => v.CustomerType == customerType);
        if (exact is not null)
        {
            return exact;
        }

        if (customerType == CustomerType.Business)
        {
            var fallbackWithBizGroup = candidates.FirstOrDefault(v =>
                v.Tiers.Any(t => t.TariffGroup is not null && t.TariffGroup.Code == "KD_KHAC"));
            if (fallbackWithBizGroup is not null)
            {
                return fallbackWithBizGroup;
            }
        }

        var groupLabel = customerType == CustomerType.Business ? "Kinh doanh" : "Sinh hoạt";
        throw new DomainValidationException(
            $"Chưa có biểu giá nhóm {groupLabel} hiệu lực cho kỳ {PeriodHelper.FormatPeriod(year, month)}. Chỉ số được giữ ở trạng thái nháp.",
            "Tariff");
    }

    private static TariffSpec ToTariffSpec(TariffVersion tariff, CustomerType customerType)
    {
        var tiers = tariff.Tiers.AsEnumerable();
        if (tiers.Any(t => t.TariffGroup is not null))
        {
            if (customerType == CustomerType.Household)
            {
                tiers = tiers.Where(t => t.TariffGroup is null || t.TariffGroup.Code == "SH");
            }
            else if (tariff.CustomerType == CustomerType.Business)
            {
                tiers = tiers.Where(t => t.TariffGroup is null || t.TariffGroup.LegacyCustomerType == CustomerType.Business);
            }
            else
            {
                tiers = tiers.Where(t =>
                    t.TariffGroup is not null &&
                    t.TariffGroup.Code == "KD_KHAC" &&
                    t.TimeSlot == TariffTimeSlot.Normal);
            }
        }

        var mapped = tiers
            .OrderBy(t => t.TierOrder)
            .Select((t, idx) => new TariffTierSpec(
                tariff.CustomerType != customerType ? idx + 1 : t.TierOrder,
                t.UpperBoundKwh,
                t.UnitPriceVnd))
            .ToList();

        return new TariffSpec(tariff.VatBasisPoints, mapped);
    }

    private static async Task<string> GenerateNextInvoiceNumberAsync(
        AppDbContext db,
        int year,
        int month,
        CancellationToken cancellationToken)
    {
        var prefix = $"HD-{year:0000}{month:00}-";
        var existingNumbers = await db.Invoices
            .AsNoTracking()
            .Where(i => i.InvoiceNumber.StartsWith(prefix))
            .Select(i => i.InvoiceNumber)
            .ToListAsync(cancellationToken);

        var maxSeq = 0;
        foreach (var number in existingNumbers)
        {
            var suffix = number[prefix.Length..];
            if (int.TryParse(suffix, out var seq) && seq > maxSeq)
            {
                maxSeq = seq;
            }
        }

        return $"{prefix}{maxSeq + 1:0000}";
    }

    private static InvoiceDetailDto MapDetail(Invoice invoice, Payment? payment) =>
        new(
            InvoiceId: invoice.Id,
            InvoiceNumber: invoice.InvoiceNumber,
            MeterReadingId: invoice.MeterReadingId,
            MeterId: invoice.MeterId,
            PeriodYear: invoice.PeriodYear,
            PeriodMonth: invoice.PeriodMonth,
            CustomerCodeSnapshot: invoice.CustomerCodeSnapshot,
            CustomerNameSnapshot: invoice.CustomerNameSnapshot,
            CustomerAddressSnapshot: invoice.CustomerAddressSnapshot,
            MeterSerialSnapshot: invoice.MeterSerialSnapshot,
            TariffSourceSnapshot: invoice.TariffSourceSnapshot,
            OldIndex: invoice.OldIndex,
            NewIndex: invoice.NewIndex,
            ConsumptionKwh: invoice.ConsumptionKwh,
            SubtotalVnd: invoice.SubtotalVnd,
            VatBasisPoints: invoice.VatBasisPoints,
            VatAmountVnd: invoice.VatAmountVnd,
            TotalVnd: invoice.TotalVnd,
            IssuedAt: invoice.IssuedAt,
            IsPaid: payment is not null,
            PaidAt: payment?.PaidAt,
            PaidAmountVnd: payment?.AmountVnd,
            Lines: invoice.Lines
                .OrderBy(l => l.TierOrder)
                .Select(l => new InvoiceLineDetailDto(
                    l.TierOrder,
                    l.TierDescription,
                    l.FromKwh,
                    l.ToKwh,
                    l.Kwh,
                    l.UnitPriceVnd,
                    l.LineAmountVnd))
                .ToList(),
            CarryoverKwh: invoice.CarryoverKwh,
            CustomerTypeSnapshot: invoice.CustomerTypeSnapshot,
            PaymentMethod: payment?.PaymentMethod,
            PaymentNote: payment?.Note,
            InvoiceSeries: string.IsNullOrWhiteSpace(invoice.SeriesSymbol) ? "1C26TĐL" : invoice.SeriesSymbol,
            TaxAuthorityCode: invoice.TaxAuthorityCode,
            DueDate: invoice.DueDate,
            InvoiceStatus: invoice.InvoiceStatus,
            SignedAt: invoice.SignedAt,
            BankReferenceCode: payment?.BankReferenceCode);
}
