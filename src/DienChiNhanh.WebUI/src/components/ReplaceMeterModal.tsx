import React, { useEffect, useState } from 'react';
import { RefreshCw, X, AlertCircle, Loader2, ArrowRight } from 'lucide-react';
import { invoke } from '../lib/bridge';
import { formatPeriod } from '../lib/format';
import { CustomerMeterDto, MeterReplacementDto, ToastItem } from '../lib/types';

interface ReplaceMeterModalProps {
  open: boolean;
  target: CustomerMeterDto | null;
  onClose: () => void;
  onSuccess: (replacement: MeterReplacementDto) => void;
  onToast: (toast: Omit<ToastItem, 'id'>) => void;
}

const MONTHS = [1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12];
const YEARS = [2024, 2025, 2026, 2027, 2028, 2029];

export const ReplaceMeterModal: React.FC<ReplaceMeterModalProps> = ({
  open,
  target,
  onClose,
  onSuccess,
  onToast,
}) => {
  const [periodMonth, setPeriodMonth] = useState(11);
  const [periodYear, setPeriodYear] = useState(2026);
  const [oldMeterFinalInput, setOldMeterFinalInput] = useState('');
  const [newMeterSerialNumber, setNewMeterSerialNumber] = useState('');
  const [newMeterInitialInput, setNewMeterInitialInput] = useState('0');
  const [reason, setReason] = useState('Hỏng đồng hồ / Thay công tơ định kỳ');
  const [submitting, setSubmitting] = useState(false);
  const [errorMsg, setErrorMsg] = useState<string | null>(null);

  useEffect(() => {
    if (open && target) {
      setPeriodMonth(target.startMonth || 11);
      setPeriodYear(target.startYear || 2026);
      setOldMeterFinalInput('');
      setNewMeterSerialNumber('');
      setNewMeterInitialInput('0');
      setReason('Hỏng đồng hồ / Thay công tơ định kỳ');
      setErrorMsg(null);
    }
  }, [open, target]);

  if (!open || !target) return null;

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    if (submitting) return;
    setErrorMsg(null);

    const oldFinal = Number(oldMeterFinalInput.trim());
    if (!oldMeterFinalInput.trim() || !Number.isInteger(oldFinal) || oldFinal < 0) {
      setErrorMsg('Chỉ số chốt công tơ cũ phải là số nguyên không âm.');
      return;
    }

    const newInit = Number(newMeterInitialInput.trim());
    if (!newMeterInitialInput.trim() || !Number.isInteger(newInit) || newInit < 0) {
      setErrorMsg('Chỉ số ban đầu của công tơ mới phải là số nguyên không âm.');
      return;
    }

    setSubmitting(true);
    try {
      const res = await invoke<MeterReplacementDto>('customers.replaceMeter', {
        oldMeterId: target.meterId,
        periodYear,
        periodMonth,
        oldMeterFinalIndex: oldFinal,
        newMeterSerialNumber: newMeterSerialNumber.trim(),
        newMeterInitialIndex: newInit,
        reason: reason.trim(),
      });
      onToast({
        kind: 'success',
        title: `Đã đổi công tơ cho hộ ${res.customerCode}`,
        message: `Chốt ${res.oldMeterSerial} (+${res.oldMeterKwh} kWh cộng dồn vào kỳ ${formatPeriod(res.periodYear, res.periodMonth)} của công tơ mới ${res.newMeterSerial}).`,
      });
      onSuccess(res);
      onClose();
    } catch (err) {
      setErrorMsg(err instanceof Error ? err.message : String(err));
    } finally {
      setSubmitting(false);
    }
  };

  return (
    <div
      className="fixed inset-0 z-50 flex items-center justify-center bg-black/60 backdrop-blur-[2px] p-4"
      onMouseDown={(e) => {
        if (e.target === e.currentTarget && !submitting) onClose();
      }}
    >
      <div className="animate-modal-in w-full max-w-[500px] rounded-xl bg-[var(--bg-surface)] border border-[var(--border-strong)] shadow-[var(--shadow-modal)] overflow-hidden">
        <div className="px-5 py-3.5 border-b border-[var(--border)] bg-[var(--bg-elevated)] flex items-center justify-between">
          <div className="flex items-center gap-2.5">
            <div className="w-8 h-8 rounded-lg bg-[var(--accent-soft)] text-[var(--accent-text)] flex items-center justify-center">
              <RefreshCw className="w-4 h-4" />
            </div>
            <div>
              <h3 className="text-[14px] font-semibold text-[var(--text-primary)]">
                Đổi công tơ giữa kỳ · {target.customerCode}
              </h3>
              <p className="text-[11.5px] text-[var(--text-muted)]">
                {target.fullName} · Công tơ cũ: <span className="font-mono">{target.meterSerialNumber}</span>
              </p>
            </div>
          </div>

          <button
            type="button"
            disabled={submitting}
            onClick={onClose}
            className="w-7 h-7 rounded-md flex items-center justify-center text-[var(--text-muted)] hover:text-[var(--text-primary)] hover:bg-[var(--bg-hover)] cursor-pointer"
          >
            <X className="w-4 h-4" />
          </button>
        </div>

        <form onSubmit={(e) => void handleSubmit(e)} className="p-5 space-y-3.5">
          {errorMsg && (
            <div className="p-2.5 rounded-lg bg-[var(--danger-soft)] border border-[var(--danger)]/30 flex items-start gap-2 text-[12px] text-[var(--danger-text)]">
              <AlertCircle className="w-4 h-4 shrink-0 mt-0.5" />
              <span>{errorMsg}</span>
            </div>
          )}

          <div className="p-3 rounded-lg bg-[var(--bg-elevated)] border border-[var(--border)] text-[12px] text-[var(--text-secondary)]">
            Sản lượng của công tơ cũ trong kỳ đổi sẽ được <strong>cộng dồn tự động</strong> khi bạn ghi chỉ số cho công tơ mới trong cùng kỳ.
          </div>

          <div className="grid grid-cols-2 gap-3">
            <div>
              <label className="block text-[11.5px] font-medium text-[var(--text-secondary)] mb-1">
                Tháng áp dụng đổi
              </label>
              <select
                value={periodMonth}
                onChange={(e) => setPeriodMonth(Number(e.target.value))}
                className="w-full h-8.5 px-2.5 rounded-lg bg-[var(--bg-input)] border border-[var(--border)] text-[12.5px] text-[var(--text-primary)] outline-none"
              >
                {MONTHS.map((m) => (
                  <option key={m} value={m}>
                    Tháng {String(m).padStart(2, '0')}
                  </option>
                ))}
              </select>
            </div>

            <div>
              <label className="block text-[11.5px] font-medium text-[var(--text-secondary)] mb-1">
                Năm áp dụng đổi
              </label>
              <select
                value={periodYear}
                onChange={(e) => setPeriodYear(Number(e.target.value))}
                className="w-full h-8.5 px-2.5 rounded-lg bg-[var(--bg-input)] border border-[var(--border)] text-[12.5px] text-[var(--text-primary)] outline-none"
              >
                {YEARS.map((y) => (
                  <option key={y} value={y}>
                    {y}
                  </option>
                ))}
              </select>
            </div>
          </div>

          <div>
            <label className="block text-[11.5px] font-medium text-[var(--text-secondary)] mb-1">
              Chỉ số chốt cuối cùng của công tơ cũ ({target.meterSerialNumber}) *
            </label>
            <input
              type="text"
              inputMode="numeric"
              value={oldMeterFinalInput}
              onChange={(e) => setOldMeterFinalInput(e.target.value)}
              placeholder="VD: 1300"
              className="w-full h-8.5 px-2.5 rounded-lg bg-[var(--bg-input)] border border-[var(--border)] focus:border-[var(--accent)] font-mono text-[13px] text-[var(--text-primary)] outline-none"
            />
          </div>

          <div className="grid grid-cols-2 gap-3 pt-1 border-t border-[var(--border)]">
            <div>
              <label className="block text-[11.5px] font-medium text-[var(--text-secondary)] mb-1">
                Số sê-ri công tơ mới *
              </label>
              <input
                type="text"
                value={newMeterSerialNumber}
                onChange={(e) => setNewMeterSerialNumber(e.target.value)}
                placeholder="VD: CT-2026-0099"
                className="w-full h-8.5 px-2.5 rounded-lg bg-[var(--bg-input)] border border-[var(--border)] focus:border-[var(--accent)] font-mono uppercase text-[13px] text-[var(--text-primary)] outline-none"
              />
            </div>

            <div>
              <label className="block text-[11.5px] font-medium text-[var(--text-secondary)] mb-1">
                Chỉ số đầu công tơ mới *
              </label>
              <input
                type="text"
                inputMode="numeric"
                value={newMeterInitialInput}
                onChange={(e) => setNewMeterInitialInput(e.target.value)}
                className="w-full h-8.5 px-2.5 rounded-lg bg-[var(--bg-input)] border border-[var(--border)] focus:border-[var(--accent)] font-mono text-[13px] text-[var(--text-primary)] outline-none"
              />
            </div>
          </div>

          <div>
            <label className="block text-[11.5px] font-medium text-[var(--text-secondary)] mb-1">
              Lý do thay công tơ
            </label>
            <input
              type="text"
              value={reason}
              onChange={(e) => setReason(e.target.value)}
              className="w-full h-8.5 px-2.5 rounded-lg bg-[var(--bg-input)] border border-[var(--border)] focus:border-[var(--accent)] text-[12.5px] text-[var(--text-primary)] outline-none"
            />
          </div>

          <div className="pt-3 border-t border-[var(--border)] flex justify-end gap-2">
            <button
              type="button"
              disabled={submitting}
              onClick={onClose}
              className="h-8.5 px-3.5 rounded-lg text-[12.5px] font-medium bg-[var(--bg-elevated)] hover:bg-[var(--bg-hover)] text-[var(--text-secondary)] border border-[var(--border)] cursor-pointer"
            >
              Hủy
            </button>
            <button
              type="submit"
              disabled={submitting}
              className="h-8.5 px-4 rounded-lg text-[12.5px] font-semibold bg-[var(--accent)] hover:bg-[var(--accent-hover)] text-white flex items-center gap-1.5 cursor-pointer disabled:opacity-50"
            >
              {submitting ? (
                <Loader2 className="w-3.5 h-3.5 animate-spin" />
              ) : (
                <ArrowRight className="w-3.5 h-3.5" />
              )}
              Xác nhận đổi công tơ
            </button>
          </div>
        </form>
      </div>
    </div>
  );
};
