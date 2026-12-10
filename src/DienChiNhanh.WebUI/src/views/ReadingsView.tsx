import React, { useCallback, useEffect, useMemo, useState } from 'react';
import {
  Search,
  RefreshCw,
  Save,
  ArrowRight,
  Lock,
  AlertTriangle,
  CheckCircle2,
  FileEdit,
  Loader2,
  Download,
  Upload,
  Camera,
} from 'lucide-react';
import { BridgeError, invoke } from '../lib/bridge';
import { formatNumber, formatPeriod } from '../lib/format';
import {
  ExportCsvResult,
  InvoiceFocusNav,
  PickAndOcrResponse,
  ReadingEntryDto,
  ReadingImportResultDto,
  SaveDraftReadingResult,
  ToastItem,
  UserRole,
} from '../lib/types';
import { PeriodPicker } from '../components/PeriodPicker';

interface ReadingsViewProps {
  userRole: UserRole;
  onOpenInvoice: (nav: InvoiceFocusNav) => void;
  onToast: (toast: Omit<ToastItem, 'id'>) => void;
}

export const ReadingsView: React.FC<ReadingsViewProps> = ({
  userRole,
  onOpenInvoice,
  onToast,
}) => {
  const canWrite = userRole === 'Admin' || userRole === 'MeterReader';

  const [year, setYear] = useState(2026);
  const [month, setMonth] = useState(11);
  const [searchText, setSearchText] = useState('');
  const [entries, setEntries] = useState<ReadingEntryDto[]>([]);
  const [selectedMeterId, setSelectedMeterId] = useState<number | null>(null);
  const [newIndexInput, setNewIndexInput] = useState('');
  const [inputError, setInputError] = useState<string | null>(null);
  const [importSummary, setImportSummary] = useState<ReadingImportResultDto | null>(null);
  const [ocrState, setOcrState] = useState<PickAndOcrResponse | null>(null);
  const [ocrScanning, setOcrScanning] = useState(false);
  const [loading, setLoading] = useState(false);
  const [saving, setSaving] = useState(false);

  const selectedEntry = useMemo(
    () => entries.find((e) => e.meterId === selectedMeterId) ?? null,
    [entries, selectedMeterId],
  );

  const loadEntries = useCallback(
    async (targetYear = year, targetMonth = month, keepMeterId?: number | null) => {
      setLoading(true);
      try {
        const list = await invoke<ReadingEntryDto[]>('readings.list', {
          year: targetYear,
          month: targetMonth,
          searchText,
        });
        setEntries(list);
        const preferred =
          keepMeterId !== undefined ? keepMeterId : selectedMeterId;
        const found =
          (preferred ? list.find((x) => x.meterId === preferred) : null) ??
          list[0] ??
          null;
        setSelectedMeterId(found?.meterId ?? null);
        setNewIndexInput(
          found?.newIndex !== null && found?.newIndex !== undefined
            ? String(found.newIndex)
            : '',
        );
        setInputError(null);
      } catch (err) {
        onToast({
          kind: 'error',
          title: 'Lỗi tải bảng ghi điện',
          message: err instanceof Error ? err.message : String(err),
        });
      } finally {
        setLoading(false);
      }
    },
    [year, month, searchText, selectedMeterId, onToast],
  );

  useEffect(() => {
    setImportSummary(null);
    void loadEntries(year, month, undefined);
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [year, month]);

  const handleSelectEntry = (entry: ReadingEntryDto) => {
    setSelectedMeterId(entry.meterId);
    setNewIndexInput(
      entry.newIndex !== null && entry.newIndex !== undefined
        ? String(entry.newIndex)
        : '',
    );
    setOcrState(null);
    setInputError(null);
  };

  const handleOcrScan = async () => {
    if (!selectedEntry || !canEdit || ocrScanning) return;
    setOcrScanning(true);
    setInputError(null);
    try {
      const res = await invoke<PickAndOcrResponse>('ai.pickAndOcrMeter', {
        oldIndex: selectedEntry.oldIndex,
        previousConsumptionKwh: null,
      });
      if (res.cancelled) return;
      setOcrState(res);
      if (res.result?.detectedIndex !== null && res.result?.detectedIndex !== undefined) {
        setNewIndexInput(String(res.result.detectedIndex));
        onToast({
          kind: res.result.isSuspicious ? 'info' : 'success',
          message: res.result.explanation,
        });
      } else {
        onToast({
          kind: 'info',
          message: res.result?.explanation ?? 'Chưa trích xuất được số từ ảnh.',
        });
      }
    } catch (err) {
      onToast({
        kind: 'error',
        title: 'Không thể quét ảnh công tơ',
        message: err instanceof Error ? err.message : String(err),
      });
    } finally {
      setOcrScanning(false);
    }
  };

  const canEdit =
    canWrite &&
    selectedEntry !== null &&
    !selectedEntry.blockingReason &&
    selectedEntry.status !== 'Issued' &&
    !saving;

  const canOpenInvoice =
    selectedEntry !== null && selectedEntry.readingId !== null && !saving;

  const liveConsumption = useMemo(() => {
    if (selectedEntry?.oldIndex === null || selectedEntry?.oldIndex === undefined) {
      return { valid: false, text: '—', diff: null as number | null };
    }
    const trimmed = newIndexInput.trim();
    if (!trimmed || !/^\d+$/.test(trimmed)) {
      return { valid: false, text: '—', diff: null as number | null };
    }
    const parsed = Number(trimmed);
    const diff = parsed - selectedEntry.oldIndex;
    if (diff < 0) {
      return {
        valid: false,
        text: `Giảm ${formatNumber(Math.abs(diff))} kWh (không hợp lệ)`,
        diff,
      };
    }
    const carryover = selectedEntry.carryoverKwh || 0;
    const total = diff + carryover;
    return {
      valid: true,
      text:
        carryover > 0
          ? `${formatNumber(total)} kWh (${formatNumber(diff)} + ${formatNumber(carryover)})`
          : `${formatNumber(total)} kWh`,
      diff: total,
    };
  }, [selectedEntry, newIndexInput]);

  const counts = useMemo(() => {
    let unrecorded = 0;
    let draft = 0;
    let issued = 0;
    for (const item of entries) {
      if (item.status === 'Issued') issued++;
      else if (item.status === 'Draft') draft++;
      else unrecorded++;
    }
    return { total: entries.length, unrecorded, draft, issued };
  }, [entries]);

  const handleSaveDraft = async (e?: React.FormEvent) => {
    if (e) e.preventDefault();
    if (!selectedEntry || !canEdit) return;
    setInputError(null);

    const trimmed = newIndexInput.trim();
    const parsed = Number(trimmed);
    if (!trimmed || !/^\d+$/.test(trimmed) || !Number.isInteger(parsed) || parsed < 0) {
      setInputError('Chỉ số mới phải là số nguyên không âm (ví dụ: 1375).');
      return;
    }

    setSaving(true);
    try {
      const saved = await invoke<SaveDraftReadingResult>('readings.saveDraft', {
        meterId: selectedEntry.meterId,
        year,
        month,
        newIndex: parsed,
        expectedRowVersion: selectedEntry.rowVersion ?? null,
      });

      onToast({
        kind: 'success',
        message: `Đã lưu nháp hộ ${selectedEntry.customerCode}: ${formatNumber(saved.oldIndex)} → ${formatNumber(saved.newIndex)} (${formatNumber(saved.consumptionKwh)} kWh).`,
      });
      await loadEntries(year, month, selectedEntry.meterId);
    } catch (err) {
      const msg =
        err instanceof BridgeError
          ? err.message
          : err instanceof Error
            ? err.message
            : 'Lỗi khi lưu chỉ số.';
      setInputError(msg);
      onToast({ kind: 'error', message: msg });
    } finally {
      setSaving(false);
    }
  };

  const handleExportTemplate = async () => {
    try {
      const res = await invoke<ExportCsvResult>('readings.exportTemplateCsv', {
        year,
        month,
      });
      if (res.saved && res.filePath) {
        onToast({
          kind: 'success',
          title: 'Đã xuất tệp mẫu ghi điện CSV',
          message: `Điền cột ChiSoMoi trong Excel rồi bấm Nhập CSV/Excel (${res.filePath}).`,
        });
      }
    } catch (err) {
      onToast({
        kind: 'error',
        message: err instanceof Error ? err.message : String(err),
      });
    }
  };

  const handleImportCsv = async () => {
    if (!canWrite || saving) return;
    setSaving(true);
    try {
      const res = await invoke<ReadingImportResultDto>('readings.importCsv', {
        year,
        month,
      });
      if (res.cancelled) return;
      setImportSummary(res);
      onToast({
        kind: res.importedCount > 0 ? 'success' : 'error',
        title: `Nhập chỉ số CSV kỳ ${formatPeriod(year, month)}`,
        message: `Thành công ${res.importedCount} dòng · Bỏ qua ${res.skippedCount} dòng.`,
      });
      await loadEntries(year, month, selectedMeterId);
    } catch (err) {
      onToast({
        kind: 'error',
        title: 'Lỗi nhập CSV',
        message: err instanceof Error ? err.message : String(err),
      });
    } finally {
      setSaving(false);
    }
  };

  return (
    <div className="h-full flex flex-col gap-3.5 animate-fade-in">
      {/* Header */}
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div>
          <h1 className="text-[17px] font-semibold tracking-tight text-[var(--text-primary)]">
            2. Ghi chỉ số điện theo kỳ
          </h1>
          <p className="text-[12px] text-[var(--text-muted)]">
            Chỉ số cũ khóa chỉ đọc; hỗ trợ cộng dồn đổi công tơ giữa kỳ và nhập hàng loạt từ CSV/Excel.
          </p>
        </div>

        <div className="flex flex-wrap items-center gap-2">
          <PeriodPicker
            year={year}
            month={month}
            onChange={(y, m) => {
              setYear(y);
              setMonth(m);
            }}
          />
          {canWrite && (
            <>
              <button
                type="button"
                disabled={loading || saving}
                onClick={() => void handleExportTemplate()}
                className="h-8 px-3 rounded-lg text-[12.5px] font-medium flex items-center gap-1.5 bg-[var(--bg-surface)] hover:bg-[var(--bg-hover)] text-[var(--text-primary)] border border-[var(--border)] cursor-pointer disabled:opacity-50"
              >
                <Download className="w-3.5 h-3.5" />
                Tải mẫu CSV
              </button>
              <button
                type="button"
                disabled={loading || saving}
                onClick={() => void handleImportCsv()}
                className="h-8 px-3 rounded-lg text-[12.5px] font-semibold flex items-center gap-1.5 bg-[var(--accent)] hover:bg-[var(--accent-hover)] text-white cursor-pointer disabled:opacity-50"
              >
                <Upload className="w-3.5 h-3.5" />
                Nhập CSV/Excel
              </button>
            </>
          )}
          <button
            type="button"
            disabled={loading}
            onClick={() => void loadEntries(year, month, selectedMeterId)}
            className="h-8 px-3 rounded-lg text-[12.5px] font-medium flex items-center gap-1.5 bg-[var(--bg-surface)] hover:bg-[var(--bg-hover)] text-[var(--text-secondary)] hover:text-[var(--text-primary)] border border-[var(--border)] transition-colors cursor-pointer disabled:opacity-50"
          >
            <RefreshCw className={`w-3.5 h-3.5 ${loading ? 'animate-spin' : ''}`} />
            Tải lại
          </button>
        </div>
      </div>

      {importSummary && importSummary.errors.length > 0 && (
        <div className="p-3 rounded-xl bg-[var(--warning-soft)] border border-[var(--warning)]/30 text-[12px] text-[var(--warning-text)] space-y-1">
          <div className="flex items-center justify-between font-semibold">
            <span>
              Kết quả nhập CSV: {importSummary.importedCount} thành công, {importSummary.skippedCount} dòng lỗi
            </span>
            <button
              type="button"
              onClick={() => setImportSummary(null)}
              className="underline cursor-pointer text-[11px]"
            >
              Ẩn chi tiết
            </button>
          </div>
          <div className="max-h-20 overflow-y-auto space-y-0.5 text-[11.5px]">
            {importSummary.errors.map((err, i) => (
              <div key={i}>
                Dòng {err.lineNumber} ({err.identifier}): {err.message}
              </div>
            ))}
          </div>
        </div>
      )}

      {/* Search & Status Pills */}
      <div className="flex flex-wrap items-center gap-2.5">
        <form
          onSubmit={(e) => {
            e.preventDefault();
            void loadEntries(year, month, selectedMeterId);
          }}
          className="relative flex-1 min-w-[220px] max-w-[340px]"
        >
          <Search className="w-3.5 h-3.5 text-[var(--text-muted)] absolute left-3 top-1/2 -translate-y-1/2 pointer-events-none" />
          <input
            type="text"
            value={searchText}
            onChange={(e) => setSearchText(e.target.value)}
            placeholder="Tìm mã hộ, tên chủ hộ, số sê-ri..."
            className="w-full h-8 pl-8.5 pr-3 rounded-lg bg-[var(--bg-surface)] border border-[var(--border)] focus:border-[var(--accent)] text-[12.5px] text-[var(--text-primary)] placeholder:text-[var(--text-muted)] outline-none"
          />
        </form>

        <button
          type="button"
          onClick={() => void loadEntries(year, month, selectedMeterId)}
          className="h-8 px-3 rounded-lg text-[12.5px] font-medium bg-[var(--bg-elevated)] hover:bg-[var(--bg-hover)] text-[var(--text-primary)] border border-[var(--border)] cursor-pointer"
        >
          Tìm kiếm
        </button>

        <div className="ml-auto flex flex-wrap items-center gap-1.5 text-[11.5px] tabular-nums">
          <span className="px-2.5 py-1 rounded-md bg-[var(--bg-surface)] border border-[var(--border)] text-[var(--text-secondary)]">
            Tổng: <strong className="text-[var(--text-primary)]">{counts.total}</strong>
          </span>
          <span className="px-2.5 py-1 rounded-md bg-[var(--bg-surface)] border border-[var(--border)] text-[var(--text-muted)]">
            Chưa ghi: <strong className="text-[var(--text-primary)]">{counts.unrecorded}</strong>
          </span>
          <span className="px-2.5 py-1 rounded-md bg-[var(--warning-soft)] text-[var(--warning-text)]">
            Bản nháp: <strong>{counts.draft}</strong>
          </span>
          <span className="px-2.5 py-1 rounded-md bg-[var(--success-soft)] text-[var(--success-text)]">
            Đã phát hành: <strong>{counts.issued}</strong>
          </span>
        </div>
      </div>

      {/* Split Panel */}
      <div className="flex-1 min-h-0 grid grid-cols-1 lg:grid-cols-12 gap-3.5">
        {/* Table */}
        <div className="cosmic-panel lg:col-span-7 flex flex-col min-h-0 rounded-xl bg-[var(--bg-surface)] border border-[var(--border)] overflow-hidden">
          <div className="overflow-auto flex-1">
            <table className="w-full border-collapse text-left">
              <thead className="sticky top-0 z-10 bg-[var(--bg-elevated)] border-b border-[var(--border)] text-[11px] font-semibold uppercase tracking-wider text-[var(--text-muted)]">
                <tr>
                  <th className="py-2.5 px-3">Mã hộ</th>
                  <th className="py-2.5 px-3">Khách hàng / Công tơ</th>
                  <th className="py-2.5 px-3 text-right">Chỉ số cũ</th>
                  <th className="py-2.5 px-3 text-right">Chỉ số mới</th>
                  <th className="py-2.5 px-3 text-right">Tiêu thụ</th>
                  <th className="py-2.5 px-3 text-center">Trạng thái</th>
                </tr>
              </thead>
              <tbody className="divide-y divide-[var(--border)] text-[12.5px] selectable">
                {entries.length === 0 ? (
                  <tr>
                    <td colSpan={6} className="py-14 text-center text-[var(--text-muted)]">
                      {loading
                        ? 'Đang tải dữ liệu kỳ ghi...'
                        : `Không có công tơ phù hợp trong kỳ ${formatPeriod(year, month)}.`}
                    </td>
                  </tr>
                ) : (
                  entries.map((row) => {
                    const isSelected = row.meterId === selectedMeterId;
                    return (
                      <tr
                        key={row.meterId}
                        onClick={() => handleSelectEntry(row)}
                        className={`cursor-pointer transition-colors ${
                          isSelected ? 'bg-[var(--accent-soft)]' : 'hover:bg-[var(--bg-hover)]'
                        }`}
                      >
                        <td className="py-2.5 px-3 font-mono font-semibold text-[var(--accent-text)]">
                          {row.customerCode}
                        </td>
                        <td className="py-2.5 px-3">
                          <div className="font-medium text-[var(--text-primary)] truncate max-w-[180px]">
                            {row.customerName}
                          </div>
                          <div className="text-[11px] font-mono text-[var(--text-muted)]">
                            {row.meterSerialNumber}
                            {row.carryoverKwh > 0 && (
                              <span className="ml-1.5 text-[var(--accent-text)]">
                                (+{formatNumber(row.carryoverKwh)} kWh cũ)
                              </span>
                            )}
                          </div>
                        </td>
                        <td className="py-2.5 px-3 text-right font-mono tabular-nums text-[var(--text-secondary)]">
                          {formatNumber(row.oldIndex)}
                        </td>
                        <td className="py-2.5 px-3 text-right font-mono tabular-nums text-[var(--text-primary)] font-medium">
                          {formatNumber(row.newIndex)}
                        </td>
                        <td className="py-2.5 px-3 text-right font-mono tabular-nums text-[var(--text-primary)]">
                          {row.consumptionKwh !== null
                            ? `${formatNumber(row.consumptionKwh)} kWh`
                            : '—'}
                        </td>
                        <td className="py-2.5 px-3 text-center">
                          {row.blockingReason ? (
                            <span className="inline-flex items-center gap-1 px-2 py-0.5 rounded-full text-[11px] font-medium bg-[var(--danger-soft)] text-[var(--danger-text)]">
                              Chờ kỳ trước
                            </span>
                          ) : row.status === 'Issued' ? (
                            <span className="inline-flex items-center gap-1 px-2 py-0.5 rounded-full text-[11px] font-medium bg-[var(--success-soft)] text-[var(--success-text)]">
                              <CheckCircle2 className="w-3 h-3" /> Đã phát hành
                            </span>
                          ) : row.status === 'Draft' ? (
                            <span className="inline-flex items-center gap-1 px-2 py-0.5 rounded-full text-[11px] font-medium bg-[var(--warning-soft)] text-[var(--warning-text)]">
                              <FileEdit className="w-3 h-3" /> Bản nháp
                            </span>
                          ) : (
                            <span className="inline-flex items-center px-2 py-0.5 rounded-full text-[11px] font-medium bg-[var(--bg-elevated)] text-[var(--text-muted)]">
                              Chưa ghi
                            </span>
                          )}
                        </td>
                      </tr>
                    );
                  })
                )}
              </tbody>
            </table>
          </div>
        </div>

        {/* Right Entry Card */}
        <div className="cosmic-panel lg:col-span-5 flex flex-col min-h-0 rounded-xl bg-[var(--bg-surface)] border border-[var(--border)] overflow-hidden">
          {!selectedEntry ? (
            <div className="flex-1 flex items-center justify-center p-8 text-center text-[var(--text-muted)]">
              Chọn một hộ khách hàng ở danh sách bên trái để ghi chỉ số điện.
            </div>
          ) : (
            <form onSubmit={(e) => void handleSaveDraft(e)} className="flex-1 flex flex-col overflow-y-auto">
              <div className="px-4 py-3 border-b border-[var(--border)] bg-[var(--bg-elevated)] flex items-center justify-between">
                <div>
                  <div className="flex items-center gap-2">
                    <span className="font-mono text-[12px] font-bold px-2 py-0.5 rounded bg-[var(--accent-soft)] text-[var(--accent-text)]">
                      {selectedEntry.customerCode}
                    </span>
                    <span className="text-[14px] font-semibold text-[var(--text-primary)]">
                      {selectedEntry.customerName}
                    </span>
                    <span className="text-[11px] px-1.5 py-0.5 rounded bg-[var(--bg-surface)] border border-[var(--border)] text-[var(--text-muted)]">
                      {selectedEntry.customerType === 'Business' ? 'Kinh doanh' : 'Sinh hoạt'}
                    </span>
                  </div>
                  <div className="text-[11.5px] text-[var(--text-muted)] mt-0.5">
                    Công tơ <span className="font-mono">{selectedEntry.meterSerialNumber}</span> · Kỳ{' '}
                    {formatPeriod(year, month)}
                  </div>
                </div>
              </div>

              <div className="p-4 space-y-4 flex-1">
                {selectedEntry.carryoverKwh > 0 && (
                  <div className="p-3 rounded-lg bg-[var(--accent-soft)] border border-[var(--accent)]/30 text-[12px] text-[var(--accent-text)]">
                    Đổi công tơ giữa kỳ: đã cộng dồn sẵn{' '}
                    <strong>+{formatNumber(selectedEntry.carryoverKwh)} kWh</strong> từ công tơ cũ vào sản lượng kỳ này.
                  </div>
                )}

                {selectedEntry.blockingReason && (
                  <div className="p-3 rounded-lg bg-[var(--danger-soft)] border border-[var(--danger)]/30 flex items-start gap-2.5 text-[12.5px] text-[var(--danger-text)]">
                    <AlertTriangle className="w-4 h-4 shrink-0 mt-0.5" />
                    <span>{selectedEntry.blockingReason}</span>
                  </div>
                )}

                {selectedEntry.status === 'Issued' && (
                  <div className="p-3 rounded-lg bg-[var(--success-soft)] border border-[var(--success)]/30 flex items-start gap-2.5 text-[12.5px] text-[var(--success-text)]">
                    <Lock className="w-4 h-4 shrink-0 mt-0.5" />
                    <span>
                      Chỉ số kỳ này đã phát hành hóa đơn và bị khóa để bảo toàn số liệu đối chiếu.
                    </span>
                  </div>
                )}

                <div className="grid grid-cols-2 gap-3">
                  <div className="p-3 rounded-xl bg-[var(--bg-elevated)] border border-[var(--border)]">
                    <div className="text-[11px] font-medium uppercase tracking-wider text-[var(--text-muted)]">
                      Chỉ số cũ (Chỉ đọc)
                    </div>
                    <div className="mt-1.5 text-[20px] font-mono font-bold tabular-nums text-[var(--text-primary)]">
                      {selectedEntry.oldIndex !== null
                        ? formatNumber(selectedEntry.oldIndex)
                        : 'Chưa xác định'}
                    </div>
                    <div className="text-[11px] text-[var(--text-muted)]">kWh</div>
                  </div>

                  <div className="p-3 rounded-xl bg-[var(--bg-elevated)] border border-[var(--border)]">
                    <div className="flex items-center justify-between gap-2">
                      <label
                        htmlFor="newIndexInput"
                        className="block text-[11px] font-medium uppercase tracking-wider text-[var(--text-muted)]"
                      >
                        Chỉ số mới (kWh)
                      </label>
                      {canEdit && (
                        <button
                          type="button"
                          disabled={ocrScanning}
                          onClick={() => void handleOcrScan()}
                          title="Chọn ảnh chụp mặt công tơ để AI/OCR đọc chỉ số tự động"
                          className="inline-flex items-center gap-1 px-2 py-0.5 rounded text-[10.5px] font-medium bg-[var(--accent-soft)] text-[var(--accent-text)] border border-[var(--accent)]/30 hover:opacity-90 cursor-pointer disabled:opacity-50"
                        >
                          {ocrScanning ? (
                            <Loader2 className="w-3 h-3 animate-spin" />
                          ) : (
                            <Camera className="w-3 h-3" />
                          )}
                          Quét ảnh AI
                        </button>
                      )}
                    </div>
                    <input
                      id="newIndexInput"
                      type="text"
                      inputMode="numeric"
                      disabled={!canEdit}
                      value={newIndexInput}
                      onChange={(e) => {
                        setNewIndexInput(e.target.value);
                        setInputError(null);
                      }}
                      placeholder="Nhập số..."
                      className="mt-1 w-full h-9 px-2.5 rounded-lg bg-[var(--bg-input)] border border-[var(--border-strong)] focus:border-[var(--accent)] text-[18px] font-mono font-bold tabular-nums text-[var(--text-primary)] outline-none disabled:opacity-50"
                    />
                  </div>
                </div>

                {ocrState && ocrState.result && (
                  <div
                    className={`p-3 rounded-xl border flex items-start gap-3 text-[12px] ${
                      ocrState.result.isSuspicious
                        ? 'bg-[var(--warning-soft)] border-[var(--warning)]/40 text-[var(--warning-text)]'
                        : 'bg-[var(--success-soft)] border-[var(--success)]/30 text-[var(--success-text)]'
                    }`}
                  >
                    {ocrState.previewDataUrl && (
                      <img
                        src={ocrState.previewDataUrl}
                        alt={ocrState.fileName ?? 'Ảnh công tơ'}
                        className="w-14 h-14 rounded-lg object-cover border border-black/20 shrink-0"
                      />
                    )}
                    <div className="min-w-0 space-y-1">
                      <div className="font-semibold">
                        OCR ({ocrState.result.engineMode}):{' '}
                        {ocrState.result.detectedIndex !== null
                          ? `${formatNumber(ocrState.result.detectedIndex)} kWh (${Math.round(ocrState.result.confidence * 100)}%)`
                          : 'Chưa đọc được số'}
                      </div>
                      <div className="text-[11.5px] opacity-90">{ocrState.result.explanation}</div>
                      {ocrState.result.anomalyWarning && (
                        <div className="text-[11.5px] font-semibold">
                          Cảnh báo: {ocrState.result.anomalyWarning}
                        </div>
                      )}
                    </div>
                  </div>
                )}

                <div className="p-3.5 rounded-xl bg-[var(--bg-canvas)] border border-[var(--border)] flex items-center justify-between gap-2">
                  <div>
                    <div className="text-[11.5px] text-[var(--text-muted)]">
                      Sản lượng tiêu thụ vừa tính
                    </div>
                    <div className="text-[11px] text-[var(--text-muted)]">
                      {selectedEntry.carryoverKwh > 0
                        ? '(Chỉ số mới − Chỉ số cũ) + Công tơ cũ'
                        : 'Công thức: Chỉ số mới − Chỉ số cũ'}
                    </div>
                  </div>
                  <div
                    className={`text-[18px] font-mono font-bold tabular-nums text-right ${
                      liveConsumption.diff !== null && liveConsumption.diff < 0
                        ? 'text-[var(--danger-text)]'
                        : 'text-[var(--accent-text)]'
                    }`}
                  >
                    {liveConsumption.text}
                  </div>
                </div>

                {inputError && (
                  <div className="p-2.5 rounded-lg bg-[var(--danger-soft)] border border-[var(--danger)]/30 text-[12px] text-[var(--danger-text)]">
                    {inputError}
                  </div>
                )}
              </div>

              <div className="p-4 pt-3 border-t border-[var(--border)] bg-[var(--bg-elevated)] flex flex-wrap items-center justify-between gap-2">
                {canWrite && (
                  <button
                    type="submit"
                    disabled={!canEdit}
                    className="h-9 px-4 rounded-lg text-[12.5px] font-semibold bg-[var(--accent)] hover:bg-[var(--accent-hover)] text-white flex items-center gap-1.5 transition-colors cursor-pointer disabled:opacity-40 disabled:cursor-not-allowed"
                  >
                    {saving ? (
                      <Loader2 className="w-3.5 h-3.5 animate-spin" />
                    ) : (
                      <Save className="w-3.5 h-3.5" />
                    )}
                    Lưu nháp
                  </button>
                )}

                {(userRole === 'Admin' || userRole === 'BillingClerk') && (
                  <button
                    type="button"
                    disabled={!canOpenInvoice}
                    onClick={() =>
                      selectedEntry.readingId &&
                      onOpenInvoice({
                        year,
                        month,
                        readingId: selectedEntry.readingId,
                      })
                    }
                    className="ml-auto h-9 px-3.5 rounded-lg text-[12.5px] font-medium bg-[var(--bg-surface)] hover:bg-[var(--bg-hover)] text-[var(--text-primary)] border border-[var(--border-strong)] flex items-center gap-1.5 transition-colors cursor-pointer disabled:opacity-40 disabled:cursor-not-allowed"
                  >
                    Xem trước / Lập hóa đơn
                    <ArrowRight className="w-3.5 h-3.5" />
                  </button>
                )}
              </div>
            </form>
          )}
        </div>
      </div>
    </div>
  );
};
