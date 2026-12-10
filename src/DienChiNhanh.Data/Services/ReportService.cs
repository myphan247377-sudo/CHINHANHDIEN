using DienChiNhanh.Core.Billing;
using DienChiNhanh.Core.Entities;
using DienChiNhanh.Data.Models;
using Microsoft.EntityFrameworkCore;

namespace DienChiNhanh.Data.Services;

/// <summary>
/// Use case tổng hợp báo cáo sản lượng, phải thu, đã thu và còn nợ theo kỳ hóa đơn.
/// </summary>
public sealed class ReportService
{
    private readonly IDbContextFactory<AppDbContext> _contextFactory;

    public ReportService(IDbContextFactory<AppDbContext> contextFactory)
    {
        _contextFactory = contextFactory;
    }

    public async Task<PeriodReportDto> GetPeriodReportAsync(
        int year,
        int month,
        PeriodReportFilter filter = PeriodReportFilter.All,
        CancellationToken cancellationToken = default)
    {
        PeriodHelper.ValidatePeriod(year, month);
        await using var db = await _contextFactory.CreateDbContextAsync(cancellationToken);

        var invoices = await db.Invoices
            .AsNoTracking()
            .Include(i => i.Payment)
            .Where(i => i.PeriodYear == year &&
                        i.PeriodMonth == month &&
                        i.InvoiceStatus != InvoiceStatus.Draft &&
                        i.InvoiceStatus != InvoiceStatus.PendingTaxCode &&
                        i.InvoiceStatus != InvoiceStatus.Adjusted)
            .OrderBy(i => i.InvoiceNumber)
            .ToListAsync(cancellationToken);

        long totalKwh = 0;
        long totalReceivable = 0;
        long totalCollected = 0;
        var paidCount = 0;
        var unpaidCount = 0;
        var rows = new List<PeriodReportRowDto>();

        foreach (var inv in invoices)
        {
            var isPaid = inv.Payment is not null;
            var paidAmount = inv.Payment?.AmountVnd ?? 0;

            totalKwh += inv.ConsumptionKwh;
            totalReceivable += inv.TotalVnd;
            totalCollected += paidAmount;

            if (isPaid) paidCount++;
            else unpaidCount++;

            var includeRow = filter switch
            {
                PeriodReportFilter.Paid => isPaid,
                PeriodReportFilter.Unpaid => !isPaid,
                _ => true
            };

            if (includeRow)
            {
                rows.Add(new PeriodReportRowDto(
                    InvoiceId: inv.Id,
                    InvoiceNumber: inv.InvoiceNumber,
                    CustomerCode: inv.CustomerCodeSnapshot,
                    CustomerName: inv.CustomerNameSnapshot,
                    MeterSerialNumber: inv.MeterSerialSnapshot,
                    OldIndex: inv.OldIndex,
                    NewIndex: inv.NewIndex,
                    ConsumptionKwh: inv.ConsumptionKwh,
                    TotalVnd: inv.TotalVnd,
                    IsPaid: isPaid,
                    PaidAmountVnd: paidAmount,
                    PaidAt: inv.Payment?.PaidAt,
                    IssuedAt: inv.IssuedAt));
            }
        }

        return new PeriodReportDto(
            Year: year,
            Month: month,
            TotalKwh: totalKwh,
            TotalReceivableVnd: totalReceivable,
            TotalCollectedVnd: totalCollected,
            TotalRemainingVnd: totalReceivable - totalCollected,
            InvoiceCount: invoices.Count,
            PaidCount: paidCount,
            UnpaidCount: unpaidCount,
            Rows: rows);
    }
}
