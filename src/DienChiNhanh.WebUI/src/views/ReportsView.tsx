import React, { useCallback, useEffect, useState } from 'react';
import {
  RefreshCw,
  Printer,
  Zap,
  Receipt,
  CheckCircle2,
  AlertCircle,
  Download,
} from 'lucide-react';
import { invoke } from '../lib/bridge';
import {
  formatDateTime,
  formatNumber,
  formatPeriod,
  formatVnd,
} from '../lib/format';
import {
  ExportCsvResult,
  PeriodReportDto,
  PeriodReportFilter,
  ToastItem,
  VatAndDebtAgingReportDto,
} from '../lib/types';
import { PeriodPicker } from '../components/PeriodPicker';

interface ReportsViewProps {
  onToast: (toast: Omit<ToastItem, 'id'>) => void;
}

const REPORT_FILTERS: { key: PeriodReportFilter; label: string }[] = [
  { key: 'All', label: 'Tất cả hóa đơn' },
  { key: 'Paid', label: 'Đã thu' },
  { key: 'Unpaid', label: 'Chưa thu' },
];

export const ReportsView: React.FC<ReportsViewProps> = ({ onToast }) => {
  const [year, setYear] = useState(2026);
  const [month, setMonth] = useState(11);
  const [filter, setFilter] = useState<PeriodReportFilter>('All');
  const [report, setReport] = useState<PeriodReportDto | null>(null);
  const [vatAging, setVatAging] = useState<VatAndDebtAgingReportDto | null>(null);
  const [loading, setLoading] = useState(false);

  const loadReport = useCallback(async () => {
    setLoading(true);
    try {
      const [data, aging] = await Promise.all([
        invoke<PeriodReportDto>('reports.period', {
          year,
          month,
          filter,
        }),
        invoke<VatAndDebtAgingReportDto>('reports.vatAging', {
          year,
          month,
        }).catch(() => null),
      ]);
      setReport(data);
      setVatAging(aging);
    } catch (err) {
      onToast({
        kind: 'error',
        title: 'Lỗi tải báo cáo đối chiếu',
        message: err instanceof Error ? err.message : String(err),
      });
    } finally {
      setLoading(false);
    }
  }, [year, month, filter, onToast]);

  useEffect(() => {
    void loadReport();
  }, [loadReport]);

  const handlePrintRow = async (invoiceId: number) => {
    try {
      await invoke('invoices.printNative', { invoiceId });
    } catch (err) {
      onToast({
        kind: 'error',
        title: 'Không thể mở cửa sổ in A4',
        message: err instanceof Error ? err.message : String(err),
      });
    }
  };

  const handleExportCsv = async () => {
    try {
      const res = await invoke<ExportCsvResult>('reports.exportCsv', {
        year,
        month,
        filter,
      });
      if (res.saved && res.filePath) {
        onToast({
          kind: 'success',
          title: 'Xuất báo cáo CSV thành công',
          message: `Đã lưu tệp tại: ${res.filePath}`,
        });
      }
    } catch (err) {
      onToast({
        kind: 'error',
        title: 'Không thể xuất báo cáo CSV',
        message: err instanceof Error ? err.message : String(err),
      });
    }
  };

  const collectionRate =
    report && report.totalReceivableVnd > 0
      ? Math.round((report.totalCollectedVnd / report.totalReceivableVnd) * 100)
      : report && report.invoiceCount > 0 && report.unpaidCount === 0
        ? 100
        : 0;

  return (
    <div className="h-full flex flex-col gap-3.5 animate-fade-in">
      {/* Header */}
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div>
          <h1 className="text-[17px] font-semibold tracking-tight text-[var(--text-primary)]">
            6. Báo cáo đối chiếu theo kỳ
          </h1>
          <p className="text-[12px] text-[var(--text-muted)]">
            Tổng hợp sản lượng kWh, doanh thu phải thu, đã thu và dư nợ thực tế từ hóa đơn đã phát hành.
          </p>
        </div>

        <div className="flex items-center gap-2">
          <PeriodPicker
            year={year}
            month={month}
            onChange={(y, m) => {
              setYear(y);
              setMonth(m);
            }}
          />
          <button
            type="button"
            disabled={loading || !report || report.rows.length === 0}
            onClick={() => void handleExportCsv()}
            className="h-8 px-3 rounded-lg text-[12.5px] font-medium flex items-center gap-1.5 bg-[var(--bg-surface)] hover:bg-[var(--bg-hover)] text-[var(--text-primary)] border border-[var(--border-strong)] cursor-pointer disabled:opacity-45"
          >
            <Download className="w-3.5 h-3.5" />
            Xuất Excel (CSV)
          </button>
          <button
            type="button"
            disabled={loading}
            onClick={() => void loadReport()}
            className="h-8 px-3 rounded-lg text-[12.5px] font-medium flex items-center gap-1.5 bg-[var(--bg-surface)] hover:bg-[var(--bg-hover)] text-[var(--text-secondary)] border border-[var(--border)] cursor-pointer disabled:opacity-50"
          >
            <RefreshCw className={`w-3.5 h-3.5 ${loading ? 'animate-spin' : ''}`} />
            Tải lại
          </button>
        </div>
      </div>

      {/* KPI Cards */}
      <div className="grid grid-cols-2 lg:grid-cols-4 gap-3">
        <div className="cosmic-panel p-3.5 rounded-xl bg-[var(--bg-surface)] border border-[var(--border)]">
          <div className="flex items-center justify-between text-[11.5px] text-[var(--text-muted)]">
            <span>Tổng sản lượng</span>
            <Zap className="w-4 h-4 text-[var(--accent-text)]" />
          </div>
          <div className="mt-1.5 text-[20px] font-mono font-bold tabular-nums text-[var(--text-primary)]">
            {formatNumber(report?.totalKwh ?? 0)} kWh
          </div>
        </div>

        <div className="cosmic-panel p-3.5 rounded-xl bg-[var(--bg-surface)] border border-[var(--border)]">
          <div className="flex items-center justify-between text-[11.5px] text-[var(--text-muted)]">
            <span>Tổng phải thu</span>
            <Receipt className="w-4 h-4 text-[var(--accent-text)]" />
          </div>
          <div className="mt-1.5 text-[20px] font-mono font-bold tabular-nums text-[var(--text-primary)]">
            {formatVnd(report?.totalReceivableVnd ?? 0)}
          </div>
        </div>

        <div className="cosmic-panel p-3.5 rounded-xl bg-[var(--bg-surface)] border border-[var(--border)]">
          <div className="flex items-center justify-between text-[11.5px] text-[var(--text-muted)]">
            <span>Đã thu</span>
            <CheckCircle2 className="w-4 h-4 text-[var(--success-text)]" />
          </div>
          <div className="mt-1.5 text-[20px] font-mono font-bold tabular-nums text-[var(--success-text)]">
            {formatVnd(report?.totalCollectedVnd ?? 0)}
          </div>
        </div>

        <div className="cosmic-panel p-3.5 rounded-xl bg-[var(--bg-surface)] border border-[var(--border)]">
          <div className="flex items-center justify-between text-[11.5px] text-[var(--text-muted)]">
            <span>Còn nợ</span>
            <AlertCircle className="w-4 h-4 text-[var(--danger-text)]" />
          </div>
          <div className="mt-1.5 text-[20px] font-mono font-bold tabular-nums text-[var(--danger-text)]">
            {formatVnd(report?.totalRemainingVnd ?? 0)}
          </div>
        </div>
      </div>

      {/* VAT & Debt Aging Strip */}
      {vatAging && (
        <div className="cosmic-panel p-3 rounded-xl bg-[var(--bg-surface)] border border-[var(--border)] flex flex-wrap items-center justify-between gap-3 text-[12px]">
          <div className="flex flex-wrap items-center gap-4">
            <span>
              Doanh thu trước thuế: <strong className="font-mono">{formatVnd(vatAging.totalSubtotalVnd)}</strong>
            </span>
            <span>
              Thuế GTGT (VAT): <strong className="font-mono text-[var(--accent-text)]">{formatVnd(vatAging.totalVatVnd)}</strong>
            </span>
          </div>
          <div className="flex flex-wrap items-center gap-2">
            <span className="text-[var(--text-muted)]">Tuổi nợ chưa thu:</span>
            {vatAging.agingBuckets.map((b) => (
              <span
                key={b.bucketLabel}
                className="px-2 py-0.5 rounded-md bg-[var(--bg-elevated)] border border-[var(--border)] font-mono text-[11px]"
              >
                {b.bucketLabel}: <strong>{b.invoiceCount}</strong> ({formatVnd(b.totalVnd)})
              </span>
            ))}
          </div>
        </div>
      )}

      {/* Filter + Progress Strip */}
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div className="inline-flex p-0.5 rounded-lg bg-[var(--bg-surface)] border border-[var(--border)]">
          {REPORT_FILTERS.map((f) => (
            <button
              key={f.key}
              type="button"
              onClick={() => setFilter(f.key)}
              className={`px-3 h-7 rounded-md text-[12px] font-medium transition-colors cursor-pointer ${
                filter === f.key
                  ? 'bg-[var(--accent)] text-white'
                  : 'text-[var(--text-secondary)] hover:text-[var(--text-primary)]'
              }`}
            >
              {f.label}
            </button>
          ))}
        </div>

        <div className="flex items-center gap-3 text-[12px] text-[var(--text-secondary)] tabular-nums">
          <span>
            Kỳ {formatPeriod(year, month)}: <strong>{report?.invoiceCount ?? 0}</strong> hóa đơn (
            <span className="text-[var(--success-text)]">{report?.paidCount ?? 0} đã thu</span>,{' '}
            <span className="text-[var(--danger-text)]">{report?.unpaidCount ?? 0} chưa thu</span>)
          </span>
          <div className="hidden sm:flex items-center gap-2">
            <div className="w-24 h-1.5 rounded-full bg-[var(--bg-elevated)] overflow-hidden">
              <div
                className="h-full bg-[var(--success)] transition-all duration-300"
                style={{ width: `${collectionRate}%` }}
              />
            </div>
            <span className="font-mono text-[11.5px]">{collectionRate}%</span>
          </div>
        </div>
      </div>

      {/* Reconciliation Table */}
      <div className="cosmic-panel flex-1 min-h-0 rounded-xl bg-[var(--bg-surface)] border border-[var(--border)] overflow-hidden flex flex-col">
        <div className="overflow-auto flex-1">
          <table className="w-full border-collapse text-left">
            <thead className="sticky top-0 z-10 bg-[var(--bg-elevated)] border-b border-[var(--border)] text-[11px] font-semibold uppercase tracking-wider text-[var(--text-muted)]">
              <tr>
                <th className="py-2.5 px-3">Số phiếu</th>
                <th className="py-2.5 px-3">Khách hàng</th>
                <th className="py-2.5 px-3">Công tơ</th>
                <th className="py-2.5 px-3 text-right">Chỉ số</th>
                <th className="py-2.5 px-3 text-right">Sản lượng</th>
                <th className="py-2.5 px-3 text-right">Tổng tiền</th>
                <th className="py-2.5 px-3 text-center">Trạng thái</th>
                <th className="py-2.5 px-3 text-right">Ngày thu</th>
                <th className="py-2.5 px-3 text-right">In A4</th>
              </tr>
            </thead>
            <tbody className="divide-y divide-[var(--border)] text-[12.5px] selectable">
              {!report || report.rows.length === 0 ? (
                <tr>
                  <td colSpan={9} className="py-14 text-center text-[var(--text-muted)]">
                    {loading
                      ? 'Đang tổng hợp dữ liệu...'
                      : `Chưa có hóa đơn nào phù hợp trong kỳ ${formatPeriod(year, month)}.`}
                  </td>
                </tr>
              ) : (
                report.rows.map((row) => (
                  <tr key={row.invoiceId} className="hover:bg-[var(--bg-hover)] transition-colors">
                    <td className="py-2.5 px-3 font-mono font-semibold text-[var(--accent-text)]">
                      {row.invoiceNumber}
                    </td>
                    <td className="py-2.5 px-3">
                      <span className="font-mono text-[11.5px] text-[var(--text-muted)] mr-1.5">
                        {row.customerCode}
                      </span>
                      <span className="font-medium text-[var(--text-primary)]">
                        {row.customerName}
                      </span>
                    </td>
                    <td className="py-2.5 px-3 font-mono text-[var(--text-secondary)]">
                      {row.meterSerialNumber}
                    </td>
                    <td className="py-2.5 px-3 text-right font-mono tabular-nums text-[var(--text-secondary)]">
                      {formatNumber(row.oldIndex)} → {formatNumber(row.newIndex)}
                    </td>
                    <td className="py-2.5 px-3 text-right font-mono tabular-nums text-[var(--text-primary)]">
                      {formatNumber(row.consumptionKwh)} kWh
                    </td>
                    <td className="py-2.5 px-3 text-right font-mono font-semibold tabular-nums text-[var(--text-primary)]">
                      {formatVnd(row.totalVnd)}
                    </td>
                    <td className="py-2.5 px-3 text-center">
                      {row.isPaid ? (
                        <span className="inline-flex items-center px-2 py-0.5 rounded-full text-[11px] font-medium bg-[var(--success-soft)] text-[var(--success-text)]">
                          Đã thu
                        </span>
                      ) : (
                        <span className="inline-flex items-center px-2 py-0.5 rounded-full text-[11px] font-medium bg-[var(--danger-soft)] text-[var(--danger-text)]">
                          Chưa thu
                        </span>
                      )}
                    </td>
                    <td className="py-2.5 px-3 text-right font-mono text-[11.5px] tabular-nums text-[var(--text-muted)]">
                      {formatDateTime(row.paidAt)}
                    </td>
                    <td className="py-2.5 px-3 text-right">
                      <button
                        type="button"
                        onClick={() => void handlePrintRow(row.invoiceId)}
                        className="h-7 px-2.5 rounded-md text-[11.5px] font-medium bg-[var(--bg-elevated)] hover:bg-[var(--bg-hover)] text-[var(--text-primary)] border border-[var(--border)] inline-flex items-center gap-1 cursor-pointer"
                      >
                        <Printer className="w-3 h-3" /> In
                      </button>
                    </td>
                  </tr>
                ))
              )}
            </tbody>
          </table>
        </div>
      </div>
    </div>
  );
};
