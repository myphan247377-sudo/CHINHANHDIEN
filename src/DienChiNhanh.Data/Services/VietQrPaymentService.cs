using DienChiNhanh.Core.Billing;
using DienChiNhanh.Core.Entities;
using DienChiNhanh.Core.Security;
using DienChiNhanh.Data.Models;
using Microsoft.EntityFrameworkCore;

namespace DienChiNhanh.Data.Services;

/// <summary>
/// Use case sinh mã VietQR động, xử lý Webhook gạch nợ tự động (HMAC-SHA256 + Idempotency) và đối soát sao kê ngân hàng.
/// </summary>
public sealed class VietQrPaymentService
{
    public const string DefaultWebhookSecret = "DienChiNhanh-VietQR-HMAC-Secret-2026!";
    public const string BankId = "TPB";
    public const string BankBin = "970423";
    public const string BankName = "TPBank";
    public const string AccountNumber = "10007032005";

    private readonly IDbContextFactory<AppDbContext> _contextFactory;

    public VietQrPaymentService(IDbContextFactory<AppDbContext> contextFactory)
    {
        _contextFactory = contextFactory;
    }

    public async Task<CreateVietQrResponse> CreateDynamicQrAsync(
        int invoiceId,
        int? onlyCustomerId = null,
        CancellationToken cancellationToken = default)
    {
        await using var db = await _contextFactory.CreateDbContextAsync(cancellationToken);
        var invoice = await db.Invoices
            .AsNoTracking()
            .Include(i => i.Meter)
            .Include(i => i.Payment)
            .FirstOrDefaultAsync(i => i.Id == invoiceId, cancellationToken)
            ?? throw new DomainValidationException("Không tìm thấy hóa đơn để tạo mã VietQR.");

        if (onlyCustomerId.HasValue && invoice.Meter.CustomerId != onlyCustomerId.Value)
        {
            throw new DomainValidationException(
                "Bạn chỉ có quyền thanh toán hóa đơn thuộc hộ khách hàng của mình.",
                "CustomerId");
        }

        if (invoice.InvoiceStatus == InvoiceStatus.Draft || invoice.InvoiceStatus == InvoiceStatus.Adjusted)
        {
            throw new DomainValidationException(
                $"Hóa đơn {invoice.InvoiceNumber} chưa phát hành chính thức hoặc đã điều chỉnh, không thể thanh toán.",
                "InvoiceStatus");
        }

        if (invoice.Payment is not null || invoice.InvoiceStatus == InvoiceStatus.Paid)
        {
            throw new DomainValidationException($"Hóa đơn {invoice.InvoiceNumber} đã được thanh toán.");
        }

        var settings = SePayConfig.LoadSettings();
        var refCode = $"VQR{invoice.Id:D6}{DateTime.UtcNow:yyyyMMddHHmmss}";
        var safeInvoiceNo = SePayVerificationService.NormalizeAlphanumeric(invoice.InvoiceNumber);
        var transferContent = $"TTDIEN {safeInvoiceNo} {invoice.CustomerCodeSnapshot}";
        var qrImageUrl =
            $"https://img.vietqr.io/image/{settings.BankId}-{settings.AccountNumber}-compact2.png" +
            $"?amount={invoice.TotalVnd}&addInfo={Uri.EscapeDataString(transferContent)}&accountName={Uri.EscapeDataString(settings.AccountHolderName)}";
        var qrPayload = $"VIETQR|{settings.BankId}|{BankBin}|{settings.AccountNumber}|AMOUNT={invoice.TotalVnd}|REF={refCode}|INFO={transferContent}";

        return new CreateVietQrResponse(
            InvoiceId: invoice.Id,
            InvoiceNumber: invoice.InvoiceNumber,
            CustomerCode: invoice.CustomerCodeSnapshot,
            AmountVnd: invoice.TotalVnd,
            BankReferenceCode: refCode,
            TransferContent: transferContent,
            QrPayload: qrPayload,
            BankId: settings.BankId,
            BankName: settings.BankName,
            AccountNumber: settings.AccountNumber,
            QrImageUrl: qrImageUrl,
            AccountHolderName: settings.AccountHolderName);
    }

    public async Task<WebhookProcessResult> ProcessBankWebhookAsync(
        BankWebhookRequest dto,
        string? signatureHeader,
        string? webhookSecret = null,
        CancellationToken cancellationToken = default)
    {
        var secret = string.IsNullOrWhiteSpace(webhookSecret) ? DefaultWebhookSecret : webhookSecret;
        var raw = $"{dto.BankReferenceCode}|{dto.InvoiceId}|{dto.AmountVnd}";

        if (!HmacHelper.VerifySha256(raw, secret, signatureHeader))
        {
            return new WebhookProcessResult(
                StatusCode: 401,
                Status: "UNAUTHORIZED",
                Message: "Chữ ký HMAC-SHA256 không hợp lệ.",
                InvoiceId: dto.InvoiceId);
        }

        if (string.IsNullOrWhiteSpace(dto.BankReferenceCode))
        {
            return new WebhookProcessResult(
                StatusCode: 400,
                Status: "BAD_REQUEST",
                Message: "Thiếu mã tham chiếu giao dịch ngân hàng (MaThamChieuNH).",
                InvoiceId: dto.InvoiceId);
        }

        await using var db = await _contextFactory.CreateDbContextAsync(cancellationToken);
        await using var tx = await db.Database.BeginTransactionAsync(cancellationToken);

        try
        {
            var duplicateRef = await db.Payments
                .AnyAsync(p => p.BankReferenceCode == dto.BankReferenceCode, cancellationToken);
            if (duplicateRef)
            {
                await tx.RollbackAsync(cancellationToken);
                return new WebhookProcessResult(
                    StatusCode: 409,
                    Status: "CONFLICT",
                    Message: $"Giao dịch '{dto.BankReferenceCode}' đã được gạch nợ trước đó (Idempotency).",
                    InvoiceId: dto.InvoiceId);
            }

            var invoice = await db.Invoices
                .Include(i => i.Payment)
                .Include(i => i.Meter)
                .Include(i => i.Contract)
                .FirstOrDefaultAsync(i => i.Id == dto.InvoiceId, cancellationToken);

            if (invoice is null)
            {
                await tx.RollbackAsync(cancellationToken);
                return new WebhookProcessResult(
                    StatusCode: 400,
                    Status: "BAD_REQUEST",
                    Message: "Không tìm thấy hóa đơn cần gạch nợ.",
                    InvoiceId: dto.InvoiceId);
            }

            if (invoice.Payment is not null || invoice.InvoiceStatus == InvoiceStatus.Paid)
            {
                await tx.RollbackAsync(cancellationToken);
                return new WebhookProcessResult(
                    StatusCode: 409,
                    Status: "CONFLICT",
                    Message: $"Hóa đơn {invoice.InvoiceNumber} đã được thanh toán trước đó.",
                    InvoiceId: invoice.Id);
            }

            if (dto.AmountVnd != invoice.TotalVnd)
            {
                await tx.RollbackAsync(cancellationToken);
                return new WebhookProcessResult(
                    StatusCode: 400,
                    Status: "AMOUNT_MISMATCH",
                    Message: $"Số tiền chuyển khoản ({dto.AmountVnd:N0} đ) không khớp số phải nộp ({invoice.TotalVnd:N0} đ).",
                    InvoiceId: invoice.Id);
            }

            var payment = new Payment
            {
                InvoiceId = invoice.Id,
                AmountVnd = dto.AmountVnd,
                PaymentMethod = PaymentMethod.BankTransfer,
                BankReferenceCode = dto.BankReferenceCode.Trim(),
                PaidAt = DateTime.Now,
                Note = string.IsNullOrWhiteSpace(dto.Note)
                    ? $"Gạch nợ tự động VietQR ({dto.BankReferenceCode.Trim()})"
                    : dto.Note.Trim()
            };

            db.Payments.Add(payment);
            invoice.InvoiceStatus = InvoiceStatus.Paid;

            // Hủy lệnh cắt chưa thực thi & tự sinh lệnh tái lập nếu đang tạm ngừng cấp điện
            var openCutoffs = await db.CutoffOrders
                .Where(o => o.InvoiceId == invoice.Id &&
                            o.OrderType == CutoffOrderType.Cutoff &&
                            (o.Status == CutoffOrderStatus.Proposed ||
                             o.Status == CutoffOrderStatus.Approved ||
                             o.Status == CutoffOrderStatus.Notified24h))
                .ToListAsync(cancellationToken);

            foreach (var o in openCutoffs)
            {
                o.Status = CutoffOrderStatus.CancelledPaid;
                o.Note = $"{o.Note} | Tự động hủy do KH vừa thanh toán VietQR ({dto.BankReferenceCode}).".Trim(' ', '|');
            }

            var autoReconnect = false;
            if (invoice.Contract is not null && invoice.Contract.Status == ContractStatus.SuspendedForDebt)
            {
                invoice.Contract.Status = ContractStatus.Active;
                db.CutoffOrders.Add(new CutoffOrder
                {
                    InvoiceId = invoice.Id,
                    ContractId = invoice.Contract.Id,
                    OrderCode = $"TL-{DateTime.UtcNow:yyyyMMddHHmmss}-{invoice.Id}",
                    OrderType = CutoffOrderType.Reconnect,
                    Status = CutoffOrderStatus.Approved,
                    ProposedBy = "system-webhook",
                    ApprovedBy = "system-auto",
                    ApprovedAt = DateTime.UtcNow,
                    Note = "Tự động phát lệnh tái lập cấp điện (<= 24h) sau khi thanh toán đủ VietQR."
                });
                autoReconnect = true;
            }

            db.NotificationLogs.Add(new NotificationLog
            {
                CustomerId = invoice.Meter.CustomerId,
                InvoiceId = invoice.Id,
                Channel = NotificationChannel.ZaloOA,
                NotificationType = "PAYMENT_RECEIPT",
                Recipient = invoice.CustomerCodeSnapshot,
                Title = $"Biên nhận thanh toán hóa đơn {invoice.InvoiceNumber}",
                Content = $"Đã gạch nợ thành công {CurrencyFormatter.FormatVnd(dto.AmountVnd)} qua VietQR (Mã GD: {dto.BankReferenceCode}).",
                Status = "SENT_MOCK",
                SentAt = DateTime.UtcNow
            });

            await db.SaveChangesAsync(cancellationToken);
            await tx.CommitAsync(cancellationToken);

            return new WebhookProcessResult(
                StatusCode: 200,
                Status: "PAID",
                Message: $"Đã gạch nợ thành công hóa đơn {invoice.InvoiceNumber}.",
                InvoiceId: invoice.Id,
                PaymentId: payment.Id,
                AutoReconnectTriggered: autoReconnect);
        }
        catch (DbUpdateException)
        {
            await tx.RollbackAsync(cancellationToken);
            return new WebhookProcessResult(
                StatusCode: 409,
                Status: "CONFLICT",
                Message: "Giao dịch bị từ chối do trùng mã tham chiếu hoặc đã thanh toán.",
                InvoiceId: dto.InvoiceId);
        }
        catch
        {
            await tx.RollbackAsync(cancellationToken);
            throw;
        }
    }

    public async Task<ReconciliationResultDto> ReconcileBankStatementAsync(
        IReadOnlyList<BankStatementRow> rows,
        CancellationToken cancellationToken = default)
    {
        await using var db = await _contextFactory.CreateDbContextAsync(cancellationToken);
        var payments = await db.Payments
            .AsNoTracking()
            .Include(p => p.Invoice)
            .ToListAsync(cancellationToken);

        var byRef = payments
            .Where(p => !string.IsNullOrWhiteSpace(p.BankReferenceCode))
            .ToDictionary(p => p.BankReferenceCode!, StringComparer.OrdinalIgnoreCase);

        var byInv = payments
            .ToDictionary(p => p.Invoice.InvoiceNumber, StringComparer.OrdinalIgnoreCase);

        var matched = 0;
        var mismatch = 0;
        var unmatched = 0;
        var items = new List<ReconciliationItemDto>();

        foreach (var r in rows)
        {
            Payment? p = null;
            if (!string.IsNullOrWhiteSpace(r.BankReferenceCode) && byRef.TryGetValue(r.BankReferenceCode.Trim(), out var refMatch))
            {
                p = refMatch;
            }
            else if (!string.IsNullOrWhiteSpace(r.InvoiceNumber) && byInv.TryGetValue(r.InvoiceNumber.Trim(), out var invMatch))
            {
                p = invMatch;
            }

            if (p is null)
            {
                unmatched++;
                items.Add(new ReconciliationItemDto(r.BankReferenceCode, r.InvoiceNumber ?? string.Empty, r.AmountVnd, null, "CHUA_KHOP"));
            }
            else if (p.AmountVnd == r.AmountVnd)
            {
                matched++;
                items.Add(new ReconciliationItemDto(r.BankReferenceCode, p.Invoice.InvoiceNumber, r.AmountVnd, p.AmountVnd, "KHOP_DUNG"));
            }
            else
            {
                mismatch++;
                items.Add(new ReconciliationItemDto(r.BankReferenceCode, p.Invoice.InvoiceNumber, r.AmountVnd, p.AmountVnd, "LECH_SO_TIEN"));
            }
        }

        return new ReconciliationResultDto(matched, mismatch, unmatched, items);
    }
}
