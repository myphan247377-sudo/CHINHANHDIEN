using DienChiNhanh.Core.Billing;
using DienChiNhanh.Core.Entities;
using DienChiNhanh.Data.Models;
using Microsoft.EntityFrameworkCore;

namespace DienChiNhanh.Data.Services;

/// <summary>
/// Use case thu tiền toàn bộ một lần cho mỗi hóa đơn (kể cả hóa đơn 0 đồng).
/// </summary>
public sealed class PaymentService
{
    private readonly IDbContextFactory<AppDbContext> _contextFactory;

    public PaymentService(IDbContextFactory<AppDbContext> contextFactory)
    {
        _contextFactory = contextFactory;
    }

    public async Task<PaymentResultDto> RecordFullPaymentAsync(
        int invoiceId,
        DateTime? paidAt = null,
        string? note = null,
        PaymentMethod paymentMethod = PaymentMethod.Cash,
        CancellationToken cancellationToken = default)
    {
        await using var db = await _contextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        try
        {
            var invoice = await db.Invoices
                .Include(i => i.Payment)
                .Include(i => i.Contract)
                .FirstOrDefaultAsync(i => i.Id == invoiceId, cancellationToken)
                ?? throw new DomainValidationException("Không tìm thấy hóa đơn để thu tiền.");

            if (invoice.InvoiceStatus == InvoiceStatus.Draft || invoice.InvoiceStatus == InvoiceStatus.Adjusted)
            {
                throw new DomainValidationException(
                    $"Không thể thu tiền cho hóa đơn ở trạng thái {invoice.InvoiceStatus}.",
                    "InvoiceStatus");
            }

            if (invoice.Payment is not null || invoice.InvoiceStatus == InvoiceStatus.Paid)
            {
                throw new DomainValidationException(
                    $"Hóa đơn {invoice.InvoiceNumber} đã được thu tiền trước đó.");
            }

            var payment = new Payment
            {
                InvoiceId = invoice.Id,
                AmountVnd = invoice.TotalVnd,
                PaymentMethod = paymentMethod,
                PaidAt = paidAt ?? DateTime.Now,
                Note = (note ?? string.Empty).Trim()
            };

            db.Payments.Add(payment);
            invoice.InvoiceStatus = InvoiceStatus.Paid;

            // Hủy lệnh cắt điện đang mở và tự sinh lệnh tái lập nếu hợp đồng đang tạm ngừng vì nợ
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
                o.Note = $"{o.Note} | Tự động hủy do đã thu tiền tại quầy.".Trim(' ', '|');
            }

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
                    ProposedBy = "system-counter",
                    ApprovedBy = "system-auto",
                    ApprovedAt = DateTime.UtcNow,
                    Note = "Tự động phát lệnh tái lập cấp điện (<= 24h) sau khi thu đủ tiền tại quầy."
                });
            }

            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            return new PaymentResultDto(
                PaymentId: payment.Id,
                InvoiceId: invoice.Id,
                InvoiceNumber: invoice.InvoiceNumber,
                AmountVnd: payment.AmountVnd,
                PaidAt: payment.PaidAt,
                PaymentMethod: payment.PaymentMethod);
        }
        catch (DomainValidationException)
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }
        catch (DbUpdateException)
        {
            await transaction.RollbackAsync(cancellationToken);
            throw new DomainValidationException("Hóa đơn này đã có bản ghi thu tiền, không thể thu trùng.");
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }
    }
}
