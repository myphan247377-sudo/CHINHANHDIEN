using DienChiNhanh.Core.Billing;
using DienChiNhanh.Core.Entities;
using DienChiNhanh.Data.Models;
using Microsoft.EntityFrameworkCore;

namespace DienChiNhanh.Data.Services;

/// <summary>
/// Use case quét nợ quá hạn (nhắc nợ 5/10 ngày), đề xuất &amp; duyệt ngừng cấp điện (&gt;15 ngày)
/// và tự động hủy cắt khi khách hàng vừa thanh toán VietQR.
/// </summary>
public sealed class DebtCutoffService
{
    private readonly IDbContextFactory<AppDbContext> _contextFactory;

    public DebtCutoffService(IDbContextFactory<AppDbContext> contextFactory)
    {
        _contextFactory = contextFactory;
    }

    private static void RequireOverdue(Invoice invoice)
    {
        if (invoice.InvoiceStatus is not (InvoiceStatus.Unpaid or InvoiceStatus.Overdue) ||
            invoice.Payment != null || invoice.TotalVnd <= 0 || invoice.ContractId == null ||
            invoice.DueDate.AddDays(15) >= DateOnly.FromDateTime(DateTime.Today))
            throw new DomainValidationException("Chỉ xử lý ngừng cấp điện với khoản nợ hợp đồng quá hạn trên 15 ngày.");
    }

    private static Task<bool> HasDebtAsync(AppDbContext db, int contractId, int exceptId, CancellationToken ct) =>
        db.Invoices.AnyAsync(i => i.ContractId == contractId && i.Id != exceptId && i.TotalVnd > 0 &&
            (i.InvoiceStatus == InvoiceStatus.Unpaid || i.InvoiceStatus == InvoiceStatus.Overdue), ct);

    // Gọi trong cùng giao dịch với bút toán thu tiền. Chờ đội kỹ thuật xác nhận trước khi mở điện.
    internal static async Task<bool> OnPaymentAsync(AppDbContext db, Invoice invoice, CancellationToken ct)
    {
        var open = await db.CutoffOrders.Where(o => o.InvoiceId == invoice.Id &&
            o.OrderType == CutoffOrderType.Cutoff && (o.Status == CutoffOrderStatus.Proposed ||
            o.Status == CutoffOrderStatus.Approved || o.Status == CutoffOrderStatus.Notified24h)).ToListAsync(ct);
        foreach (var order in open) order.Status = CutoffOrderStatus.CancelledPaid;

        if (invoice.Contract?.Status != ContractStatus.SuspendedForDebt ||
            await HasDebtAsync(db, invoice.Contract.Id, invoice.Id, ct) ||
            await db.CutoffOrders.AnyAsync(o => o.ContractId == invoice.ContractId &&
                o.OrderType == CutoffOrderType.Reconnect && o.Status == CutoffOrderStatus.Approved, ct))
            return false;

        db.CutoffOrders.Add(new CutoffOrder
        {
            InvoiceId = invoice.Id, ContractId = invoice.ContractId,
            OrderCode = $"TL-{DateTime.UtcNow:yyyyMMddHHmmss}-{invoice.Id}",
            OrderType = CutoffOrderType.Reconnect, Status = CutoffOrderStatus.Approved,
            ProposedBy = "system", ApprovedBy = "system", ApprovedAt = DateTime.UtcNow,
            Note = "Đã thanh toán đủ. Chờ đội kỹ thuật tái cấp điện."
        });
        return true;
    }

    public async Task<OverdueScanResultDto> ScanOverdueAndRemindAsync(
        DateOnly? asOfDate = null,
        CancellationToken cancellationToken = default)
    {
        var today = asOfDate ?? DateOnly.FromDateTime(DateTime.Today);
        await using var db = await _contextFactory.CreateDbContextAsync(cancellationToken);
        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, cancellationToken);

        var unpaid = await db.Invoices
            .Include(i => i.Payment)
            .Include(i => i.Meter)
                .ThenInclude(m => m.Customer)
            .Where(i => i.Payment == null &&
                        (i.InvoiceStatus == InvoiceStatus.Unpaid || i.InvoiceStatus == InvoiceStatus.Overdue) &&
                        i.DueDate < today)
            .ToListAsync(cancellationToken);

        var markedOverdue = 0;
        var r1Count = 0;
        var r2Count = 0;

        foreach (var inv in unpaid)
        {
            if (inv.InvoiceStatus == InvoiceStatus.Unpaid)
            {
                inv.InvoiceStatus = InvoiceStatus.Overdue;
                markedOverdue++;
            }

            var daysOverdue = today.DayNumber - inv.DueDate.DayNumber;
            var customer = inv.Meter.Customer;

            if (daysOverdue >= 5)
            {
                var hasR1 = await db.NotificationLogs.AnyAsync(
                    n => n.InvoiceId == inv.Id && n.NotificationType == "DEBT_REMINDER_1",
                    cancellationToken);
                if (!hasR1)
                {
                    db.NotificationLogs.Add(new NotificationLog
                    {
                        CustomerId = customer.Id,
                        InvoiceId = inv.Id,
                        Channel = NotificationChannel.Sms,
                        NotificationType = "DEBT_REMINDER_1",
                        Recipient = string.IsNullOrWhiteSpace(customer.Phone) ? customer.Code : customer.Phone,
                        Title = $"Nhắc nợ lần 1 – Hóa đơn {inv.InvoiceNumber}",
                        Content = $"Hóa đơn {inv.InvoiceNumber} ({CurrencyFormatter.FormatVnd(inv.TotalVnd)}) đã quá hạn {daysOverdue} ngày. Quý khách vui lòng thanh toán qua VietQR.",
                        Status = "SENT_MOCK",
                        SentAt = DateTime.UtcNow
                    });
                    r1Count++;
                }
            }

            if (daysOverdue >= 10)
            {
                var hasR2 = await db.NotificationLogs.AnyAsync(
                    n => n.InvoiceId == inv.Id && n.NotificationType == "DEBT_REMINDER_2",
                    cancellationToken);
                if (!hasR2)
                {
                    db.NotificationLogs.Add(new NotificationLog
                    {
                        CustomerId = customer.Id,
                        InvoiceId = inv.Id,
                        Channel = NotificationChannel.ZaloOA,
                        NotificationType = "DEBT_REMINDER_2",
                        Recipient = string.IsNullOrWhiteSpace(customer.Phone) ? customer.Code : customer.Phone,
                        Title = $"Cảnh báo ngừng cấp điện (Lần 2) – HĐ {inv.InvoiceNumber}",
                        Content = $"Hóa đơn {inv.InvoiceNumber} đã quá hạn {daysOverdue} ngày. Quá 15 ngày chi nhánh sẽ phát lệnh ngừng cấp điện theo Luật Điện lực 2024.",
                        Status = "SENT_MOCK",
                        SentAt = DateTime.UtcNow
                    });
                    r2Count++;
                }
            }
        }

        await db.SaveChangesAsync(cancellationToken);
        await tx.CommitAsync(cancellationToken);
        return new OverdueScanResultDto(markedOverdue, r1Count, r2Count);
    }

    public async Task<CutoffOrderDto> ProposeCutoffAsync(
        ProposeCutoffRequest request,
        CancellationToken cancellationToken = default)
    {
        await using var db = await _contextFactory.CreateDbContextAsync(cancellationToken);
        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, cancellationToken);

        var inv = await db.Invoices
            .Include(i => i.Payment)
            .Include(i => i.Meter)
                .ThenInclude(m => m.Customer)
            .FirstOrDefaultAsync(i => i.Id == request.InvoiceId, cancellationToken)
            ?? throw new DomainValidationException("Không tìm thấy hóa đơn quá hạn.");

        RequireOverdue(inv);

        var existingOpen = await db.CutoffOrders.FirstOrDefaultAsync(
            o => o.InvoiceId == inv.Id &&
                 o.OrderType == CutoffOrderType.Cutoff &&
                 o.Status != CutoffOrderStatus.CancelledPaid &&
                 o.Status != CutoffOrderStatus.Reconnected,
            cancellationToken);

        if (existingOpen is not null)
        {
            throw new DomainValidationException($"Đã tồn tại lệnh ngừng cấp điện '{existingOpen.OrderCode}' cho hóa đơn này.");
        }

        var order = new CutoffOrder
        {
            InvoiceId = inv.Id,
            ContractId = inv.ContractId,
            OrderCode = $"CD-{DateTime.UtcNow:yyyyMMddHHmmss}-{inv.Id}",
            OrderType = CutoffOrderType.Cutoff,
            Status = CutoffOrderStatus.Proposed,
            ProposedBy = string.IsNullOrWhiteSpace(request.ProposedBy) ? "thungan" : request.ProposedBy.Trim(),
            Note = string.IsNullOrWhiteSpace(request.Note)
                ? $"Đề xuất ngừng cấp điện do quá hạn thanh toán hóa đơn {inv.InvoiceNumber}."
                : request.Note.Trim(),
            CreatedAt = DateTime.UtcNow
        };

        db.CutoffOrders.Add(order);
        await db.SaveChangesAsync(cancellationToken);
        await tx.CommitAsync(cancellationToken);

        return MapDto(order, inv);
    }

    public async Task<CutoffOrderDto> ApproveCutoffAsync(
        int orderId,
        string approvedBy,
        CancellationToken cancellationToken = default)
    {
        await using var db = await _contextFactory.CreateDbContextAsync(cancellationToken);
        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, cancellationToken);
        var order = await db.CutoffOrders
            .Include(o => o.Invoice)
                .ThenInclude(i => i.Meter)
                    .ThenInclude(m => m.Customer)
            .FirstOrDefaultAsync(o => o.Id == orderId, cancellationToken)
            ?? throw new DomainValidationException("Không tìm thấy lệnh ngừng cấp điện.");

        RequireOverdue(order.Invoice);
        if (order.OrderType != CutoffOrderType.Cutoff || order.Status != CutoffOrderStatus.Proposed)
            throw new DomainValidationException("Chỉ được duyệt đề xuất ngừng cấp điện đang chờ.");
        order.Status = CutoffOrderStatus.Notified24h;
        order.ApprovedBy = string.IsNullOrWhiteSpace(approvedBy) ? "giamdoc" : approvedBy.Trim();
        order.ApprovedAt = DateTime.UtcNow;

        db.NotificationLogs.Add(new NotificationLog
        {
            CustomerId = order.Invoice.Meter.CustomerId,
            InvoiceId = order.InvoiceId,
            Channel = NotificationChannel.ZaloOA,
            NotificationType = "CUTOFF_NOTICE_24H",
            Recipient = order.Invoice.CustomerCodeSnapshot,
            Title = $"Thông báo ngừng cấp điện trước 24h – {order.OrderCode}",
            Content = $"Thông báo ngừng cấp điện đối với {order.Invoice.CustomerCodeSnapshot} sau 24 giờ nếu chưa thanh toán hóa đơn {order.Invoice.InvoiceNumber}.",
            Status = "SENT_MOCK",
            SentAt = DateTime.UtcNow
        });

        await db.SaveChangesAsync(cancellationToken);
        await tx.CommitAsync(cancellationToken);
        return MapDto(order, order.Invoice);
    }

    public async Task<ExecuteCutoffResultDto> ExecuteCutoffAsync(
        ExecuteCutoffRequest request,
        CancellationToken cancellationToken = default)
    {
        await using var db = await _contextFactory.CreateDbContextAsync(cancellationToken);
        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, cancellationToken);
        var order = await db.CutoffOrders
            .Include(o => o.Invoice)
                .ThenInclude(i => i.Payment)
            .Include(o => o.Contract)
            .FirstOrDefaultAsync(o => o.Id == request.CutoffOrderId, cancellationToken)
            ?? throw new DomainValidationException("Không tìm thấy lệnh ngừng cấp điện.");

        if (order.OrderType != CutoffOrderType.Cutoff ||
            order.Status is CutoffOrderStatus.Executed or CutoffOrderStatus.Reconnected)
            throw new DomainValidationException("Lệnh không hợp lệ hoặc đã thực thi.");
        // Kiểm tra realtime trước khi cắt điện tại hiện trường (TC19)
        var isPaid = order.Invoice.Payment is not null || order.Invoice.InvoiceStatus == InvoiceStatus.Paid;
        if (isPaid || order.Status == CutoffOrderStatus.CancelledPaid)
        {
            order.Status = CutoffOrderStatus.CancelledPaid;
            order.Note = $"{order.Note} | ĐÃ NỘP – HỦY CẮT tại hiện trường.".Trim(' ', '|');
            await db.SaveChangesAsync(cancellationToken);
            await tx.CommitAsync(cancellationToken);

            return new ExecuteCutoffResultDto(
                CutoffOrderId: order.Id,
                FinalStatus: CutoffOrderStatus.CancelledPaid,
                CancelledDueToPayment: true,
                Message: "ĐÃ NỘP – HỦY CẮT: Khách hàng vừa thanh toán hóa đơn trước thời điểm thao tác.");
        }

        RequireOverdue(order.Invoice);
        if (order.Status != CutoffOrderStatus.Notified24h || string.IsNullOrWhiteSpace(order.ApprovedBy) ||
            order.ApprovedAt is null || order.ApprovedAt > DateTime.UtcNow.AddHours(-24) ||
            order.Contract?.Status != ContractStatus.Active || string.IsNullOrWhiteSpace(request.SealCode))
            throw new DomainValidationException("Cần hợp đồng đang cấp điện, phê duyệt, thông báo đủ 24 giờ và mã niêm.");
        order.Status = CutoffOrderStatus.Executed;
        order.ExecutedBy = string.IsNullOrWhiteSpace(request.ExecutedBy) ? "ghidien" : request.ExecutedBy.Trim();
        order.ExecutedAt = DateTime.UtcNow;
        order.SealCode = (request.SealCode ?? string.Empty).Trim();

        if (order.Contract is not null)
        {
            order.Contract.Status = ContractStatus.SuspendedForDebt;
        }

        await db.SaveChangesAsync(cancellationToken);
        await tx.CommitAsync(cancellationToken);
        return new ExecuteCutoffResultDto(
            CutoffOrderId: order.Id,
            FinalStatus: CutoffOrderStatus.Executed,
            CancelledDueToPayment: false,
            Message: $"Đã thực thi ngừng cấp điện theo lệnh {order.OrderCode}.");
    }

    public async Task<CutoffOrderDto> ExecuteReconnectAsync(
        int orderId,
        string executedBy,
        CancellationToken cancellationToken = default)
    {
        await using var db = await _contextFactory.CreateDbContextAsync(cancellationToken);
        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, cancellationToken);
        var order = await db.CutoffOrders
            .Include(o => o.Invoice)
            .Include(o => o.Contract)
            .FirstOrDefaultAsync(o => o.Id == orderId, cancellationToken)
            ?? throw new DomainValidationException("Không tìm thấy lệnh tái lập cấp điện.");

        if (order.OrderType != CutoffOrderType.Reconnect || order.Status != CutoffOrderStatus.Approved ||
            order.Contract?.Status != ContractStatus.SuspendedForDebt || order.Invoice.InvoiceStatus != InvoiceStatus.Paid ||
            await HasDebtAsync(db, order.Contract.Id, 0, cancellationToken))
            throw new DomainValidationException("Chưa đủ điều kiện tái cấp điện. Kiểm tra lệnh tái lập và toàn bộ nợ của hợp đồng.");

        order.Status = CutoffOrderStatus.Reconnected;
        order.ExecutedBy = string.IsNullOrWhiteSpace(executedBy) ? "ghidien" : executedBy.Trim();
        order.ExecutedAt = DateTime.UtcNow;

        if (order.Contract is not null)
        {
            order.Contract.Status = ContractStatus.Active;
        }

        await db.SaveChangesAsync(cancellationToken);
        await tx.CommitAsync(cancellationToken);
        return MapDto(order, order.Invoice);
    }

    public async Task<IReadOnlyList<CutoffOrderDto>> GetCutoffOrdersAsync(
        CutoffOrderStatus? status = null,
        CancellationToken cancellationToken = default)
    {
        await using var db = await _contextFactory.CreateDbContextAsync(cancellationToken);
        var query = db.CutoffOrders
            .AsNoTracking()
            .Include(o => o.Invoice)
            .AsQueryable();

        if (status.HasValue)
        {
            query = query.Where(o => o.Status == status.Value);
        }

        var rows = await query
            .OrderByDescending(o => o.CreatedAt)
            .ThenByDescending(o => o.Id)
            .ToListAsync(cancellationToken);

        return rows.Select(o => MapDto(o, o.Invoice)).ToList();
    }

    private static CutoffOrderDto MapDto(CutoffOrder o, Invoice inv) =>
        new(
            Id: o.Id,
            InvoiceId: o.InvoiceId,
            InvoiceNumber: inv.InvoiceNumber,
            ContractId: o.ContractId,
            CustomerCode: inv.CustomerCodeSnapshot,
            CustomerName: inv.CustomerNameSnapshot,
            OrderCode: o.OrderCode,
            OrderType: o.OrderType,
            Status: o.Status,
            ProposedBy: o.ProposedBy,
            ApprovedBy: o.ApprovedBy,
            ApprovedAt: o.ApprovedAt is DateTime approved ? DateTime.SpecifyKind(approved, DateTimeKind.Utc) : null,
            ExecutedBy: o.ExecutedBy,
            ExecutedAt: o.ExecutedAt,
            SealCode: o.SealCode,
            Note: o.Note,
            CreatedAt: o.CreatedAt);
}
