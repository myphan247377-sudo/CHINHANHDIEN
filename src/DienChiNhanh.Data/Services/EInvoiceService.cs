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

        if (request.SurchargeVnd < 0 || request.RefundVnd < 0 ||
            decimal.Truncate(request.SurchargeVnd) != request.SurchargeVnd || decimal.Truncate(request.RefundVnd) != request.RefundVnd)
            throw new DomainValidationException("Truy thu và thoái hoàn phải là số đồng nguyên không âm.");

        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, cancellationToken);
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

        var billing = await PeriodBilling.LoadAsync(db, period, cancellationToken);
        var originals = await db.Invoices.Include(i => i.Lines)
            .Where(i => i.BillingPeriodId == period.Id && i.InvoiceKind == InvoiceKind.Original)
            .ToDictionaryAsync(i => i.MeterId, cancellationToken);

        var createdCount = 0;
        var skippedCount = 0;
        long totalDraftVnd = 0;
        var invoiceIds = new List<int>();
        var warnings = new List<string>();

        var nextSeq = await GetCurrentMaxInvoiceSeqAsync(db, request.Year, request.Month, cancellationToken);

        foreach (var r in readings)
        {
            if (originals.TryGetValue(r.MeterId, out var previous) && previous.InvoiceStatus != InvoiceStatus.Draft)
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
            var (primaryTariffVersion, calc) = billing.Calculate(r, request.SurchargeVnd, request.RefundVnd);
            var electricitySubtotal = calc.Lines.Sum(l => l.LineAmountVnd);
            var surcharge = (long)Math.Round(request.SurchargeVnd, 0, MidpointRounding.AwayFromZero);
            var refund = (long)Math.Round(request.RefundVnd, 0, MidpointRounding.AwayFromZero);
            if (refund > electricitySubtotal + surcharge)
                throw new DomainValidationException("Thoái hoàn vượt quá số phải thu.");
            var totalVnd = calc.TotalVnd;

            if (previous is null) nextSeq++;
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

            if (previous is null)
            {
                db.Invoices.Add(invoice);
                createdCount++;
            }
            else
            {
                invoice.Id = previous.Id;
                invoice.InvoiceNumber = previous.InvoiceNumber;
                db.Entry(previous).CurrentValues.SetValues(invoice);
                db.InvoiceLines.RemoveRange(previous.Lines);
                previous.Lines = invoice.Lines;
            }
            await db.SaveChangesAsync(cancellationToken);
            totalDraftVnd += totalVnd;
            invoiceIds.Add(invoice.Id);
        }

        await tx.CommitAsync(cancellationToken);
        return new DraftBillingResultDto(createdCount, skippedCount, totalDraftVnd, invoiceIds, warnings);
    }

    public async Task<PublishEInvoicesResultDto> PublishEInvoicesAsync(
        PublishEInvoicesRequest request,
        CancellationToken cancellationToken = default)
    {
        PeriodHelper.ValidatePeriod(request.Year, request.Month);
        await using var db = await _contextFactory.CreateDbContextAsync(cancellationToken);

        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, cancellationToken);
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

            if (inv.MeterReading.ApprovalStatus == ReadingApprovalStatus.AnomalyWarning ||
                inv.MeterReading.NewIndex != inv.NewIndex || inv.MeterReading.ConsumptionKwh != inv.ConsumptionKwh ||
                (inv.InvoiceStatus == InvoiceStatus.Draft && inv.MeterReading.UpdatedAt > inv.IssuedAt.ToUniversalTime()))
                throw new DomainValidationException("Chỉ số đã thay đổi hoặc cần phúc tra. Hãy tính lại hóa đơn nháp.");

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

        await tx.CommitAsync(cancellationToken);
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
        if (request.Kind is not (InvoiceKind.Adjustment or InvoiceKind.Replacement))
        {
            throw new DomainValidationException("Loại hóa đơn phải là Điều chỉnh hoặc Thay thế.", "Kind");
        }

        if (string.IsNullOrWhiteSpace(request.Reason))
        {
            throw new DomainValidationException("Lý do điều chỉnh/thay thế không được để trống.", "Reason");
        }

        await using var db = await _contextFactory.CreateDbContextAsync(cancellationToken);
        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, cancellationToken);

        try
        {
            var original = await db.Invoices
                .Include(i => i.Payment)
                .Include(i => i.CutoffOrders)
                .Include(i => i.Lines)
                .FirstOrDefaultAsync(i => i.Id == request.OriginalInvoiceId, cancellationToken)
                ?? throw new DomainValidationException("Không tìm thấy hóa đơn gốc cần điều chỉnh.");

            if (original.InvoiceStatus is not (InvoiceStatus.Unpaid or InvoiceStatus.Overdue or InvoiceStatus.Paid))
            {
                throw new DomainValidationException(
                    $"Không thể điều chỉnh/thay thế hóa đơn ở trạng thái {original.InvoiceStatus}.",
                    "InvoiceStatus");
            }

            if (request.SurchargeVnd < 0 || request.RefundVnd < 0)
                throw new DomainValidationException("Truy thu và thoái hoàn không được âm.");

            var collected = original.Payment;
            var additional = collected != null && request.Kind == InvoiceKind.Adjustment;
            var newSubtotal = additional ? 0 : original.SubtotalVnd;
            var surcharge = checked((additional ? 0 : original.SurchargeVnd) + request.SurchargeVnd);
            var refund = checked((additional ? 0 : original.RefundVnd) + request.RefundVnd);
            var netBeforeTax = checked(newSubtotal + surcharge - refund);
            if (netBeforeTax < 0 || (additional && netBeforeTax == 0))
                throw new DomainValidationException("Không thể tạo khoản nợ âm hoặc tự hoàn khoản đã thu.");
            var newVat = (long)Math.Round(netBeforeTax * (decimal)original.VatBasisPoints / 10000m, MidpointRounding.AwayFromZero);
            var newTotal = checked(netBeforeTax + newVat);
            if (!additional && collected != null && collected.AmountVnd != newTotal)
                throw new DomainValidationException("Thay thế hóa đơn đã thu phải giữ nguyên số tiền. Hãy lập điều chỉnh riêng.");
            if (!additional) original.InvoiceStatus = InvoiceStatus.Adjusted;

            var prefix = request.Kind == InvoiceKind.Adjustment ? "DC" : "TT";
            var newNumber = $"{prefix}-{original.Id}-{DateTime.UtcNow:yyyyMMddHHmmssfff}";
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
                InvoiceStatus = additional || collected == null ? InvoiceStatus.Unpaid : InvoiceStatus.Paid,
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
                ConsumptionKwh = additional ? 0 : original.ConsumptionKwh,
                SubtotalVnd = newSubtotal,
                SurchargeVnd = surcharge,
                RefundVnd = refund,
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
                        Kwh = additional ? 0 : original.ConsumptionKwh,
                        UnitPriceVnd = 0,
                        UnitPriceDecimal = 0,
                        LineAmountVnd = newSubtotal
                    }
                ]
            };

            adjusted.TaxAuthorityCode = GenerateTaxAuthorityCode(adjusted);
            adjusted.XmlPayload = BuildInvoiceXml(adjusted);

            db.Invoices.Add(adjusted);
            if (!additional)
            {
                if (collected != null) collected.Invoice = adjusted;
                foreach (var order in original.CutoffOrders.Where(o => o.Status is
                    CutoffOrderStatus.Proposed or CutoffOrderStatus.Approved or CutoffOrderStatus.Notified24h))
                {
                    order.Invoice = adjusted;
                    if (order.OrderType == CutoffOrderType.Cutoff)
                    {
                        order.Status = CutoffOrderStatus.Proposed;
                        order.ApprovedAt = null;
                        order.ApprovedBy = string.Empty;
                    }
                }
            }
            await db.SaveChangesAsync(cancellationToken);
            await tx.CommitAsync(cancellationToken);

            return InvoiceService.MapDetail(adjusted, adjusted.Payment);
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
