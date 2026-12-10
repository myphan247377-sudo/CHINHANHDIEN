import React, { useCallback, useEffect, useState } from 'react';
import {
  Plus,
  RefreshCw,
  Save,
  Lock,
  Unlock,
  Trash2,
  Loader2,
  Briefcase,
} from 'lucide-react';
import { BridgeError, invoke } from '../lib/bridge';
import { formatDateOnly, formatNumber, formatVatPercent } from '../lib/format';
import {
  CustomerType,
  TariffTierSpec,
  TariffVersionDto,
  ToastItem,
  UserRole,
} from '../lib/types';

interface TariffsViewProps {
  userRole: UserRole;
  onToast: (toast: Omit<ToastItem, 'id'>) => void;
}

interface EditableTier {
  tierOrder: number;
  upperBoundInput: string;
  unitPriceInput: string;
}

const MONTHS = [1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12];
const YEARS = [2024, 2025, 2026, 2027, 2028, 2029];

export const TariffsView: React.FC<TariffsViewProps> = ({ userRole, onToast }) => {
  const canManageTariff = userRole === 'Admin' || userRole === 'BillingClerk' || userRole === 'BranchDirector';

  const [versions, setVersions] = useState<TariffVersionDto[]>([]);
  const [selectedId, setSelectedId] = useState<number | null>(null);
  const [editingId, setEditingId] = useState<number | null>(null);
  const [editingRowVersion, setEditingRowVersion] = useState<string | null>(null);
  const [isLocked, setIsLocked] = useState(false);

  const [customerType, setCustomerType] = useState<CustomerType>('Household');
  const [effectiveMonth, setEffectiveMonth] = useState(12);
  const [effectiveYear, setEffectiveYear] = useState(2026);
  const [sourceLabel, setSourceLabel] = useState('Giá minh họa dùng cho đồ án');
  const [vatPercentInput, setVatPercentInput] = useState('8');
  const [tiers, setTiers] = useState<EditableTier[]>([]);
  const [formError, setFormError] = useState<string | null>(null);

  const [loading, setLoading] = useState(false);
  const [saving, setSaving] = useState(false);

  const populateVersion = useCallback((v: TariffVersionDto) => {
    setSelectedId(v.id);
    setEditingId(v.id);
    setEditingRowVersion(v.rowVersion ?? null);
    setIsLocked(v.isLocked);
    setCustomerType(v.customerType ?? 'Household');
    const [y, m] = v.effectiveFrom.split('-').map(Number);
    if (!Number.isNaN(y) && !Number.isNaN(m)) {
      setEffectiveYear(y);
      setEffectiveMonth(m);
    }
    setSourceLabel(v.sourceLabel);
    setVatPercentInput(
      (v.vatBasisPoints / 100).toString().replace(/\.?0+$/, ''),
    );
    setTiers(
      v.tiers.map((t) => ({
        tierOrder: t.tierOrder,
        upperBoundInput: t.upperBoundKwh !== null ? String(t.upperBoundKwh) : '',
        unitPriceInput: String(t.unitPriceVnd),
      })),
    );
    setFormError(null);
  }, []);

  const loadVersions = useCallback(
    async (keepId?: number | null) => {
      setLoading(true);
      try {
        const list = await invoke<TariffVersionDto[]>('tariffs.list');
        setVersions(list);
        const targetId = keepId !== undefined ? keepId : selectedId;
        const found =
          (targetId ? list.find((v) => v.id === targetId) : null) ??
          list[0] ??
          null;
        if (found) {
          populateVersion(found);
        }
      } catch (err) {
        onToast({
          kind: 'error',
          title: 'Không thể tải danh sách biểu giá',
          message: err instanceof Error ? err.message : String(err),
        });
      } finally {
        setLoading(false);
      }
    },
    [selectedId, populateVersion, onToast],
  );

  useEffect(() => {
    void loadVersions(undefined);
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, []);

  const handleStartNew = (presetType: CustomerType = 'Household') => {
    setSelectedId(null);
    setEditingId(null);
    setEditingRowVersion(null);
    setIsLocked(false);
    setCustomerType(presetType);
    setEffectiveMonth(12);
    setEffectiveYear(2026);
    setSourceLabel(
      presetType === 'Business'
        ? 'Giá kinh doanh mới hiệu lực kỳ sau'
        : 'Giá sinh hoạt mới hiệu lực kỳ sau',
    );
    setVatPercentInput('8');
    setTiers(
      presetType === 'Business'
        ? [
            { tierOrder: 1, upperBoundInput: '100', unitPriceInput: '3500' },
            { tierOrder: 2, upperBoundInput: '', unitPriceInput: '4500' },
          ]
        : [
            { tierOrder: 1, upperBoundInput: '50', unitPriceInput: '2000' },
            { tierOrder: 2, upperBoundInput: '100', unitPriceInput: '2500' },
            { tierOrder: 3, upperBoundInput: '', unitPriceInput: '3000' },
          ],
    );
    setFormError(null);
  };

  const canEdit = canManageTariff && (!editingId || !isLocked);

  const handleAddTier = () => {
    if (!canEdit) return;
    setTiers((prev) => {
      const copy = prev.map((t) => ({ ...t }));
      if (copy.length > 0 && !copy[copy.length - 1].upperBoundInput.trim()) {
        copy[copy.length - 1].upperBoundInput = String(copy.length * 50);
      }
      copy.push({
        tierOrder: copy.length + 1,
        upperBoundInput: '',
        unitPriceInput: '3000',
      });
      return copy;
    });
  };

  const handleRemoveLastTier = () => {
    if (!canEdit || tiers.length <= 1) return;
    setTiers((prev) => {
      const next = prev.slice(0, -1).map((t) => ({ ...t }));
      next[next.length - 1].upperBoundInput = '';
      return next;
    });
  };

  const computeRangeLabel = (index: number): string => {
    const prevUpper =
      index === 0 ? 0 : Number(tiers[index - 1].upperBoundInput.trim()) || 0;
    const currUpperRaw = tiers[index].upperBoundInput.trim();
    if (!currUpperRaw) {
      return `Trên ${formatNumber(prevUpper)} kWh`;
    }
    const currUpper = Number(currUpperRaw);
    if (Number.isNaN(currUpper)) return '—';
    return `${formatNumber(prevUpper + 1)} – ${formatNumber(currUpper)} kWh`;
  };

  const handleSave = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!canEdit || saving) return;
    setFormError(null);

    const vatNum = Number(vatPercentInput.trim().replace(',', '.'));
    if (!vatPercentInput.trim() || Number.isNaN(vatNum) || vatNum < 0) {
      setFormError('Thuế suất VAT (%) phải là số không âm (ví dụ: 10).');
      return;
    }
    const vatBasisPoints = Math.round(vatNum * 100);

    const specs: TariffTierSpec[] = [];
    for (let i = 0; i < tiers.length; i++) {
      const row = tiers[i];
      let upper: number | null = null;
      if (row.upperBoundInput.trim()) {
        const parsedUpper = Number(row.upperBoundInput.trim());
        if (!Number.isInteger(parsedUpper) || parsedUpper <= 0) {
          setFormError(
            `Cận trên ở bậc ${i + 1} phải là số nguyên dương (bậc cuối để trống).`,
          );
          return;
        }
        upper = parsedUpper;
      }

      const unitPrice = Number(row.unitPriceInput.trim());
      if (
        !row.unitPriceInput.trim() ||
        !Number.isInteger(unitPrice) ||
        unitPrice < 0
      ) {
        setFormError(`Đơn giá ở bậc ${i + 1} phải là số nguyên VND không âm.`);
        return;
      }

      specs.push({
        tierOrder: i + 1,
        upperBoundKwh: upper,
        unitPriceVnd: unitPrice,
      });
    }

    setSaving(true);
    try {
      const saved = await invoke<TariffVersionDto>('tariffs.save', {
        id: editingId,
        effectiveYear,
        effectiveMonth,
        sourceLabel,
        vatBasisPoints,
        tiers: specs,
        customerType,
        rowVersion: editingRowVersion,
      });
      onToast({
        kind: 'success',
        message: `Đã lưu biểu giá hiệu lực từ ${formatDateOnly(saved.effectiveFrom)}.`,
      });
      await loadVersions(saved.id);
    } catch (err) {
      const msg =
        err instanceof BridgeError
          ? err.message
          : err instanceof Error
            ? err.message
            : 'Lỗi khi lưu biểu giá.';
      setFormError(msg);
      onToast({ kind: 'error', message: msg });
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
            3. Quản lý biểu giá bậc thang
          </h1>
          <p className="text-[12px] text-[var(--text-muted)]">
            Hỗ trợ biểu giá riêng cho nhóm Sinh hoạt &amp; Kinh doanh; khóa sửa tự động khi đã dùng phát hành hóa đơn.
          </p>
        </div>

        <div className="flex flex-wrap items-center gap-2">
          <button
            type="button"
            disabled={loading}
            onClick={() => void loadVersions(selectedId)}
            className="h-8 px-3 rounded-lg text-[12.5px] font-medium flex items-center gap-1.5 bg-[var(--bg-surface)] hover:bg-[var(--bg-hover)] text-[var(--text-secondary)] border border-[var(--border)] cursor-pointer disabled:opacity-50"
          >
            <RefreshCw className={`w-3.5 h-3.5 ${loading ? 'animate-spin' : ''}`} />
            Tải lại
          </button>
          {canManageTariff && (
            <>
              <button
                type="button"
                onClick={() => handleStartNew('Business')}
                className="h-8 px-3 rounded-lg text-[12.5px] font-medium flex items-center gap-1.5 bg-[var(--bg-surface)] hover:bg-[var(--bg-hover)] text-amber-400 border border-[var(--border-strong)] cursor-pointer"
              >
                <Briefcase className="w-3.5 h-3.5" />
                Mẫu giá Kinh doanh
              </button>
              <button
                type="button"
                onClick={() => handleStartNew('Household')}
                className="h-8 px-3.5 rounded-lg text-[12.5px] font-semibold flex items-center gap-1.5 bg-[var(--accent)] hover:bg-[var(--accent-hover)] text-white cursor-pointer"
              >
                <Plus className="w-3.5 h-3.5" />
                Tạo phiên bản mới
              </button>
            </>
          )}
        </div>
      </div>

      {/* Split Layout */}
      <div className="flex-1 min-h-0 grid grid-cols-1 lg:grid-cols-12 gap-3.5">
        {/* Version List */}
        <div className="cosmic-panel lg:col-span-5 flex flex-col min-h-0 rounded-xl bg-[var(--bg-surface)] border border-[var(--border)] overflow-hidden">
          <div className="px-4 py-2.5 border-b border-[var(--border)] bg-[var(--bg-elevated)] text-[11.5px] font-semibold uppercase tracking-wider text-[var(--text-muted)]">
            Các phiên bản biểu giá ({versions.length})
          </div>
          <div className="flex-1 overflow-y-auto divide-y divide-[var(--border)]">
            {versions.map((v) => {
              const selected = v.id === selectedId;
              const isBusiness = v.customerType === 'Business';
              return (
                <button
                  key={v.id}
                  type="button"
                  onClick={() => populateVersion(v)}
                  className={`w-full text-left p-3.5 transition-colors cursor-pointer ${
                    selected ? 'bg-[var(--accent-soft)]' : 'hover:bg-[var(--bg-hover)]'
                  }`}
                >
                  <div className="flex items-center justify-between gap-2">
                    <div className="flex items-center gap-2 min-w-0">
                      <span
                        className={`px-2 py-0.5 rounded text-[10.5px] font-semibold shrink-0 ${
                          isBusiness
                            ? 'bg-amber-500/15 text-amber-400'
                            : 'bg-[var(--bg-elevated)] text-[var(--text-secondary)]'
                        }`}
                      >
                        {isBusiness ? 'Kinh doanh' : 'Sinh hoạt'}
                      </span>
                      <span className="font-mono font-semibold text-[13px] text-[var(--text-primary)] tabular-nums">
                        {formatDateOnly(v.effectiveFrom)}
                      </span>
                    </div>
                    <span
                      className={`inline-flex items-center gap-1 px-2 py-0.5 rounded-full text-[11px] font-medium shrink-0 ${
                        v.isLocked
                          ? 'bg-[var(--warning-soft)] text-[var(--warning-text)]'
                          : 'bg-[var(--success-soft)] text-[var(--success-text)]'
                      }`}
                    >
                      {v.isLocked ? (
                        <>
                          <Lock className="w-3 h-3" /> Đã khóa
                        </>
                      ) : (
                        <>
                          <Unlock className="w-3 h-3" /> Có thể sửa
                        </>
                      )}
                    </span>
                  </div>
                  <div className="mt-1 text-[12.5px] text-[var(--text-secondary)] truncate">
                    {v.sourceLabel}
                  </div>
                  <div className="mt-1.5 flex items-center gap-3 text-[11.5px] text-[var(--text-muted)] tabular-nums">
                    <span>{v.tiers.length} bậc</span>
                    <span>·</span>
                    <span>VAT {formatVatPercent(v.vatBasisPoints)}</span>
                  </div>
                </button>
              );
            })}
          </div>
        </div>

        {/* Version Editor */}
        <div className="cosmic-panel lg:col-span-7 flex flex-col min-h-0 rounded-xl bg-[var(--bg-surface)] border border-[var(--border)] overflow-hidden">
          <div className="px-4 py-3 border-b border-[var(--border)] bg-[var(--bg-elevated)] flex items-center justify-between">
            <h2 className="text-[13.5px] font-semibold text-[var(--text-primary)]">
              {editingId ? 'Chi tiết phiên bản biểu giá' : 'Lập phiên bản biểu giá mới'}
            </h2>
            {editingId && isLocked && (
              <span className="inline-flex items-center gap-1 text-[11.5px] font-medium text-[var(--warning-text)]">
                <Lock className="w-3.5 h-3.5" /> Đã dùng cho hóa đơn
              </span>
            )}
          </div>

          <form onSubmit={(e) => void handleSave(e)} className="flex-1 flex flex-col overflow-y-auto p-4 space-y-4">
            {editingId && isLocked && (
              <div className="p-3 rounded-lg bg-[var(--warning-soft)] border border-[var(--warning)]/30 flex items-start gap-2.5 text-[12.5px] text-[var(--warning-text)]">
                <Lock className="w-4 h-4 shrink-0 mt-0.5" />
                <span>
                  Phiên bản biểu giá này đã được dùng phát hành hóa đơn nên đã khóa chỉnh sửa. Hãy nhấn{' '}
                  <strong>Tạo phiên bản mới</strong> để lập biểu giá cho kỳ sau.
                </span>
              </div>
            )}

            {formError && (
              <div className="p-2.5 rounded-lg bg-[var(--danger-soft)] border border-[var(--danger)]/30 text-[12px] text-[var(--danger-text)]">
                {formError}
              </div>
            )}

            <div className="grid grid-cols-1 sm:grid-cols-5 gap-3">
              <div>
                <label className="block text-[11.5px] font-medium text-[var(--text-secondary)] mb-1">
                  Nhóm áp dụng
                </label>
                <select
                  disabled={!canEdit}
                  value={customerType}
                  onChange={(e) => setCustomerType(e.target.value as CustomerType)}
                  className="w-full h-8.5 px-2 rounded-lg bg-[var(--bg-input)] border border-[var(--border)] text-[12.5px] text-[var(--text-primary)] outline-none disabled:opacity-55"
                >
                  <option value="Household">Sinh hoạt</option>
                  <option value="Business">Kinh doanh</option>
                </select>
              </div>

              <div>
                <label className="block text-[11.5px] font-medium text-[var(--text-secondary)] mb-1">
                  Tháng hiệu lực
                </label>
                <select
                  disabled={!canEdit}
                  value={effectiveMonth}
                  onChange={(e) => setEffectiveMonth(Number(e.target.value))}
                  className="w-full h-8.5 px-2 rounded-lg bg-[var(--bg-input)] border border-[var(--border)] text-[12.5px] text-[var(--text-primary)] outline-none disabled:opacity-55"
                >
                  {MONTHS.map((m) => (
                    <option key={m} value={m}>
                      01/{String(m).padStart(2, '0')}
                    </option>
                  ))}
                </select>
              </div>

              <div>
                <label className="block text-[11.5px] font-medium text-[var(--text-secondary)] mb-1">
                  Năm hiệu lực
                </label>
                <select
                  disabled={!canEdit}
                  value={effectiveYear}
                  onChange={(e) => setEffectiveYear(Number(e.target.value))}
                  className="w-full h-8.5 px-2 rounded-lg bg-[var(--bg-input)] border border-[var(--border)] text-[12.5px] text-[var(--text-primary)] outline-none disabled:opacity-55"
                >
                  {YEARS.map((y) => (
                    <option key={y} value={y}>
                      {y}
                    </option>
                  ))}
                </select>
              </div>

              <div>
                <label className="block text-[11.5px] font-medium text-[var(--text-secondary)] mb-1">
                  VAT (%)
                </label>
                <input
                  type="text"
                  disabled={!canEdit}
                  value={vatPercentInput}
                  onChange={(e) => setVatPercentInput(e.target.value)}
                  className="w-full h-8.5 px-2.5 rounded-lg bg-[var(--bg-input)] border border-[var(--border)] focus:border-[var(--accent)] text-[13px] font-mono tabular-nums text-[var(--text-primary)] outline-none disabled:opacity-55"
                />
              </div>

              <div>
                <label className="block text-[11.5px] font-medium text-[var(--text-secondary)] mb-1">
                  Nhãn nguồn
                </label>
                <input
                  type="text"
                  disabled={!canEdit}
                  value={sourceLabel}
                  onChange={(e) => setSourceLabel(e.target.value)}
                  placeholder="Giá minh họa..."
                  className="w-full h-8.5 px-2.5 rounded-lg bg-[var(--bg-input)] border border-[var(--border)] focus:border-[var(--accent)] text-[12.5px] text-[var(--text-primary)] outline-none disabled:opacity-55"
                />
              </div>
            </div>

            {/* Tiers Table */}
            <div className="rounded-xl border border-[var(--border)] overflow-hidden">
              <div className="px-3.5 py-2.5 bg-[var(--bg-elevated)] border-b border-[var(--border)] flex items-center justify-between">
                <span className="text-[12px] font-semibold text-[var(--text-primary)]">
                  Cấu trúc bậc thang lũy tiến
                </span>
                {canManageTariff && (
                  <div className="flex items-center gap-1.5">
                    <button
                      type="button"
                      disabled={!canEdit}
                      onClick={handleAddTier}
                      className="h-7 px-2.5 rounded-md text-[11.5px] font-medium bg-[var(--bg-surface)] hover:bg-[var(--bg-hover)] text-[var(--text-primary)] border border-[var(--border)] flex items-center gap-1 cursor-pointer disabled:opacity-40"
                    >
                      <Plus className="w-3 h-3" /> Thêm bậc
                    </button>
                    <button
                      type="button"
                      disabled={!canEdit || tiers.length <= 1}
                      onClick={handleRemoveLastTier}
                      className="h-7 px-2.5 rounded-md text-[11.5px] font-medium bg-[var(--bg-surface)] hover:bg-[var(--danger-soft)] text-[var(--text-secondary)] hover:text-[var(--danger-text)] border border-[var(--border)] flex items-center gap-1 cursor-pointer disabled:opacity-40"
                    >
                      <Trash2 className="w-3 h-3" /> Xóa bậc cuối
                    </button>
                  </div>
                )}
              </div>

              <table className="w-full border-collapse text-left text-[12.5px]">
                <thead className="bg-[var(--bg-canvas)] border-b border-[var(--border)] text-[11px] uppercase tracking-wider text-[var(--text-muted)]">
                  <tr>
                    <th className="py-2 px-3">Bậc</th>
                    <th className="py-2 px-3">Khoảng sản lượng</th>
                    <th className="py-2 px-3">Cận trên (kWh)</th>
                    <th className="py-2 px-3">Đơn giá (đ/kWh)</th>
                  </tr>
                </thead>
                <tbody className="divide-y divide-[var(--border)]">
                  {tiers.map((tier, idx) => {
                    const isLast = idx === tiers.length - 1;
                    return (
                      <tr key={idx}>
                        <td className="py-2 px-3 font-mono font-semibold text-[var(--accent-text)]">
                          Bậc {idx + 1}
                        </td>
                        <td className="py-2 px-3 text-[var(--text-secondary)] tabular-nums">
                          {computeRangeLabel(idx)}
                        </td>
                        <td className="py-2 px-3">
                          <input
                            type="text"
                            inputMode="numeric"
                            disabled={!canEdit}
                            value={tier.upperBoundInput}
                            placeholder={isLast ? 'Không giới hạn' : 'VD: 50'}
                            onChange={(e) => {
                              const val = e.target.value;
                              setTiers((prev) =>
                                prev.map((r, rIdx) =>
                                  rIdx === idx ? { ...r, upperBoundInput: val } : r,
                                ),
                              );
                            }}
                            className="w-32 h-8 px-2.5 rounded-md bg-[var(--bg-input)] border border-[var(--border)] focus:border-[var(--accent)] font-mono tabular-nums text-[var(--text-primary)] outline-none disabled:opacity-55"
                          />
                        </td>
                        <td className="py-2 px-3">
                          <input
                            type="text"
                            inputMode="numeric"
                            disabled={!canEdit}
                            value={tier.unitPriceInput}
                            onChange={(e) => {
                              const val = e.target.value;
                              setTiers((prev) =>
                                prev.map((r, rIdx) =>
                                  rIdx === idx ? { ...r, unitPriceInput: val } : r,
                                ),
                              );
                            }}
                            className="w-36 h-8 px-2.5 rounded-md bg-[var(--bg-input)] border border-[var(--border)] focus:border-[var(--accent)] font-mono tabular-nums text-[var(--text-primary)] outline-none disabled:opacity-55"
                          />
                        </td>
                      </tr>
                    );
                  })}
                </tbody>
              </table>
            </div>

            {canManageTariff && (
              <div className="mt-auto pt-2 flex justify-end">
                <button
                  type="submit"
                  disabled={!canEdit || saving}
                  className="h-9 px-4 rounded-lg text-[12.5px] font-semibold bg-[var(--accent)] hover:bg-[var(--accent-hover)] text-white flex items-center gap-1.5 cursor-pointer disabled:opacity-40 disabled:cursor-not-allowed"
                >
                  {saving ? (
                    <Loader2 className="w-3.5 h-3.5 animate-spin" />
                  ) : (
                    <Save className="w-3.5 h-3.5" />
                  )}
                  Lưu phiên bản biểu giá
                </button>
              </div>
            )}
          </form>
        </div>
      </div>
    </div>
  );
};
