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
        var (tariff, calculation) = (await PeriodBilling.LoadAsync(db, reading.BillingPeriod, cancellationToken)).Calculate(reading);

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
            var (tariff, calculation) = (await PeriodBilling.LoadAsync(db, reading.BillingPeriod, cancellationToken)).Calculate(reading);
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
        var invoiceQuery = db.Invoices.AsNoTracking().Include(i => i.Payment)
            .Where(i => i.BillingPeriodId == period.Id && i.InvoiceStatus != InvoiceStatus.Adjusted);
        if (onlyCustomerId.HasValue)
            invoiceQuery = invoiceQuery.Where(i => i.Meter.CustomerId == onlyCustomerId.Value);
        var byReading = (await invoiceQuery.ToListAsync(cancellationToken)).ToLookup(i => i.MeterReadingId);
        foreach (var r in readings)
        foreach (var inv in byReading[r.Id].DefaultIfEmpty())
        {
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
            var isDraftInvoice = inv is null || inv.InvoiceStatus is InvoiceStatus.Draft or InvoiceStatus.PendingTaxCode;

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
            (invoice.InvoiceStatus is InvoiceStatus.Draft or InvoiceStatus.PendingTaxCode or InvoiceStatus.Adjusted))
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

    internal static InvoiceDetailDto MapDetail(Invoice invoice, Payment? payment) =>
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
