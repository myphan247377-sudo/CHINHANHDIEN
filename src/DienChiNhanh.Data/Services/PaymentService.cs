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
        if (paymentMethod != PaymentMethod.Cash)
            throw new DomainValidationException("Chỉ thu tiền mặt tại quầy. Chuyển khoản cần xác nhận từ ngân hàng.");
        await using var db = await _contextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, cancellationToken);

        try
        {
            var invoice = await db.Invoices
                .Include(i => i.Payment)
                .Include(i => i.Contract)
                .FirstOrDefaultAsync(i => i.Id == invoiceId, cancellationToken)
                ?? throw new DomainValidationException("Không tìm thấy hóa đơn để thu tiền.");

            if (invoice.InvoiceStatus is not (InvoiceStatus.Unpaid or InvoiceStatus.Overdue or InvoiceStatus.Paid))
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
            await DebtCutoffService.OnPaymentAsync(db, invoice, cancellationToken);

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
