using DienChiNhanh.Core.Billing;
using DienChiNhanh.Core.Entities;
using DienChiNhanh.Data.Models;
using Microsoft.EntityFrameworkCore;

namespace DienChiNhanh.Data.Services;

/// <summary>
/// Use case Cổng khách hàng (tra cứu 6-12 tháng, ước tính 5 bậc QĐ 2892, đăng ký cấp điện/khiếu nại),
/// thông báo đa kênh và báo cáo thuế GTGT + tuổi nợ quá hạn.
/// </summary>
public sealed class CustomerPortalService
{
    private readonly IDbContextFactory<AppDbContext> _contextFactory;

    public CustomerPortalService(IDbContextFactory<AppDbContext> contextFactory)
    {
        _contextFactory = contextFactory;
    }

    public async Task<CustomerPortalOverviewDto?> GetOverviewAsync(
        string customerCode,
        CancellationToken cancellationToken = default, int? onlyCustomerId = null)
    {
        var code = (customerCode ?? string.Empty).Trim().ToUpperInvariant();
        if (string.IsNullOrWhiteSpace(code))
        {
            throw new DomainValidationException("Vui lòng nhập mã khách hàng.", "customerCode");
        }

        await using var db = await _contextFactory.CreateDbContextAsync(cancellationToken);
        var customer = await db.Customers
            .AsNoTracking()
            .Include(c => c.Contracts)
            .FirstOrDefaultAsync(c => c.Code.ToUpper() == code && (!onlyCustomerId.HasValue || c.Id == onlyCustomerId), cancellationToken);

        if (customer is null)
        {
            return null;
        }

        var invoices = await db.Invoices
            .AsNoTracking()
            .Include(i => i.Lines)
            .Include(i => i.Payment)
            .Where(i => i.Meter.CustomerId == customer.Id &&
                        i.InvoiceStatus != InvoiceStatus.Draft &&
                        i.InvoiceStatus != InvoiceStatus.PendingTaxCode &&
                        i.InvoiceStatus != InvoiceStatus.Adjusted)
            .OrderByDescending(i => i.PeriodYear)
            .ThenByDescending(i => i.PeriodMonth)
            .ThenByDescending(i => i.IssuedAt)
            .Take(12)
            .ToListAsync(cancellationToken);

        InvoiceDetailDto? latestDetail = null;
        if (invoices.Count > 0)
        {
            var latest = invoices[0];
            latestDetail = new InvoiceDetailDto(
                InvoiceId: latest.Id,
                InvoiceNumber: latest.InvoiceNumber,
                MeterReadingId: latest.MeterReadingId,
                MeterId: latest.MeterId,
                PeriodYear: latest.PeriodYear,
                PeriodMonth: latest.PeriodMonth,
                CustomerCodeSnapshot: latest.CustomerCodeSnapshot,
                CustomerNameSnapshot: latest.CustomerNameSnapshot,
                CustomerAddressSnapshot: latest.CustomerAddressSnapshot,
                MeterSerialSnapshot: latest.MeterSerialSnapshot,
                TariffSourceSnapshot: latest.TariffSourceSnapshot,
                OldIndex: latest.OldIndex,
                NewIndex: latest.NewIndex,
                ConsumptionKwh: latest.ConsumptionKwh,
                SubtotalVnd: latest.SubtotalVnd,
                VatBasisPoints: latest.VatBasisPoints,
                VatAmountVnd: latest.VatAmountVnd,
                TotalVnd: latest.TotalVnd,
                IssuedAt: latest.IssuedAt,
                IsPaid: latest.Payment is not null || latest.InvoiceStatus == InvoiceStatus.Paid,
                PaidAt: latest.Payment?.PaidAt,
                PaidAmountVnd: latest.Payment?.AmountVnd,
                Lines: latest.Lines.OrderBy(l => l.TierOrder).Select(l => new InvoiceLineDetailDto(
                    l.TierOrder, l.TierDescription, l.FromKwh, l.ToKwh, l.Kwh, l.UnitPriceVnd, l.LineAmountVnd)).ToList(),
                CarryoverKwh: latest.CarryoverKwh,
                CustomerTypeSnapshot: latest.CustomerTypeSnapshot,
                PaymentMethod: latest.Payment?.PaymentMethod,
                PaymentNote: latest.Payment?.Note,
                InvoiceSeries: string.IsNullOrWhiteSpace(latest.SeriesSymbol) ? "1C26TĐL" : latest.SeriesSymbol,
                TaxAuthorityCode: latest.TaxAuthorityCode,
                DueDate: latest.DueDate,
                InvoiceStatus: latest.InvoiceStatus,
                SignedAt: latest.SignedAt);
        }

        var history = invoices
            .OrderBy(i => i.PeriodYear)
            .ThenBy(i => i.PeriodMonth)
            .Select(i => new PortalMonthlyConsumptionDto(
                i.PeriodYear,
                i.PeriodMonth,
                PeriodHelper.FormatPeriod(i.PeriodYear, i.PeriodMonth),
                i.ConsumptionKwh,
                i.TotalVnd,
                i.Payment is not null || i.InvoiceStatus == InvoiceStatus.Paid))
            .ToList();

        var requests = await db.CustomerRequests
            .AsNoTracking()
            .Where(r => r.CustomerId == customer.Id)
            .OrderByDescending(r => r.CreatedAt)
            .Take(20)
            .Select(r => new CustomerRequestDto(
                r.Id, r.CustomerId, r.RequestCode, r.RequestType, r.ApplicantName, r.Phone,
                r.Address, r.Description, r.Status, r.ResponseNote, r.CreatedAt, r.ResolvedAt))
            .ToListAsync(cancellationToken);

        var householdCount = customer.Contracts.FirstOrDefault()?.HouseholdCount ?? 1;

        return new CustomerPortalOverviewDto(
            CustomerCode: customer.Code,
            CustomerName: customer.FullName,
            Address: customer.Address,
            Phone: customer.Phone,
            Email: customer.Email,
            HouseholdCount: householdCount,
            LatestInvoice: latestDetail,
            History: history,
            Requests: requests);
    }

    public async Task<BillingCalculationResult> EstimateBillAsync(
        int kwh,
        int householdCount = 1,
        CancellationToken cancellationToken = default)
    {
        if (kwh < 0)
        {
            throw new DomainValidationException("Sản lượng ước tính không được âm.", "kwh");
        }

        await using var db = await _contextFactory.CreateDbContextAsync(cancellationToken);
        var today = DateOnly.FromDateTime(DateTime.Today);
        var activeResidential = await db.TariffVersions
            .AsNoTracking()
            .Include(v => v.Tiers)
                .ThenInclude(t => t.TariffGroup)
            .Where(v => v.CustomerType == CustomerType.Household && v.EffectiveFrom <= today && (v.EffectiveTo == null || v.EffectiveTo >= today))
            .OrderByDescending(v => v.IsActive)
            .ThenByDescending(v => v.EffectiveFrom)
            .FirstOrDefaultAsync(cancellationToken);

        IReadOnlyList<TierRuleSpec> tiers;
        decimal vatPct = 8.0m;

        if (activeResidential is not null)
        {
            vatPct = activeResidential.VatBasisPoints / 100m;
            var prev = 0;
            var list = new List<TierRuleSpec>();
            foreach (var t in activeResidential.Tiers
                         .Where(x => x.TariffGroup is null || x.TariffGroup.Code == "SH")
                         .OrderBy(x => x.TierOrder))
            {
                int? quota = t.UpperBoundKwh.HasValue ? t.UpperBoundKwh.Value - prev : null;
                list.Add(new TierRuleSpec(
                    t.TierOrder,
                    quota,
                    t.UnitPriceDecimal > 0 ? t.UnitPriceDecimal : t.UnitPriceVnd,
                    $"Bậc {t.TierOrder} ({activeResidential.DecisionNumber})"));
                if (t.UpperBoundKwh.HasValue) prev = t.UpperBoundKwh.Value;
            }
            tiers = list;
        }
        else
        {
            tiers =
            [
                new(1, 100, 1901m, "Bậc 1: 0–100 kWh"),
                new(2, 100, 2289m, "Bậc 2: 101–200 kWh"),
                new(3, 200, 2894m, "Bậc 3: 201–400 kWh"),
                new(4, 300, 3456m, "Bậc 4: 401–700 kWh"),
                new(5, null, 3844m, "Bậc 5: Từ 701 kWh trở lên")
            ];
        }

        return TariffCalculator.CalculateResidentialTiered(kwh, tiers, Math.Max(1, householdCount), 1.0m, vatPct);
    }

    public async Task<CustomerRequestDto> SubmitRequestAsync(
        SubmitCustomerRequestDto request,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(request.ApplicantName))
        {
            throw new DomainValidationException("Họ tên người gửi không được để trống.", "ApplicantName");
        }

        if (string.IsNullOrWhiteSpace(request.Description))
        {
            throw new DomainValidationException("Nội dung yêu cầu/khiếu nại không được để trống.", "Description");
        }

        var phone = (request.Phone ?? string.Empty).Trim();
        if (phone.Length > 0 && (phone.Length > 10 || !phone.All(char.IsAsciiDigit)))
        {
            throw new DomainValidationException(
                "Số điện thoại chỉ được nhập chữ số và tối đa 10 chữ số.",
                "Phone");
        }

        await using var db = await _contextFactory.CreateDbContextAsync(cancellationToken);
        int? customerId = null;
        if (!string.IsNullOrWhiteSpace(request.CustomerCode))
        {
            var code = request.CustomerCode.Trim().ToUpperInvariant();
            customerId = await db.Customers
                .Where(c => c.Code.ToUpper() == code)
                .Select(c => (int?)c.Id)
                .FirstOrDefaultAsync(cancellationToken);
        }

        var entity = new CustomerRequest
        {
            CustomerId = customerId,
            RequestCode = $"YC-{DateTime.UtcNow:yyyyMMddHHmmssfff}",
            RequestType = request.RequestType,
            ApplicantName = request.ApplicantName.Trim(),
            Phone = phone,
            Address = (request.Address ?? string.Empty).Trim(),
            Description = request.Description.Trim(),
            Status = CustomerRequestStatus.Open,
            CreatedAt = DateTime.UtcNow
        };

        db.CustomerRequests.Add(entity);
        await db.SaveChangesAsync(cancellationToken);

        return new CustomerRequestDto(
            entity.Id, entity.CustomerId, entity.RequestCode, entity.RequestType, entity.ApplicantName,
            entity.Phone, entity.Address, entity.Description, entity.Status, entity.ResponseNote,
            entity.CreatedAt, entity.ResolvedAt);
    }

    public async Task<IReadOnlyList<CustomerRequestDto>> GetRequestsAsync(
        CustomerRequestStatus? status = null,
        CancellationToken cancellationToken = default)
    {
        await using var db = await _contextFactory.CreateDbContextAsync(cancellationToken);
        var query = db.CustomerRequests.AsNoTracking().AsQueryable();
        if (status.HasValue)
        {
            query = query.Where(r => r.Status == status.Value);
        }

        var rows = await query.OrderByDescending(r => r.CreatedAt).Take(200).ToListAsync(cancellationToken);
        return rows.Select(r => new CustomerRequestDto(
            r.Id, r.CustomerId, r.RequestCode, r.RequestType, r.ApplicantName,
            r.Phone, r.Address, r.Description, r.Status, r.ResponseNote,
            r.CreatedAt, r.ResolvedAt)).ToList();
    }

    public async Task<CustomerRequestDto> ResolveRequestAsync(
        int requestId,
        string responseNote,
        CancellationToken cancellationToken = default)
    {
        await using var db = await _contextFactory.CreateDbContextAsync(cancellationToken);
        var entity = await db.CustomerRequests.FirstOrDefaultAsync(r => r.Id == requestId, cancellationToken)
            ?? throw new DomainValidationException("Không tìm thấy yêu cầu khách hàng.");

        entity.Status = CustomerRequestStatus.Resolved;
        entity.ResponseNote = (responseNote ?? string.Empty).Trim();
        entity.ResolvedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(cancellationToken);

        return new CustomerRequestDto(
            entity.Id, entity.CustomerId, entity.RequestCode, entity.RequestType, entity.ApplicantName,
            entity.Phone, entity.Address, entity.Description, entity.Status, entity.ResponseNote,
            entity.CreatedAt, entity.ResolvedAt);
    }

    public async Task<IReadOnlyList<NotificationLogDto>> GetNotificationsAsync(
        int? customerId = null,
        int limit = 100,
        CancellationToken cancellationToken = default)
    {
        await using var db = await _contextFactory.CreateDbContextAsync(cancellationToken);
        var query = db.NotificationLogs.AsNoTracking().AsQueryable();
        if (customerId.HasValue)
        {
            query = query.Where(n => n.CustomerId == customerId.Value);
        }

        var rows = await query.OrderByDescending(n => n.SentAt).Take(Math.Clamp(limit, 1, 500)).ToListAsync(cancellationToken);
        return rows.Select(n => new NotificationLogDto(
            n.Id, n.CustomerId, n.InvoiceId, n.Channel, n.NotificationType,
            n.Recipient, n.Title, n.Content, n.Status, n.SentAt)).ToList();
    }

    public async Task<VatAndDebtAgingReportDto> GetVatAndDebtAgingReportAsync(
        int year,
        int month,
        DateOnly? asOfDate = null,
        CancellationToken cancellationToken = default)
    {
        PeriodHelper.ValidatePeriod(year, month);
        var today = asOfDate ?? DateOnly.FromDateTime(DateTime.Today);

        await using var db = await _contextFactory.CreateDbContextAsync(cancellationToken);
        var invoices = await db.Invoices
            .AsNoTracking()
            .Include(i => i.Payment)
            .Where(i => i.PeriodYear == year &&
                        i.PeriodMonth == month &&
                        i.InvoiceStatus != InvoiceStatus.Draft &&
                        i.InvoiceStatus != InvoiceStatus.PendingTaxCode &&
                        i.InvoiceStatus != InvoiceStatus.Adjusted)
            .ToListAsync(cancellationToken);

        long totalKwh = invoices.Sum(i => (long)i.ConsumptionKwh);
        long totalSubtotal = invoices.Sum(i => i.SubtotalVnd + i.SurchargeVnd - i.RefundVnd);
        long totalVat = invoices.Sum(i => i.VatAmountVnd);
        long totalReceivable = invoices.Sum(i => i.TotalVnd);
        long totalCollected = invoices.Sum(i => i.Payment?.AmountVnd ?? 0L);

        var unpaid = invoices.Where(i => i.Payment is null && i.InvoiceStatus != InvoiceStatus.Paid).ToList();
        var inTerm = unpaid.Where(i => i.DueDate >= today).ToList();
        var d1To5 = unpaid.Where(i => i.DueDate < today && (today.DayNumber - i.DueDate.DayNumber) <= 5).ToList();
        var d6To15 = unpaid.Where(i => (today.DayNumber - i.DueDate.DayNumber) is >= 6 and <= 15).ToList();
        var over15 = unpaid.Where(i => (today.DayNumber - i.DueDate.DayNumber) > 15).ToList();

        var buckets = new List<DebtAgingBucketDto>
        {
            new("Trong hạn", inTerm.Count, inTerm.Sum(i => i.TotalVnd)),
            new("Quá hạn 1–5 ngày", d1To5.Count, d1To5.Sum(i => i.TotalVnd)),
            new("Quá hạn 6–15 ngày", d6To15.Count, d6To15.Sum(i => i.TotalVnd)),
            new("Quá hạn > 15 ngày", over15.Count, over15.Sum(i => i.TotalVnd))
        };

        return new VatAndDebtAgingReportDto(
            Year: year,
            Month: month,
            TotalKwh: totalKwh,
            TotalSubtotalVnd: totalSubtotal,
            TotalVatVnd: totalVat,
            TotalReceivableVnd: totalReceivable,
            TotalCollectedVnd: totalCollected,
            TotalRemainingVnd: totalReceivable - totalCollected,
            AgingBuckets: buckets);
    }
}
