import React, { useCallback, useEffect, useState } from 'react';
import {
  Users,
  Zap,
  Receipt,
  CheckCircle2,
  AlertTriangle,
  Info,
  RefreshCw,
  ArrowUpRight,
  Award,
} from 'lucide-react';
import { invoke } from '../lib/bridge';
import { formatNumber, formatPeriod, formatVnd } from '../lib/format';
import {
  DashboardAlertDto,
  DashboardOverviewDto,
  TabKey,
  ToastItem,
} from '../lib/types';
import { PeriodPicker } from '../components/PeriodPicker';

interface DashboardViewProps {
  onNavigateTab: (tab: TabKey) => void;
  onToast: (toast: Omit<ToastItem, 'id'>) => void;
}

export const DashboardView: React.FC<DashboardViewProps> = ({
  onNavigateTab,
  onToast,
}) => {
  const [year, setYear] = useState(2026);
  const [month, setMonth] = useState(11);
  const [overview, setOverview] = useState<DashboardOverviewDto | null>(null);
  const [chartMode, setChartMode] = useState<'revenue' | 'kwh'>('revenue');
  const [hoveredIdx, setHoveredIdx] = useState<number | null>(null);
  const [loading, setLoading] = useState(false);

  const loadOverview = useCallback(async () => {
    setLoading(true);
    try {
      const data = await invoke<DashboardOverviewDto>('dashboard.overview', {
        year,
        month,
      });
      setOverview(data);
    } catch (err) {
      onToast({
        kind: 'error',
        title: 'Lỗi tải dữ liệu tổng quan',
        message: err instanceof Error ? err.message : String(err),
      });
    } finally {
      setLoading(false);
    }
  }, [year, month, onToast]);

  useEffect(() => {
    void loadOverview();
  }, [loadOverview]);

  const recordingRate =
    overview && overview.activeMeterCount > 0
      ? Math.min(
          100,
          Math.round((overview.recordedReadingCount / overview.activeMeterCount) * 100),
        )
      : 0;

  const collectionRate =
    overview && overview.totalReceivableVnd > 0
      ? Math.round((overview.totalCollectedVnd / overview.totalReceivableVnd) * 100)
      : overview && overview.issuedInvoiceCount > 0 && overview.unpaidInvoiceCount === 0
        ? 100
        : 0;

  const trend = overview?.monthlyTrend ?? [];
  const maxChartValue = Math.max(
    1,
    ...trend.map((pt) => (chartMode === 'revenue' ? pt.receivableVnd : pt.totalKwh)),
  );

  const renderAlertIcon = (alert: DashboardAlertDto) => {
    if (alert.severity === 'danger') {
      return <AlertTriangle className="w-4 h-4 text-[var(--danger-text)] shrink-0 mt-0.5" />;
    }
    if (alert.severity === 'warning') {
      return <AlertTriangle className="w-4 h-4 text-[var(--warning-text)] shrink-0 mt-0.5" />;
    }
    return <Info className="w-4 h-4 text-[var(--accent-text)] shrink-0 mt-0.5" />;
  };

  return (
    <div className="h-full flex flex-col gap-3.5 overflow-y-auto pr-1 animate-fade-in">
      {/* Header */}
      <div className="flex flex-wrap items-center justify-between gap-3 shrink-0">
        <div>
          <h1 className="text-[17px] font-semibold tracking-tight text-[var(--text-primary)]">
            00. Tổng quan điều hành chi nhánh
          </h1>
          <p className="text-[12px] text-[var(--text-muted)]">
            Theo dõi tiến độ ghi điện, doanh thu 6 tháng gần nhất và cảnh báo cần xử lý trong kỳ{' '}
            {formatPeriod(year, month)}.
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
            disabled={loading}
            onClick={() => void loadOverview()}
            className="h-8 px-3 rounded-lg text-[12.5px] font-medium flex items-center gap-1.5 bg-[var(--bg-surface)] hover:bg-[var(--bg-hover)] text-[var(--text-secondary)] border border-[var(--border)] cursor-pointer disabled:opacity-50"
          >
            <RefreshCw className={`w-3.5 h-3.5 ${loading ? 'animate-spin' : ''}`} />
            Tải lại
          </button>
        </div>
      </div>

      {/* 4 KPI Cards */}
      <div className="grid grid-cols-2 xl:grid-cols-4 gap-3 shrink-0">
        <div className="cosmic-panel p-3.5 rounded-xl bg-[var(--bg-surface)] border border-[var(--border)] space-y-2">
          <div className="flex items-center justify-between text-[11.5px] text-[var(--text-muted)]">
            <span>Hộ hoạt động &amp; Tiến độ ghi</span>
            <Users className="w-4 h-4 text-[var(--accent-text)]" />
          </div>
          <div className="flex items-baseline justify-between">
            <span className="text-[20px] font-mono font-bold tabular-nums text-[var(--text-primary)]">
              {overview?.recordedReadingCount ?? 0} / {overview?.activeMeterCount ?? 0}
            </span>
            <span className="text-[11.5px] font-mono text-[var(--accent-text)]">
              {recordingRate}%
            </span>
          </div>
          <div className="h-1.5 rounded-full bg-[var(--bg-elevated)] overflow-hidden">
            <div
              className="h-full bg-[var(--accent)] transition-all duration-300"
              style={{ width: `${recordingRate}%` }}
            />
          </div>
        </div>

        <div className="cosmic-panel p-3.5 rounded-xl bg-[var(--bg-surface)] border border-[var(--border)] space-y-1.5">
          <div className="flex items-center justify-between text-[11.5px] text-[var(--text-muted)]">
            <span>Tổng sản lượng điện kỳ</span>
            <Zap className="w-4 h-4 text-[var(--warning-text)]" />
          </div>
          <div className="text-[20px] font-mono font-bold tabular-nums text-[var(--text-primary)]">
            {formatNumber(overview?.totalKwh ?? 0)} kWh
          </div>
          <div className="text-[11.5px] text-[var(--text-muted)] tabular-nums">
            {overview?.draftReadingCount ?? 0} bản nháp · {overview?.issuedInvoiceCount ?? 0} đã phát hành
          </div>
        </div>

        <div className="cosmic-panel p-3.5 rounded-xl bg-[var(--bg-surface)] border border-[var(--border)] space-y-1.5">
          <div className="flex items-center justify-between text-[11.5px] text-[var(--text-muted)]">
            <span>Tổng phải thu kỳ {formatPeriod(year, month)}</span>
            <Receipt className="w-4 h-4 text-[var(--accent-text)]" />
          </div>
          <div className="text-[20px] font-mono font-bold tabular-nums text-[var(--text-primary)]">
            {formatVnd(overview?.totalReceivableVnd ?? 0)}
          </div>
          <div className="text-[11.5px] text-[var(--text-muted)] tabular-nums">
            {overview?.issuedInvoiceCount ?? 0} hóa đơn đã chốt
          </div>
        </div>

        <div className="cosmic-panel p-3.5 rounded-xl bg-[var(--bg-surface)] border border-[var(--border)] space-y-2">
          <div className="flex items-center justify-between text-[11.5px] text-[var(--text-muted)]">
            <span>Đã thu / Còn nợ</span>
            <CheckCircle2 className="w-4 h-4 text-[var(--success-text)]" />
          </div>
          <div className="flex items-baseline justify-between gap-2">
            <span className="text-[17px] font-mono font-bold tabular-nums text-[var(--success-text)] truncate">
              {formatVnd(overview?.totalCollectedVnd ?? 0)}
            </span>
            <span className="text-[11.5px] font-mono text-[var(--danger-text)] tabular-nums shrink-0">
              Nợ: {formatVnd(overview?.totalRemainingVnd ?? 0)}
            </span>
          </div>
          <div className="h-1.5 rounded-full bg-[var(--bg-elevated)] overflow-hidden">
            <div
              className="h-full bg-[var(--success)] transition-all duration-300"
              style={{ width: `${collectionRate}%` }}
            />
          </div>
        </div>
      </div>

      {/* Main Chart + Alerts */}
      <div className="grid grid-cols-1 lg:grid-cols-12 gap-3.5 min-h-[290px]">
        {/* 6-Month Trend SVG Bar Chart */}
        <div className="cosmic-panel lg:col-span-7 rounded-xl bg-[var(--bg-surface)] border border-[var(--border)] p-4 flex flex-col">
          <div className="flex flex-wrap items-center justify-between gap-2 mb-3">
            <div>
              <h2 className="text-[13.5px] font-semibold text-[var(--text-primary)]">
                Xu hướng 6 kỳ gần nhất
              </h2>
              <p className="text-[11.5px] text-[var(--text-muted)]">
                {chartMode === 'revenue'
                  ? 'So sánh tổng phải thu (mờ) và đã thu (xanh ngọc) theo hóa đơn phát hành'
                  : 'Sản lượng điện tiêu thụ (kWh) theo hóa đơn phát hành'}
              </p>
            </div>

            <div className="inline-flex p-0.5 rounded-lg bg-[var(--bg-elevated)] border border-[var(--border)]">
              <button
                type="button"
                onClick={() => setChartMode('revenue')}
                className={`px-2.5 h-6.5 rounded-md text-[11.5px] font-medium cursor-pointer transition-colors ${
                  chartMode === 'revenue'
                    ? 'bg-[var(--accent)] text-white'
                    : 'text-[var(--text-secondary)] hover:text-[var(--text-primary)]'
                }`}
              >
                Doanh thu (đ)
              </button>
              <button
                type="button"
                onClick={() => setChartMode('kwh')}
                className={`px-2.5 h-6.5 rounded-md text-[11.5px] font-medium cursor-pointer transition-colors ${
                  chartMode === 'kwh'
                    ? 'bg-[var(--accent)] text-white'
                    : 'text-[var(--text-secondary)] hover:text-[var(--text-primary)]'
                }`}
              >
                Sản lượng (kWh)
              </button>
            </div>
          </div>

          <div className="flex-1 flex flex-col justify-end min-h-[200px]">
            <div className="grid grid-cols-6 gap-3 items-end h-[185px] pt-6 px-2 border-b border-[var(--border)] relative">
              {trend.map((pt, idx) => {
                const value = chartMode === 'revenue' ? pt.receivableVnd : pt.totalKwh;
                const heightPct = value > 0 ? Math.max(6, Math.round((value / maxChartValue) * 100)) : 2;
                const collectedPct =
                  chartMode === 'revenue' && pt.receivableVnd > 0
                    ? Math.round((pt.collectedVnd / pt.receivableVnd) * 100)
                    : 0;
                const isSelectedPeriod = pt.year === year && pt.month === month;

                return (
                  <div
                    key={pt.label}
                    onMouseEnter={() => setHoveredIdx(idx)}
                    onMouseLeave={() => setHoveredIdx(null)}
                    onClick={() => {
                      setYear(pt.year);
                      setMonth(pt.month);
                    }}
                    className="h-full flex flex-col justify-end items-center group cursor-pointer relative"
                  >
                    {hoveredIdx === idx && (
                      <div className="absolute -top-2 z-20 px-2.5 py-1.5 rounded-lg bg-[var(--bg-elevated)] border border-[var(--border-strong)] shadow-lg text-[11px] whitespace-nowrap pointer-events-none">
                        <div className="font-semibold text-[var(--text-primary)]">
                          Kỳ {pt.label} ({pt.invoiceCount} HĐ)
                        </div>
                        {chartMode === 'revenue' ? (
                          <>
                            <div className="text-[var(--accent-text)] font-mono">
                              Phải thu: {formatVnd(pt.receivableVnd)}
                            </div>
                            <div className="text-[var(--success-text)] font-mono">
                              Đã thu: {formatVnd(pt.collectedVnd)}
                            </div>
                          </>
                        ) : (
                          <div className="text-[var(--warning-text)] font-mono">
                            {formatNumber(pt.totalKwh)} kWh
                          </div>
                        )}
                      </div>
                    )}

                    <div
                      className={`w-full max-w-[44px] rounded-t-md relative overflow-hidden transition-all duration-300 ${
                        value === 0
                          ? 'bg-[var(--bg-elevated)]'
                          : chartMode === 'revenue'
                            ? isSelectedPeriod
                              ? 'bg-blue-500/35 border border-blue-400/50'
                              : 'bg-blue-500/20 group-hover:bg-blue-500/35'
                            : isSelectedPeriod
                              ? 'bg-amber-500/80'
                              : 'bg-amber-500/55 group-hover:bg-amber-500/80'
                      }`}
                      style={{ height: `${heightPct}%` }}
                    >
                      {chartMode === 'revenue' && pt.collectedVnd > 0 && (
                        <div
                          className="absolute bottom-0 left-0 right-0 bg-emerald-500/85 transition-all duration-300"
                          style={{ height: `${collectedPct}%` }}
                        />
                      )}
                    </div>
                  </div>
                );
              })}
            </div>
            <div className="grid grid-cols-6 gap-3 px-2 pt-2 text-center">
              {trend.map((pt) => {
                const active = pt.year === year && pt.month === month;
                return (
                  <span
                    key={pt.label}
                    className={`text-[11px] font-mono tabular-nums ${
                      active
                        ? 'font-bold text-[var(--accent-text)]'
                        : 'text-[var(--text-muted)]'
                    }`}
                  >
                    {pt.label}
                  </span>
                );
              })}
            </div>
          </div>
        </div>

        {/* Alerts & Action Queue */}
        <div className="cosmic-panel lg:col-span-5 rounded-xl bg-[var(--bg-surface)] border border-[var(--border)] flex flex-col overflow-hidden">
          <div className="px-4 py-3 border-b border-[var(--border)] bg-[var(--bg-elevated)] flex items-center justify-between">
            <h2 className="text-[13.5px] font-semibold text-[var(--text-primary)]">
              Cảnh báo &amp; Việc cần xử lý
            </h2>
            <span className="text-[11px] font-mono px-2 py-0.5 rounded-full bg-[var(--bg-surface)] text-[var(--text-secondary)] border border-[var(--border)]">
              {overview?.alerts.length ?? 0}
            </span>
          </div>

          <div className="flex-1 overflow-y-auto p-3 space-y-2">
            {!overview || overview.alerts.length === 0 ? (
              <div className="h-full flex flex-col items-center justify-center py-8 text-center text-[var(--text-muted)] gap-1.5">
                <CheckCircle2 className="w-6 h-6 text-[var(--success-text)] opacity-80" />
                <span className="text-[12.5px] font-medium text-[var(--text-primary)]">
                  Kỳ {formatPeriod(year, month)} đã hoàn tất!
                </span>
                <span className="text-[11.5px]">
                  Không có chỉ số chờ ghi, hóa đơn nháp hay công nợ tồn đọng.
                </span>
              </div>
            ) : (
              overview.alerts.map((alert, idx) => (
                <button
                  key={`${alert.kind}_${idx}`}
                  type="button"
                  onClick={() => onNavigateTab(alert.targetTab)}
                  className="w-full text-left p-3 rounded-lg bg-[var(--bg-elevated)] hover:bg-[var(--bg-hover)] border border-[var(--border)] transition-colors flex items-start gap-2.5 cursor-pointer group"
                >
                  {renderAlertIcon(alert)}
                  <div className="flex-1 min-w-0">
                    <div className="text-[12.5px] font-semibold text-[var(--text-primary)]">
                      {alert.title}
                    </div>
                    <div className="text-[11.5px] text-[var(--text-muted)] mt-0.5 leading-snug">
                      {alert.description}
                    </div>
                  </div>
                  <ArrowUpRight className="w-3.5 h-3.5 text-[var(--text-muted)] group-hover:text-[var(--accent-text)] shrink-0 mt-0.5" />
                </button>
              ))
            )}
          </div>
        </div>
      </div>

      {/* Top 5 Consumers */}
      <div className="cosmic-panel rounded-xl bg-[var(--bg-surface)] border border-[var(--border)] overflow-hidden shrink-0">
        <div className="px-4 py-2.5 border-b border-[var(--border)] bg-[var(--bg-elevated)] flex items-center justify-between">
          <div className="flex items-center gap-2">
            <Award className="w-4 h-4 text-[var(--warning-text)]" />
            <h2 className="text-[13px] font-semibold text-[var(--text-primary)]">
              Top hộ tiêu thụ điện cao nhất kỳ {formatPeriod(year, month)}
            </h2>
          </div>
          <button
            type="button"
            onClick={() => onNavigateTab('reports')}
            className="text-[11.5px] text-[var(--accent-text)] hover:underline cursor-pointer"
          >
            Xem toàn bộ báo cáo →
          </button>
        </div>

        <table className="w-full border-collapse text-left text-[12.5px]">
          <thead className="border-b border-[var(--border)] text-[11px] uppercase tracking-wider text-[var(--text-muted)]">
            <tr>
              <th className="py-2 px-4">Hạng</th>
              <th className="py-2 px-4">Mã hộ</th>
              <th className="py-2 px-4">Khách hàng</th>
              <th className="py-2 px-4 text-right">Sản lượng</th>
              <th className="py-2 px-4 text-right">Thành tiền</th>
              <th className="py-2 px-4 text-center">Trạng thái</th>
            </tr>
          </thead>
          <tbody className="divide-y divide-[var(--border)] tabular-nums">
            {!overview || overview.topConsumers.length === 0 ? (
              <tr>
                <td colSpan={6} className="py-6 text-center text-[var(--text-muted)]">
                  Chưa có dữ liệu tiêu thụ được ghi nhận trong kỳ {formatPeriod(year, month)}.
                </td>
              </tr>
            ) : (
              overview.topConsumers.map((item, idx) => (
                <tr key={item.customerCode} className="hover:bg-[var(--bg-hover)]">
                  <td className="py-2 px-4 font-mono text-[var(--text-muted)]">#{idx + 1}</td>
                  <td className="py-2 px-4 font-mono font-semibold text-[var(--accent-text)]">
                    {item.customerCode}
                  </td>
                  <td className="py-2 px-4 font-medium text-[var(--text-primary)]">
                    {item.customerName}
                  </td>
                  <td className="py-2 px-4 text-right font-mono font-semibold text-[var(--text-primary)]">
                    {formatNumber(item.consumptionKwh)} kWh
                  </td>
                  <td className="py-2 px-4 text-right font-mono text-[var(--text-primary)]">
                    {item.totalVnd !== null ? formatVnd(item.totalVnd) : 'Bản nháp'}
                  </td>
                  <td className="py-2 px-4 text-center">
                    {!item.isIssued ? (
                      <span className="px-2 py-0.5 rounded-full text-[11px] font-medium bg-[var(--warning-soft)] text-[var(--warning-text)]">
                        Nháp
                      </span>
                    ) : item.isPaid ? (
                      <span className="px-2 py-0.5 rounded-full text-[11px] font-medium bg-[var(--success-soft)] text-[var(--success-text)]">
                        Đã thu
                      </span>
                    ) : (
                      <span className="px-2 py-0.5 rounded-full text-[11px] font-medium bg-[var(--danger-soft)] text-[var(--danger-text)]">
                        Chưa thu
                      </span>
                    )}
                  </td>
                </tr>
              ))
            )}
          </tbody>
        </table>
      </div>
    </div>
  );
};
