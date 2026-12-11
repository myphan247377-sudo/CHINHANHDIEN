using System.Security;
using System.Security.Cryptography;
using System.Text;
using DienChiNhanh.Core.Billing;
using DienChiNhanh.Core.Entities;
using DienChiNhanh.Data.Models;
using Microsoft.EntityFrameworkCore;

namespace DienChiNhanh.Data.Services;

/// <summary>
/// Use case tính tiền điện nháp hàng loạt, ký số XML chuẩn NĐ 123/2020/NĐ-CP, lấy mã CQT (hỗ trợ Retry CHO_CAP_MA)
/// và lập hóa đơn điều chỉnh/thay thế.
/// </summary>
public sealed class EInvoiceService
{
    private readonly IDbContextFactory<AppDbContext> _contextFactory;

    public EInvoiceService(IDbContextFactory<AppDbContext> contextFactory)
    {
        _contextFactory = contextFactory;
    }

    public async Task<DraftBillingResultDto> RunDraftBillingAsync(
        RunDraftBillingRequest request,
        CancellationToken cancellationToken = default)
    {
        PeriodHelper.ValidatePeriod(request.Year, request.Month);
        await using var db = await _contextFactory.CreateDbContextAsync(cancellationToken);

        var period = await db.BillingPeriods
            .FirstOrDefaultAsync(p => p.Year == request.Year && p.Month == request.Month, cancellationToken);
        if (period is null)
        {
            return new DraftBillingResultDto(0, 0, 0, [], ["Chưa có dữ liệu kỳ hóa đơn đã chọn."]);
        }

        var readings = await db.MeterReadings
            .Include(r => r.Meter)
                .ThenInclude(m => m.Customer)
            .Include(r => r.Meter)
                .ThenInclude(m => m.Contract)
                    .ThenInclude(c => c!.Purposes)
                        .ThenInclude(p => p.TariffGroup)
            .Where(r => r.BillingPeriodId == period.Id && r.Status == ReadingStatus.Draft)
            .OrderBy(r => r.Meter.Customer.Code)
            .ToListAsync(cancellationToken);

        if (request.ReadingRouteId.HasValue)
        {
            readings = readings
                .Where(r => r.Meter.Contract?.ReadingRouteId == request.ReadingRouteId.Value)
                .ToList();
        }

        var periodFrom = period.FromDate ?? new DateOnly(request.Year, request.Month, 1);
        var periodTo = period.ToDate ?? periodFrom.AddMonths(1).AddDays(-1);

        var allTariffs = await db.TariffVersions
            .AsNoTracking()
            .Include(v => v.Tiers)
                .ThenInclude(t => t.TariffGroup)
            .Where(v => v.EffectiveFrom <= periodTo)
            .OrderBy(v => v.EffectiveFrom)
            .ToListAsync(cancellationToken);

        var groupsMap = await db.TariffGroups
            .AsNoTracking()
            .ToDictionaryAsync(g => g.Code, cancellationToken);

        var existingOriginalMeterIds = await db.Invoices
            .AsNoTracking()
            .Where(i => i.BillingPeriodId == period.Id && i.InvoiceKind == InvoiceKind.Original)
            .Select(i => i.MeterId)
            .ToHashSetAsync(cancellationToken);

        var createdCount = 0;
        var skippedCount = 0;
        long totalDraftVnd = 0;
        var invoiceIds = new List<int>();
        var warnings = new List<string>();

        var nextSeq = await GetCurrentMaxInvoiceSeqAsync(db, request.Year, request.Month, cancellationToken);

        foreach (var r in readings)
        {
            if (existingOriginalMeterIds.Contains(r.MeterId))
            {
                skippedCount++;
                continue;
            }

            if (r.ApprovalStatus == ReadingApprovalStatus.AnomalyWarning)
            {
                skippedCount++;
                warnings.Add($"Hộ {r.Meter.Customer.Code} ({r.Meter.Customer.FullName}) đang ở trạng thái cảnh báo bất thường (±30% / 0 kWh), chưa thể tính tiền.");
                continue;
            }

            var contract = r.Meter.Contract;
            var householdCount = contract?.HouseholdCount ?? 1;
            var voltage = contract?.VoltageLevel ?? VoltageLevel.Low;
            var purposes = contract?.Purposes.ToList() ?? [];

            if (purposes.Count == 0)
            {
                var fallbackCode = r.Meter.Customer.CustomerType == CustomerType.Business ? "KD_KHAC" : "SH";
                var fallbackGroup = groupsMap[fallbackCode];
                purposes.Add(new ContractPurpose
                {
                    TariffGroupId = fallbackGroup.Id,
                    TariffGroup = fallbackGroup,
                    Percentage = 100m
                });
            }

            var tariffSegments = BuildTariffSegments(
                allTariffs,
                r.Meter.Customer.CustomerType,
                purposes,
                voltage,
                r,
                periodFrom,
                periodTo,
                out var primaryTariffVersion);

            if (primaryTariffVersion is null || tariffSegments.Count == 0)
            {
                skippedCount++;
                warnings.Add($"Hộ {r.Meter.Customer.Code}: Chưa có biểu giá hiệu lực cho kỳ {PeriodHelper.FormatPeriod(request.Year, request.Month)}.");
                continue;
            }

            var meterSeg = new MeterReadingSegment(
                OldIndex: r.OldIndex,
                NewIndex: r.NewIndex,
                DialDigits: r.Meter.DialDigits,
                Multiplier: r.Meter.Multiplier,
                IsRollover: r.IsRollover);

            // Nếu có cộng dồn đổi công tơ hoặc 3 giá đã tính sẵn trên ConsumptionKwh, dùng AdvancedBillingRequest chuẩn
            var calc = r.CarryoverKwh > 0 && !(r.NewIndexCd.HasValue && r.NewIndexTd.HasValue)
                ? TariffCalculator.CalculateAdvanced(new AdvancedBillingRequest(
                    MeterSegments:
                    [
                        new MeterReadingSegment(0, r.CarryoverKwh),
                        meterSeg
                    ],
                    TariffSegments: tariffSegments,
                    HouseholdCount: householdCount,
                    SurchargeVnd: request.SurchargeVnd,
                    RefundVnd: request.RefundVnd))
                : TariffCalculator.CalculateAdvanced(new AdvancedBillingRequest(
                    MeterSegments:
                    [
                        r.NewIndexCd.HasValue && r.NewIndexTd.HasValue
                            ? new MeterReadingSegment(0, r.ConsumptionKwh)
                            : meterSeg
                    ],
                    TariffSegments: tariffSegments,
                    HouseholdCount: householdCount,
                    SurchargeVnd: request.SurchargeVnd,
                    RefundVnd: request.RefundVnd));

            var electricitySubtotal = calc.Lines.Sum(l => l.LineAmountVnd);
            var surcharge = (long)Math.Round(request.SurchargeVnd, 0, MidpointRounding.AwayFromZero);
            var refund = (long)Math.Round(request.RefundVnd, 0, MidpointRounding.AwayFromZero);
            var totalVnd = electricitySubtotal + surcharge - refund + calc.VatAmountVnd;

            nextSeq++;
            var invoiceNumber = $"HD-{request.Year:0000}{request.Month:00}-{nextSeq:0000}";
            var now = DateTime.Now;

            var invoice = new Invoice
            {
                InvoiceNumber = invoiceNumber,
                MeterReadingId = r.Id,
                MeterId = r.MeterId,
                ContractId = contract?.Id,
                BillingPeriodId = period.Id,
                TariffVersionId = primaryTariffVersion.Id,
                InvoiceKind = InvoiceKind.Original,
                SeriesSymbol = "1C26TĐL",
                DueDate = DateOnly.FromDateTime(now.AddDays(15)),
                InvoiceStatus = InvoiceStatus.Draft,
                CustomerCodeSnapshot = r.Meter.Customer.Code,
                CustomerNameSnapshot = r.Meter.Customer.FullName,
                CustomerAddressSnapshot = r.Meter.Customer.Address,
                MeterSerialSnapshot = r.Meter.SerialNumber,
                TariffSourceSnapshot = primaryTariffVersion.SourceLabel,
                CustomerTypeSnapshot = r.Meter.Customer.CustomerType,
                HouseholdCountSnapshot = householdCount,
                PeriodYear = request.Year,
                PeriodMonth = request.Month,
                OldIndex = r.OldIndex,
                NewIndex = r.NewIndex,
                CarryoverKwh = r.CarryoverKwh,
                ConsumptionKwh = r.ConsumptionKwh,
                SubtotalVnd = electricitySubtotal,
                SurchargeVnd = surcharge,
                RefundVnd = refund,
                VatBasisPoints = calc.VatBasisPoints,
                VatAmountVnd = calc.VatAmountVnd,
                TotalVnd = totalVnd,
                IssuedAt = now,
                Lines = calc.Lines.Select(l => new InvoiceLine
                {
                    TierOrder = l.TierOrder,
                    TierDescription = l.TierDescription,
                    FromKwh = l.FromKwh,
                    ToKwh = l.ToKwh,
                    Kwh = l.Kwh,
                    UnitPriceVnd = l.UnitPriceVnd,
                    UnitPriceDecimal = l.UnitPriceVnd,
                    LineAmountVnd = l.LineAmountVnd
                }).ToList()
            };

            db.Invoices.Add(invoice);
            await db.SaveChangesAsync(cancellationToken);

            existingOriginalMeterIds.Add(r.MeterId);
            createdCount++;
            totalDraftVnd += totalVnd;
            invoiceIds.Add(invoice.Id);
        }

        return new DraftBillingResultDto(createdCount, skippedCount, totalDraftVnd, invoiceIds, warnings);
    }

    public async Task<PublishEInvoicesResultDto> PublishEInvoicesAsync(
        PublishEInvoicesRequest request,
        CancellationToken cancellationToken = default)
    {
        PeriodHelper.ValidatePeriod(request.Year, request.Month);
        await using var db = await _contextFactory.CreateDbContextAsync(cancellationToken);

        var query = db.Invoices
            .Include(i => i.Lines)
            .Include(i => i.MeterReading)
            .Include(i => i.Meter)
                .ThenInclude(m => m.Customer)
            .Where(i => i.PeriodYear == request.Year &&
                        i.PeriodMonth == request.Month &&
                        (i.InvoiceStatus == InvoiceStatus.Draft || i.InvoiceStatus == InvoiceStatus.PendingTaxCode));

        if (request.InvoiceIds is { Count: > 0 })
        {
            var idSet = request.InvoiceIds.ToHashSet();
            query = query.Where(i => idSet.Contains(i.Id));
        }

        var candidates = await query.OrderBy(i => i.Id).ToListAsync(cancellationToken);

        var publishedCount = 0;
        var pendingCount = 0;
        long totalPublishedVnd = 0;
        var taxCodes = new List<string>();
        var errors = new List<string>();

        for (var idx = 0; idx < candidates.Count; idx++)
        {
            var inv = candidates[idx];
            var oneBasedIndex = idx + 1;
            var now = DateTime.UtcNow;

            inv.SignedAt = now;

            if (request.SimulateFailureAtIndex.HasValue && request.SimulateFailureAtIndex.Value == oneBasedIndex)
            {
                inv.InvoiceStatus = InvoiceStatus.PendingTaxCode;
                inv.RetryCount++;
                inv.LastTaxError = "Mất kết nối hoặc timeout Cổng HĐĐT Tổng cục Thuế (Sandbox).";
                inv.XmlPayload = BuildInvoiceXml(inv);
                inv.MeterReading.Status = ReadingStatus.Issued;
                inv.MeterReading.IssuedAt ??= DateTime.Now;
                pendingCount++;
                errors.Add($"Hóa đơn {inv.InvoiceNumber}: chờ cấp mã CQT (CHO_CAP_MA).");
                await db.SaveChangesAsync(cancellationToken);
                continue;
            }

            var maCqt = GenerateTaxAuthorityCode(inv);
            inv.TaxAuthorityCode = maCqt;
            inv.LastTaxError = null;
            inv.InvoiceStatus = InvoiceStatus.Unpaid;
            inv.IssuedAt = DateTime.Now;
            inv.DueDate = DateOnly.FromDateTime(inv.IssuedAt.AddDays(15));
            inv.XmlPayload = BuildInvoiceXml(inv);
            inv.MeterReading.Status = ReadingStatus.Issued;
            inv.MeterReading.IssuedAt = inv.IssuedAt;

            var customer = inv.Meter.Customer;
            db.NotificationLogs.Add(new NotificationLog
            {
                CustomerId = customer.Id,
                InvoiceId = inv.Id,
                Channel = NotificationChannel.ZaloOA,
                NotificationType = "E_INVOICE_ISSUED",
                Recipient = string.IsNullOrWhiteSpace(customer.Phone) ? customer.Code : customer.Phone,
                Title = $"Thông báo tiền điện kỳ {PeriodHelper.FormatPeriod(inv.PeriodYear, inv.PeriodMonth)}",
                Content = $"HĐĐT {inv.InvoiceNumber} (Mã CQT: {maCqt}): {inv.ConsumptionKwh:N0} kWh, tổng thanh toán {CurrencyFormatter.FormatVnd(inv.TotalVnd)}, hạn nộp {inv.DueDate:dd/MM/yyyy}.",
                Status = "SENT_MOCK",
                SentAt = DateTime.UtcNow
            });

            await db.SaveChangesAsync(cancellationToken);

            publishedCount++;
            totalPublishedVnd += inv.TotalVnd;
            taxCodes.Add(maCqt);
        }

        return new PublishEInvoicesResultDto(publishedCount, pendingCount, totalPublishedVnd, taxCodes, errors);
    }

    public async Task<PublishEInvoicesResultDto> RetryPendingTaxCodesAsync(
        int year,
        int month,
        CancellationToken cancellationToken = default)
    {
        await using var db = await _contextFactory.CreateDbContextAsync(cancellationToken);
        var pendingIds = await db.Invoices
            .AsNoTracking()
            .Where(i => i.PeriodYear == year &&
                        i.PeriodMonth == month &&
                        i.InvoiceStatus == InvoiceStatus.PendingTaxCode)
            .Select(i => i.Id)
            .ToListAsync(cancellationToken);

        if (pendingIds.Count == 0)
        {
            return new PublishEInvoicesResultDto(0, 0, 0, [], []);
        }

        return await PublishEInvoicesAsync(
            new PublishEInvoicesRequest(year, month, pendingIds, SimulateFailureAtIndex: null),
            cancellationToken);
    }

    public async Task<InvoiceDetailDto> CreateAdjustmentInvoiceAsync(
        CreateAdjustmentInvoiceRequest request,
        CancellationToken cancellationToken = default)
    {
        if (request.Kind == InvoiceKind.Original)
        {
            throw new DomainValidationException("Loại hóa đơn phải là Điều chỉnh hoặc Thay thế.", "Kind");
        }

        if (string.IsNullOrWhiteSpace(request.Reason))
        {
            throw new DomainValidationException("Lý do điều chỉnh/thay thế không được để trống.", "Reason");
        }

        await using var db = await _contextFactory.CreateDbContextAsync(cancellationToken);
        await using var tx = await db.Database.BeginTransactionAsync(cancellationToken);

        try
        {
            var original = await db.Invoices
                .Include(i => i.Lines)
                .FirstOrDefaultAsync(i => i.Id == request.OriginalInvoiceId, cancellationToken)
                ?? throw new DomainValidationException("Không tìm thấy hóa đơn gốc cần điều chỉnh.");

            if (original.InvoiceStatus == InvoiceStatus.Draft || original.InvoiceStatus == InvoiceStatus.Adjusted)
            {
                throw new DomainValidationException(
                    $"Không thể điều chỉnh/thay thế hóa đơn ở trạng thái {original.InvoiceStatus}.",
                    "InvoiceStatus");
            }

            original.InvoiceStatus = InvoiceStatus.Adjusted;

            var baseSubtotal = request.Kind == InvoiceKind.Replacement ? original.SubtotalVnd : 0L;
            var newSubtotal = baseSubtotal;
            var netBeforeTax = newSubtotal + request.SurchargeVnd - request.RefundVnd;
            var newVat = (long)Math.Round(Math.Max(0m, netBeforeTax * original.VatBasisPoints / 10000m), 0, MidpointRounding.AwayFromZero);
            var newTotal = newSubtotal + request.SurchargeVnd - request.RefundVnd + newVat;

            var prefix = request.Kind == InvoiceKind.Adjustment ? "DC" : "TT";
            var newNumber = $"{original.InvoiceNumber}-{prefix}-{DateTime.UtcNow:HHmmss}";
            var now = DateTime.Now;

            var adjusted = new Invoice
            {
                InvoiceNumber = newNumber,
                MeterReadingId = original.MeterReadingId,
                MeterId = original.MeterId,
                ContractId = original.ContractId,
                BillingPeriodId = original.BillingPeriodId,
                TariffVersionId = original.TariffVersionId,
                InvoiceKind = request.Kind,
                OriginalInvoiceId = original.Id,
                SeriesSymbol = original.SeriesSymbol,
                DueDate = DateOnly.FromDateTime(now.AddDays(15)),
                InvoiceStatus = InvoiceStatus.Unpaid,
                CustomerCodeSnapshot = original.CustomerCodeSnapshot,
                CustomerNameSnapshot = original.CustomerNameSnapshot,
                CustomerAddressSnapshot = original.CustomerAddressSnapshot,
                MeterSerialSnapshot = original.MeterSerialSnapshot,
                TariffSourceSnapshot = $"{original.TariffSourceSnapshot} ({request.Reason.Trim()})",
                CustomerTypeSnapshot = original.CustomerTypeSnapshot,
                HouseholdCountSnapshot = original.HouseholdCountSnapshot,
                PeriodYear = original.PeriodYear,
                PeriodMonth = original.PeriodMonth,
                OldIndex = original.OldIndex,
                NewIndex = original.NewIndex,
                CarryoverKwh = original.CarryoverKwh,
                ConsumptionKwh = original.ConsumptionKwh,
                SubtotalVnd = newSubtotal,
                SurchargeVnd = request.SurchargeVnd,
                RefundVnd = request.RefundVnd,
                VatBasisPoints = original.VatBasisPoints,
                VatAmountVnd = newVat,
                TotalVnd = newTotal,
                IssuedAt = now,
                SignedAt = DateTime.UtcNow,
                Lines =
                [
                    new InvoiceLine
                    {
                        TierOrder = 1,
                        TierDescription = $"{(request.Kind == InvoiceKind.Adjustment ? "Điều chỉnh" : "Thay thế")} HĐ {original.InvoiceNumber}: {request.Reason.Trim()}",
                        FromKwh = 1,
                        ToKwh = null,
                        Kwh = original.ConsumptionKwh,
                        UnitPriceVnd = 0,
                        UnitPriceDecimal = 0,
                        LineAmountVnd = newSubtotal
                    }
                ]
            };

            adjusted.TaxAuthorityCode = GenerateTaxAuthorityCode(adjusted);
            adjusted.XmlPayload = BuildInvoiceXml(adjusted);

            db.Invoices.Add(adjusted);
            await db.SaveChangesAsync(cancellationToken);
            await tx.CommitAsync(cancellationToken);

            return new InvoiceDetailDto(
                InvoiceId: adjusted.Id,
                InvoiceNumber: adjusted.InvoiceNumber,
                MeterReadingId: adjusted.MeterReadingId,
                MeterId: adjusted.MeterId,
                PeriodYear: adjusted.PeriodYear,
                PeriodMonth: adjusted.PeriodMonth,
                CustomerCodeSnapshot: adjusted.CustomerCodeSnapshot,
                CustomerNameSnapshot: adjusted.CustomerNameSnapshot,
                CustomerAddressSnapshot: adjusted.CustomerAddressSnapshot,
                MeterSerialSnapshot: adjusted.MeterSerialSnapshot,
                TariffSourceSnapshot: adjusted.TariffSourceSnapshot,
                OldIndex: adjusted.OldIndex,
                NewIndex: adjusted.NewIndex,
                ConsumptionKwh: adjusted.ConsumptionKwh,
                SubtotalVnd: adjusted.SubtotalVnd,
                VatBasisPoints: adjusted.VatBasisPoints,
                VatAmountVnd: adjusted.VatAmountVnd,
                TotalVnd: adjusted.TotalVnd,
                IssuedAt: adjusted.IssuedAt,
                IsPaid: false,
                PaidAt: null,
                PaidAmountVnd: null,
                Lines: adjusted.Lines.Select(l => new InvoiceLineDetailDto(
                    l.TierOrder, l.TierDescription, l.FromKwh, l.ToKwh, l.Kwh, l.UnitPriceVnd, l.LineAmountVnd)).ToList(),
                CarryoverKwh: adjusted.CarryoverKwh,
                CustomerTypeSnapshot: adjusted.CustomerTypeSnapshot,
                InvoiceSeries: adjusted.SeriesSymbol,
                TaxAuthorityCode: adjusted.TaxAuthorityCode,
                DueDate: adjusted.DueDate,
                InvoiceStatus: adjusted.InvoiceStatus,
                SignedAt: adjusted.SignedAt);
        }
        catch
        {
            await tx.RollbackAsync(cancellationToken);
            throw;
        }
    }

    public async Task<string?> GetInvoiceXmlAsync(int invoiceId, CancellationToken cancellationToken = default)
    {
        await using var db = await _contextFactory.CreateDbContextAsync(cancellationToken);
        var inv = await db.Invoices
            .AsNoTracking()
            .Include(i => i.Lines)
            .FirstOrDefaultAsync(i => i.Id == invoiceId, cancellationToken);

        if (inv is null) return null;
        return string.IsNullOrWhiteSpace(inv.XmlPayload) ? BuildInvoiceXml(inv) : inv.XmlPayload;
    }

    public async Task<string?> RenderInvoiceHtmlAsync(int invoiceId, CancellationToken cancellationToken = default)
    {
        await using var db = await _contextFactory.CreateDbContextAsync(cancellationToken);
        var inv = await db.Invoices
            .AsNoTracking()
            .Include(i => i.Lines)
            .Include(i => i.Payment)
            .FirstOrDefaultAsync(i => i.Id == invoiceId, cancellationToken);

        if (inv is null) return null;

        var rows = new StringBuilder();
        foreach (var l in inv.Lines.OrderBy(x => x.TierOrder))
        {
            rows.AppendLine($"<tr><td>{SecurityElement.Escape(l.TierDescription)}</td><td style='text-align:right'>{l.Kwh:N0}</td><td style='text-align:right'>{l.UnitPriceVnd:N0}</td><td style='text-align:right'>{l.LineAmountVnd:N0}</td></tr>");
        }

        var words = VietnameseNumberWords.ToVietnameseCurrencyWords(inv.TotalVnd);
        var cqt = string.IsNullOrWhiteSpace(inv.TaxAuthorityCode) ? "ĐANG CHỜ CẤP MÃ CQT" : inv.TaxAuthorityCode;
        var vatPct = CurrencyFormatter.FormatVatPercent(inv.VatBasisPoints);

        return $$"""
        <!DOCTYPE html>
        <html lang="vi">
        <head><meta charset="utf-8"><title>HĐĐT {{inv.InvoiceNumber}}</title></head>
        <body style="font-family:'Segoe UI',sans-serif;max-width:820px;margin:24px auto;padding:24px;border:1px solid #cbd5e1;color:#0f172a">
          <div style="display:flex;justify-content:space-between;border-bottom:2px solid #0B3D91;padding-bottom:12px">
            <div>
              <div style="font-weight:700;color:#0B3D91;font-size:16px">CHI NHÁNH ĐIỆN LỰC – ELECTRICITY BILL PROMAX</div>
              <div style="font-size:12px;color:#334155">Địa chỉ: FBU Hà Nội-31-DVH &nbsp;|&nbsp; Hotline CSKH: 0346 902 527</div>
              <div style="font-size:12px;color:#475569">HÓA ĐƠN GIÁ TRỊ GIA TĂNG (MẪU NĐ 123/2020/NĐ-CP – MÔ PHỎNG)</div>
            </div>
            <div style="text-align:right;font-size:13px">
              <div>Ký hiệu: <strong>{{SecurityElement.Escape(inv.SeriesSymbol)}}</strong></div>
              <div>Số HĐ: <strong>{{SecurityElement.Escape(inv.InvoiceNumber)}}</strong></div>
              <div>Mã CQT: <strong>{{SecurityElement.Escape(cqt)}}</strong></div>
            </div>
          </div>
          <div style="margin:14px 0;font-size:13px;line-height:1.6">
            <div>Khách hàng: <strong>{{SecurityElement.Escape(inv.CustomerCodeSnapshot)}} – {{SecurityElement.Escape(inv.CustomerNameSnapshot)}}</strong></div>
            <div>Địa chỉ: {{SecurityElement.Escape(inv.CustomerAddressSnapshot)}}</div>
            <div>Công tơ: {{SecurityElement.Escape(inv.MeterSerialSnapshot)}} | Kỳ: {{PeriodHelper.FormatPeriod(inv.PeriodYear, inv.PeriodMonth)}} | Chỉ số: {{inv.OldIndex:N0}} → {{inv.NewIndex:N0}} (Tổng: <strong>{{inv.ConsumptionKwh:N0}} kWh</strong>)</div>
          </div>
          <table style="width:100%;border-collapse:collapse;font-size:13px" border="1" cellpadding="6">
            <thead style="background:#f1f5f9"><tr><th>Bậc / Khung giờ</th><th>kWh</th><th>Đơn giá (đ)</th><th>Thành tiền (đ)</th></tr></thead>
            <tbody>{{rows}}</tbody>
          </table>
          <div style="margin-top:12px;text-align:right;font-size:14px">
            <div>Tiền trước thuế: <strong>{{inv.SubtotalVnd:N0}} đ</strong></div>
            <div>Thuế GTGT ({{vatPct}}): <strong>{{inv.VatAmountVnd:N0}} đ</strong></div>
            <div style="font-size:18px;color:#0B3D91">TỔNG THANH TOÁN: <strong>{{inv.TotalVnd:N0}} đ</strong></div>
            <div style="font-style:italic;font-size:12px;margin-top:4px">Bằng chữ: {{SecurityElement.Escape(words)}}</div>
          </div>
          <div style="margin-top:16px;padding:10px;border:1px solid #0F766E;background:#f0fdfa;font-size:12px;color:#0F766E">
            ✔ Signature Valid – Ký số bởi: CHI NHÁNH ĐIỆN LỰC PROMAX (SHA-256 HSM Sandbox) · {{inv.SignedAt?.ToString("dd/MM/yyyy HH:mm:ss") ?? inv.IssuedAt.ToString("dd/MM/yyyy HH:mm:ss")}} GMT+7
          </div>
        </body></html>
        """;
    }

    private static List<TariffPeriodSegment> BuildTariffSegments(
        IReadOnlyList<TariffVersion> allTariffs,
        CustomerType fallbackCustomerType,
        List<ContractPurpose> purposes,
        VoltageLevel voltage,
        MeterReading reading,
        DateOnly periodFrom,
        DateOnly periodTo,
        out TariffVersion? primaryTariff)
    {
        var baseVersion = allTariffs
            .Where(v => v.EffectiveFrom <= periodFrom)
            .OrderByDescending(v => v.CustomerType == fallbackCustomerType ? 1 : 0)
            .ThenByDescending(v => v.EffectiveFrom)
            .FirstOrDefault();

        var midChanges = baseVersion is null
            ? []
            : allTariffs
                .Where(v => v.CustomerType == baseVersion.CustomerType &&
                            v.EffectiveFrom > periodFrom &&
                            v.EffectiveFrom <= periodTo)
                .GroupBy(v => v.EffectiveFrom)
                .OrderBy(g => g.Key)
                .Select(g => g.OrderByDescending(v => v.Id).First())
                .ToList();

        var selectedVersions = new List<(TariffVersion Version, DateOnly From, DateOnly To)>();
        if (baseVersion is not null)
        {
            var curFrom = periodFrom;
            var curVer = baseVersion;
            foreach (var nextVer in midChanges)
            {
                selectedVersions.Add((curVer, curFrom, nextVer.EffectiveFrom.AddDays(-1)));
                curFrom = nextVer.EffectiveFrom;
                curVer = nextVer;
            }
            selectedVersions.Add((curVer, curFrom, periodTo));
        }

        primaryTariff = selectedVersions.LastOrDefault().Version;
        if (primaryTariff is null)
        {
            return [];
        }

        var segments = new List<TariffPeriodSegment>();
        foreach (var (ver, segFrom, segTo) in selectedVersions)
        {
            var allocations = new List<PurposeTariffAllocation>();
            foreach (var p in purposes)
            {
                var grp = p.TariffGroup;
                var groupTiers = ver.Tiers.Where(t => t.TariffGroupId == p.TariffGroupId).ToList();
                if (groupTiers.Count == 0)
                {
                    groupTiers = ver.Tiers.ToList();
                }

                if (grp.PricingMode == TariffPricingMode.Tiered)
                {
                    var prevUpper = 0;
                    var ruleList = new List<TierRuleSpec>();
                    foreach (var t in groupTiers.OrderBy(x => x.TierOrder))
                    {
                        int? quota = t.UpperBoundKwh.HasValue ? t.UpperBoundKwh.Value - prevUpper : null;
                        ruleList.Add(new TierRuleSpec(
                            t.TierOrder,
                            quota,
                            t.UnitPriceDecimal > 0 ? t.UnitPriceDecimal : t.UnitPriceVnd,
                            $"Bậc {t.TierOrder} ({ver.DecisionNumber})"));
                        if (t.UpperBoundKwh.HasValue) prevUpper = t.UpperBoundKwh.Value;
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
                        var dialDigits = reading.Meter?.DialDigits ?? 5;
                        var multiplier = reading.Meter?.Multiplier ?? 1.0m;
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

            segments.Add(new TariffPeriodSegment(
                DecisionNumber: string.IsNullOrWhiteSpace(ver.DecisionNumber) ? ver.SourceLabel : ver.DecisionNumber,
                FromDate: segFrom,
                ToDate: segTo,
                StandardMonthDays: DateTime.DaysInMonth(segFrom.Year, segFrom.Month),
                VatPercent: ver.VatBasisPoints / 100m,
                Allocations: allocations));
        }

        return segments;
    }

    private static string BuildInvoiceXml(Invoice inv)
    {
        var sb = new StringBuilder();
        sb.AppendLine("<?xml version=\"1.0\" encoding=\"utf-8\"?>");
        sb.AppendLine("<HDon>");
        if (!string.IsNullOrWhiteSpace(inv.TaxAuthorityCode))
        {
            sb.AppendLine($"  <MCCQT>{SecurityElement.Escape(inv.TaxAuthorityCode)}</MCCQT>");
        }
        sb.AppendLine("  <DLHDon>");
        sb.AppendLine("    <TTChung>");
        sb.AppendLine($"      <KHMSHDon>1</KHMSHDon>");
        sb.AppendLine($"      <KHHDon>{SecurityElement.Escape(inv.SeriesSymbol)}</KHHDon>");
        sb.AppendLine($"      <SHDon>{SecurityElement.Escape(inv.InvoiceNumber)}</SHDon>");
        sb.AppendLine($"      <NLap>{inv.IssuedAt:yyyy-MM-dd}</NLap>");
        sb.AppendLine($"      <DVTTe>VND</DVTTe>");
        sb.AppendLine("    </TTChung>");
        sb.AppendLine("    <NDHDon>");
        sb.AppendLine("      <NBan><Ten>CHI NHÁNH ĐIỆN LỰC – ELECTRICITY BILL PROMAX</Ten><MST>0100100079-001</MST><DChi>FBU Hà Nội-31-DVH</DChi></NBan>");
        sb.AppendLine($"      <NMua><MKHang>{SecurityElement.Escape(inv.CustomerCodeSnapshot)}</MKHang><Ten>{SecurityElement.Escape(inv.CustomerNameSnapshot)}</Ten><DChi>{SecurityElement.Escape(inv.CustomerAddressSnapshot)}</DChi></NMua>");
        sb.AppendLine("      <DSHHDVu>");
        foreach (var l in inv.Lines.OrderBy(x => x.TierOrder))
        {
            sb.AppendLine($"        <HHDVu><STT>{l.TierOrder}</STT><THHDVu>{SecurityElement.Escape(l.TierDescription)}</THHDVu><DVTinh>kWh</DVTinh><SLuong>{l.Kwh}</SLuong><DGia>{l.UnitPriceVnd}</DGia><ThTien>{l.LineAmountVnd}</ThTien></HHDVu>");
        }
        sb.AppendLine("      </DSHHDVu>");
        sb.AppendLine($"      <TToan><TgTCThue>{inv.SubtotalVnd + inv.SurchargeVnd - inv.RefundVnd}</TgTCThue><TgTThue>{inv.VatAmountVnd}</TgTThue><TgTTTBSo>{inv.TotalVnd}</TgTTTBSo><TgTTTBChu>{SecurityElement.Escape(VietnameseNumberWords.ToVietnameseCurrencyWords(inv.TotalVnd))}</TgTTTBChu></TToan>");
        sb.AppendLine("    </NDHDon>");
        sb.AppendLine("  </DLHDon>");
        sb.AppendLine("</HDon>");
        return sb.ToString();
    }

    private static string GenerateTaxAuthorityCode(Invoice inv)
    {
        var raw = $"{inv.SeriesSymbol}|{inv.InvoiceNumber}|{inv.TotalVnd}|{DateTime.UtcNow.Ticks}";
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(raw));
        return Convert.ToHexString(hash)[..32];
    }

    private static async Task<int> GetCurrentMaxInvoiceSeqAsync(
        AppDbContext db,
        int year,
        int month,
        CancellationToken cancellationToken)
    {
        var prefix = $"HD-{year:0000}{month:00}-";
        var existing = await db.Invoices
            .AsNoTracking()
            .Where(i => i.InvoiceNumber.StartsWith(prefix))
            .Select(i => i.InvoiceNumber)
            .ToListAsync(cancellationToken);

        var maxSeq = 0;
        foreach (var number in existing)
        {
            var suffix = number[prefix.Length..];
            if (int.TryParse(suffix, out var seq) && seq > maxSeq)
            {
                maxSeq = seq;
            }
        }
        return maxSeq;
    }
}
