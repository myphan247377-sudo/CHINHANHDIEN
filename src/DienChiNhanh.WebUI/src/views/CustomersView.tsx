import React, { useCallback, useEffect, useState } from 'react';
import {
  Search,
  Plus,
  RefreshCw,
  Save,
  Power,
  Lock,
  UserCheck,
  UserX,
  Loader2,
  ArrowLeftRight,
  Trash2,
  KeyRound,
  Eye,
  EyeOff,
  Copy,
  FileText,
} from 'lucide-react';
import { BridgeError, invoke } from '../lib/bridge';
import { formatNumber, formatPeriod } from '../lib/format';
import {
  CustomerMeterDto,
  CustomerType,
  DeleteMeterResultDto,
  MeterReplacementDto,
  ToastItem,
  UserDto,
  UserRole,
} from '../lib/types';
import { ConfirmModal } from '../components/ConfirmModal';
import { ReplaceMeterModal } from '../components/ReplaceMeterModal';
import { ContractExportModal } from '../components/ContractExportModal';

interface CustomersViewProps {
  userRole: UserRole;
  onToast: (toast: Omit<ToastItem, 'id'>) => void;
}

const MONTHS = [1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12];
const YEARS = [2024, 2025, 2026, 2027, 2028, 2029];

export const CustomersView: React.FC<CustomersViewProps> = ({ userRole, onToast }) => {
  const canEdit = userRole === 'Admin' || userRole === 'MeterReader' || userRole === 'BillingClerk';
  const isAdmin = userRole === 'Admin';

  const [items, setItems] = useState<CustomerMeterDto[]>([]);
  const [replacements, setReplacements] = useState<MeterReplacementDto[]>([]);
  const [loading, setLoading] = useState(false);
  const [saving, setSaving] = useState(false);
  const [searchText, setSearchText] = useState('');
  const [activeOnly, setActiveOnly] = useState(false);
  const [selectedMeterId, setSelectedMeterId] = useState<number | null>(null);

  // Form fields
  const [editingCustomerId, setEditingCustomerId] = useState<number | null>(null);
  const [editingMeterId, setEditingMeterId] = useState<number | null>(null);
  const [editingCustomerRowVersion, setEditingCustomerRowVersion] = useState<string | null>(null);
  const [hasReadingHistory, setHasReadingHistory] = useState(false);
  const [customerCode, setCustomerCode] = useState('');
  const [fullName, setFullName] = useState('');
  const [address, setAddress] = useState('');
  const [cccdMst, setCccdMst] = useState('');
  const [phone, setPhone] = useState('');
  const [email, setEmail] = useState('');
  const [householdCountInput, setHouseholdCountInput] = useState('1');
  const [customerType, setCustomerType] = useState<CustomerType>('Household');
  const [meterSerialNumber, setMeterSerialNumber] = useState('');
  const [startMonth, setStartMonth] = useState(11);
  const [startYear, setStartYear] = useState(2026);
  const [initialIndexInput, setInitialIndexInput] = useState('0');
  const [linkedUsername, setLinkedUsername] = useState<string | null>(null);
  const [accountUsername, setAccountUsername] = useState('');
  const [accountPassword, setAccountPassword] = useState('');
  const [showAccountPassword, setShowAccountPassword] = useState(false);
  const [accountUsernameTouched, setAccountUsernameTouched] = useState(false);
  const [linkedUserAccount, setLinkedUserAccount] = useState<UserDto | null>(null);
  const [loadingLinkedAccount, setLoadingLinkedAccount] = useState(false);
  const [showLinkedCurrentPassword, setShowLinkedCurrentPassword] = useState(false);
  const [linkedNewPassword, setLinkedNewPassword] = useState('');
  const [showLinkedNewPassword, setShowLinkedNewPassword] = useState(false);
  const [changingLinkedPassword, setChangingLinkedPassword] = useState(false);
  const [formError, setFormError] = useState<string | null>(null);

  const [confirmToggleOpen, setConfirmToggleOpen] = useState(false);
  const [confirmDeleteOpen, setConfirmDeleteOpen] = useState(false);
  const [replaceModalOpen, setReplaceModalOpen] = useState(false);
  const [contractModalTarget, setContractModalTarget] = useState<{
    customerId: number;
    contractId?: number | null;
    isNewlyRegistered: boolean;
  } | null>(null);

  const selectedItem = items.find((i) => i.meterId === selectedMeterId) ?? null;

  const loadReplacements = useCallback(async (customerId: number | null) => {
    if (!customerId) {
      setReplacements([]);
      return;
    }
    try {
      const list = await invoke<MeterReplacementDto[]>('customers.replacements', {
        customerId,
      });
      setReplacements(list);
    } catch {
      setReplacements([]);
    }
  }, []);

  const loadLinkedCustomerUser = useCallback(
    async (customerId: number | null, hasLinked: boolean) => {
      if (!isAdmin || !customerId || !hasLinked) {
        setLinkedUserAccount(null);
        return;
      }
      setLoadingLinkedAccount(true);
      try {
        const user = await invoke<UserDto | null>('users.getByCustomer', { customerId });
        setLinkedUserAccount(user);
      } catch {
        setLinkedUserAccount(null);
      } finally {
        setLoadingLinkedAccount(false);
      }
    },
    [isAdmin],
  );

  const populateForm = useCallback(
    (item: CustomerMeterDto) => {
      setEditingCustomerId(item.customerId);
      setEditingMeterId(item.meterId);
      setEditingCustomerRowVersion(item.customerRowVersion ?? null);
      setHasReadingHistory(item.hasReadingHistory);
      setCustomerCode(item.customerCode);
      setFullName(item.fullName);
      setAddress(item.address);
      setCccdMst(item.cccdMst ?? '');
      setPhone(item.phone ?? '');
      setEmail(item.email ?? '');
      setHouseholdCountInput(String(item.householdCount ?? 1));
      setCustomerType(item.customerType ?? 'Household');
      setMeterSerialNumber(item.meterSerialNumber);
      setStartMonth(item.startMonth);
      setStartYear(item.startYear);
      setInitialIndexInput(String(item.initialIndex));
      setLinkedUsername(item.linkedUsername ?? null);
      setAccountUsername('');
      setAccountPassword('');
      setShowAccountPassword(false);
      setAccountUsernameTouched(false);
      setShowLinkedCurrentPassword(false);
      setLinkedNewPassword('');
      setShowLinkedNewPassword(false);
      setFormError(null);
      void loadReplacements(item.customerId);
      void loadLinkedCustomerUser(item.customerId, Boolean(item.linkedUsername));
    },
    [loadReplacements, loadLinkedCustomerUser],
  );

  const startNew = useCallback(() => {
    setSelectedMeterId(null);
    setEditingCustomerId(null);
    setEditingMeterId(null);
    setEditingCustomerRowVersion(null);
    setHasReadingHistory(false);
    setCustomerCode('');
    setFullName('');
    setAddress('');
    setCccdMst('');
    setPhone('');
    setEmail('');
    setHouseholdCountInput('1');
    setCustomerType('Household');
    setMeterSerialNumber('');
    setStartMonth(11);
    setStartYear(2026);
    setInitialIndexInput('0');
    setLinkedUsername(null);
    setAccountUsername('');
    setAccountPassword('');
    setShowAccountPassword(false);
    setAccountUsernameTouched(false);
    setLinkedUserAccount(null);
    setShowLinkedCurrentPassword(false);
    setLinkedNewPassword('');
    setShowLinkedNewPassword(false);
    setFormError(null);
    setReplacements([]);
  }, []);

  const loadList = useCallback(
    async (keepMeterId?: number | null) => {
      setLoading(true);
      try {
        const list = await invoke<CustomerMeterDto[]>('customers.search', {
          searchText,
          activeOnly,
        });
        setItems(list);
        const targetId = keepMeterId !== undefined ? keepMeterId : selectedMeterId;
        const found = targetId ? list.find((i) => i.meterId === targetId) : list[0];
        if (found) {
          setSelectedMeterId(found.meterId);
          populateForm(found);
        } else if (list.length > 0 && targetId === undefined) {
          setSelectedMeterId(list[0].meterId);
          populateForm(list[0]);
        } else if (list.length === 0) {
          setSelectedMeterId(null);
          setReplacements([]);
        }
      } catch (err) {
        onToast({
          kind: 'error',
          title: 'Không thể tải danh sách hộ',
          message: err instanceof Error ? err.message : String(err),
        });
      } finally {
        setLoading(false);
      }
    },
    [searchText, activeOnly, selectedMeterId, populateForm, onToast],
  );

  useEffect(() => {
    void loadList(undefined);
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [activeOnly]);

  const handleSave = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!canEdit || saving) return;
    setFormError(null);

    const parsedIndex = Number(initialIndexInput.trim());
    if (
      !initialIndexInput.trim() ||
      !Number.isInteger(parsedIndex) ||
      parsedIndex < 0
    ) {
      setFormError("Trường 'Chỉ số ban đầu' phải là số nguyên không âm.");
      return;
    }

    const parsedHouseholds = Number(householdCountInput.trim() || '1');
    if (!Number.isInteger(parsedHouseholds) || parsedHouseholds < 1) {
      setFormError("Trường 'Số hộ dùng chung' phải là số nguyên >= 1.");
      return;
    }

    const trimmedPhone = phone.trim();
    if (trimmedPhone.length > 0 && (!/^\d+$/.test(trimmedPhone) || trimmedPhone.length > 10)) {
      setFormError('Số điện thoại chỉ được nhập chữ số và tối đa 10 chữ số.');
      return;
    }

    const isCreating = !editingCustomerId;
    const trimmedAccountUsername = accountUsername.trim().toLowerCase();
    const hasAnyAccountInput = trimmedAccountUsername.length > 0 || accountPassword.length > 0;
    const shouldValidateAccount = isCreating || (!linkedUsername && hasAnyAccountInput);

    if (shouldValidateAccount) {
      if (trimmedAccountUsername.length < 3) {
        setFormError('Tên đăng nhập khách hàng phải có ít nhất 3 ký tự.');
        return;
      }
      if (/\s/.test(trimmedAccountUsername)) {
        setFormError('Tên đăng nhập khách hàng không được chứa khoảng trắng.');
        return;
      }
      if (accountPassword.length < 6) {
        setFormError('Mật khẩu tài khoản khách hàng phải có ít nhất 6 ký tự.');
        return;
      }
    }

    setSaving(true);
    try {
      const saved = await invoke<CustomerMeterDto>('customers.save', {
        customerId: editingCustomerId,
        meterId: editingMeterId,
        customerCode,
        fullName,
        address,
        meterSerialNumber,
        startYear,
        startMonth,
        initialIndex: parsedIndex,
        customerType,
        customerRowVersion: editingCustomerRowVersion,
        accountUsername: shouldValidateAccount ? trimmedAccountUsername : null,
        accountPassword: shouldValidateAccount ? accountPassword : null,
        requireCustomerAccount: isCreating,
        cccdMst,
        phone,
        email,
        householdCount: parsedHouseholds,
      });

      onToast({
        kind: 'success',
        message:
          shouldValidateAccount && saved.linkedUsername
            ? `Đã lưu hộ ${saved.customerCode} – ${saved.fullName}, lập HĐ ${saved.contractNumber ?? ''} và tạo tài khoản '${saved.linkedUsername}'.`
            : `Đã lưu hộ ${saved.customerCode} – ${saved.fullName} (Công tơ ${saved.meterSerialNumber}).`,
      });
      await loadList(saved.meterId);
      if (isCreating) {
        setContractModalTarget({
          customerId: saved.customerId,
          contractId: saved.contractId ?? null,
          isNewlyRegistered: true,
        });
      }
    } catch (err) {
      const msg =
        err instanceof BridgeError
          ? err.message
          : err instanceof Error
            ? err.message
            : 'Lỗi khi lưu thông tin hộ/công tơ.';
      setFormError(msg);
      onToast({ kind: 'error', message: msg });
    } finally {
      setSaving(false);
    }
  };

  const handleToggleActive = async () => {
    if (!canEdit || !selectedItem || saving) return;
    const isActiveNow = selectedItem.meterIsActive && selectedItem.customerIsActive;
    const nextState = !isActiveNow;
    setSaving(true);
    try {
      await invoke('customers.setActive', {
        meterId: selectedItem.meterId,
        isActive: nextState,
      });
      setConfirmToggleOpen(false);
      onToast({
        kind: 'success',
        message: nextState
          ? 'Đã kích hoạt lại công tơ.'
          : 'Đã chuyển hộ/công tơ sang trạng thái ngừng sử dụng.',
      });
      await loadList(selectedItem.meterId);
    } catch (err) {
      const msg = err instanceof Error ? err.message : String(err);
      onToast({ kind: 'error', message: msg });
    } finally {
      setSaving(false);
    }
  };

  const handleChangeLinkedPassword = async () => {
    if (!isAdmin || !linkedUserAccount || changingLinkedPassword) return;
    setFormError(null);
    setChangingLinkedPassword(true);
    try {
      const updated = await invoke<UserDto>('users.changePassword', {
        userId: linkedUserAccount.id,
        newPassword: linkedNewPassword,
      });
      setLinkedUserAccount(updated);
      setLinkedNewPassword('');
      setShowLinkedCurrentPassword(true);
      setShowLinkedNewPassword(false);
      onToast({
        kind: 'success',
        message: `Đã đổi mật khẩu cho tài khoản khách hàng '${updated.username}'.`,
      });
    } catch (err) {
      const msg =
        err instanceof BridgeError
          ? err.message
          : err instanceof Error
            ? err.message
            : 'Không thể đổi mật khẩu khách hàng.';
      setFormError(msg);
      onToast({ kind: 'error', message: msg });
    } finally {
      setChangingLinkedPassword(false);
    }
  };

  const handleCopyLinkedPassword = async () => {
    if (!linkedUserAccount?.currentPassword) return;
    try {
      await navigator.clipboard.writeText(linkedUserAccount.currentPassword);
      onToast({
        kind: 'success',
        message: `Đã sao chép mật khẩu tài khoản '${linkedUserAccount.username}'.`,
      });
    } catch {
      onToast({
        kind: 'info',
        message: `Mật khẩu '${linkedUserAccount.username}': ${linkedUserAccount.currentPassword}`,
      });
    }
  };

  const handleDeleteMeter = async () => {
    if (!canEdit || !selectedItem || saving) return;
    setSaving(true);
    try {
      const res = await invoke<DeleteMeterResultDto>('customers.deleteMeter', {
        meterId: selectedItem.meterId,
        force: true,
      });
      setConfirmDeleteOpen(false);
      onToast({
        kind: 'success',
        message: res.message,
      });
      await loadList(null);
    } catch (err) {
      const msg =
        err instanceof BridgeError
          ? err.message
          : err instanceof Error
            ? err.message
            : 'Không thể xóa công tơ.';
      onToast({ kind: 'error', message: msg });
    } finally {
      setSaving(false);
    }
  };

  const isSelectedActive = selectedItem
    ? selectedItem.meterIsActive && selectedItem.customerIsActive
    : false;

  return (
    <div className="h-full flex flex-col gap-3.5 animate-fade-in">
      {/* Page Header & Toolbar */}
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div>
          <h1 className="text-[17px] font-semibold tracking-tight text-[var(--text-primary)]">
            1. Quản lý khách hàng &amp; công tơ
          </h1>
          <p className="text-[12px] text-[var(--text-muted)]">
            Quản lý hộ Sinh hoạt / Kinh doanh, số sê-ri công tơ và nghiệp vụ đổi công tơ giữa kỳ.
          </p>
        </div>

        <div className="flex items-center gap-2">
          <button
            type="button"
            onClick={() => void loadList(selectedMeterId)}
            disabled={loading}
            className="h-8 px-3 rounded-lg text-[12.5px] font-medium flex items-center gap-1.5 bg-[var(--bg-surface)] hover:bg-[var(--bg-hover)] text-[var(--text-secondary)] hover:text-[var(--text-primary)] border border-[var(--border)] transition-colors cursor-pointer disabled:opacity-50"
          >
            <RefreshCw className={`w-3.5 h-3.5 ${loading ? 'animate-spin' : ''}`} />
            Tải lại
          </button>
          {canEdit && (
            <button
              type="button"
              onClick={startNew}
              className="h-8 px-3.5 rounded-lg text-[12.5px] font-semibold flex items-center gap-1.5 bg-[var(--accent)] hover:bg-[var(--accent-hover)] text-white transition-colors cursor-pointer"
            >
              <Plus className="w-3.5 h-3.5" />
              Thêm hộ mới
            </button>
          )}
        </div>
      </div>

      {/* Filter Bar */}
      <div className="flex flex-wrap items-center gap-2.5">
        <form
          onSubmit={(e) => {
            e.preventDefault();
            void loadList(selectedMeterId);
          }}
          className="relative flex-1 min-w-[240px] max-w-[380px]"
        >
          <Search className="w-3.5 h-3.5 text-[var(--text-muted)] absolute left-3 top-1/2 -translate-y-1/2 pointer-events-none" />
          <input
            type="text"
            value={searchText}
            onChange={(e) => setSearchText(e.target.value)}
            placeholder="Tìm theo mã hộ, họ tên hoặc số sê-ri công tơ..."
            className="w-full h-8 pl-8.5 pr-3 rounded-lg bg-[var(--bg-surface)] border border-[var(--border)] focus:border-[var(--accent)] text-[12.5px] text-[var(--text-primary)] placeholder:text-[var(--text-muted)] outline-none transition-colors"
          />
        </form>

        <button
          type="button"
          onClick={() => void loadList(selectedMeterId)}
          className="h-8 px-3 rounded-lg text-[12.5px] font-medium bg-[var(--bg-elevated)] hover:bg-[var(--bg-hover)] text-[var(--text-primary)] border border-[var(--border)] transition-colors cursor-pointer"
        >
          Tìm kiếm
        </button>

        <label className="inline-flex items-center gap-2 px-3 h-8 rounded-lg bg-[var(--bg-surface)] border border-[var(--border)] cursor-pointer select-none">
          <input
            type="checkbox"
            checked={activeOnly}
            onChange={(e) => setActiveOnly(e.target.checked)}
            className="accent-[var(--accent)] rounded cursor-pointer"
          />
          <span className="text-[12.5px] text-[var(--text-secondary)]">
            Chỉ hiện công tơ đang hoạt động
          </span>
        </label>

        <span className="ml-auto text-[12px] text-[var(--text-muted)] tabular-nums">
          Tổng: <strong className="text-[var(--text-primary)]">{items.length}</strong> công tơ
        </span>
      </div>

      {/* Main Split View */}
      <div className="flex-1 min-h-0 grid grid-cols-1 lg:grid-cols-12 gap-3.5">
        {/* Left List */}
        <div className="cosmic-panel lg:col-span-7 flex flex-col min-h-0 rounded-xl bg-[var(--bg-surface)] border border-[var(--border)] overflow-hidden">
          <div className="overflow-auto flex-1">
            <table className="w-full border-collapse text-left">
              <thead className="sticky top-0 z-10 bg-[var(--bg-elevated)] border-b border-[var(--border)] text-[11px] font-semibold uppercase tracking-wider text-[var(--text-muted)]">
                <tr>
                  <th className="py-2.5 px-3">Mã hộ</th>
                  <th className="py-2.5 px-3">Khách hàng</th>
                  <th className="py-2.5 px-3">Nhóm</th>
                  <th className="py-2.5 px-3">Sê-ri công tơ</th>
                  <th className="py-2.5 px-3 text-right">Bắt đầu</th>
                  <th className="py-2.5 px-3 text-center">Trạng thái</th>
                </tr>
              </thead>
              <tbody className="divide-y divide-[var(--border)] text-[12.5px] selectable">
                {items.length === 0 ? (
                  <tr>
                    <td colSpan={6} className="py-14 text-center text-[var(--text-muted)]">
                      {loading ? 'Đang tải danh sách...' : 'Chưa có hộ khách hàng nào khớp bộ lọc.'}
                    </td>
                  </tr>
                ) : (
                  items.map((row) => {
                    const active = row.meterIsActive && row.customerIsActive;
                    const isSelected = row.meterId === selectedMeterId;
                    const isBusiness = row.customerType === 'Business';
                    return (
                      <tr
                        key={row.meterId}
                        onClick={() => {
                          setSelectedMeterId(row.meterId);
                          populateForm(row);
                        }}
                        className={`cursor-pointer transition-colors ${
                          isSelected
                            ? 'bg-[var(--accent-soft)]'
                            : 'hover:bg-[var(--bg-hover)]'
                        }`}
                      >
                        <td className="py-2.5 px-3 font-mono font-semibold text-[var(--accent-text)]">
                          <div>{row.customerCode}</div>
                          {row.linkedUsername && (
                            <div className="text-[10.5px] font-normal text-[var(--text-muted)]">
                              @{row.linkedUsername}
                            </div>
                          )}
                        </td>
                        <td className="py-2.5 px-3">
                          <div className="font-medium text-[var(--text-primary)] truncate max-w-[160px]">
                            {row.fullName}
                          </div>
                          <div className="text-[11px] text-[var(--text-muted)] truncate max-w-[160px]">
                            {row.address}
                          </div>
                        </td>
                        <td className="py-2.5 px-3">
                          <span
                            className={`inline-flex px-2 py-0.5 rounded-md text-[11px] font-medium ${
                              isBusiness
                                ? 'bg-amber-500/15 text-amber-400'
                                : 'bg-[var(--bg-elevated)] text-[var(--text-secondary)]'
                            }`}
                          >
                            {isBusiness ? 'Kinh doanh' : 'Sinh hoạt'}
                          </span>
                        </td>
                        <td className="py-2.5 px-3 font-mono text-[var(--text-secondary)]">
                          <div>{row.meterSerialNumber}</div>
                          <div className="text-[10.5px] text-[var(--text-muted)]">
                            Đầu: {formatNumber(row.initialIndex)}
                          </div>
                        </td>
                        <td className="py-2.5 px-3 text-right tabular-nums text-[var(--text-secondary)]">
                          {formatPeriod(row.startYear, row.startMonth)}
                        </td>
                        <td className="py-2.5 px-3 text-center">
                          <span
                            className={`inline-flex items-center gap-1 px-2 py-0.5 rounded-full text-[11px] font-medium ${
                              active
                                ? 'bg-[var(--success-soft)] text-[var(--success-text)]'
                                : 'bg-[var(--bg-elevated)] text-[var(--text-muted)]'
                            }`}
                          >
                            {active ? (
                              <>
                                <UserCheck className="w-3 h-3" /> Hoạt động
                              </>
                            ) : (
                              <>
                                <UserX className="w-3 h-3" /> Ngừng
                              </>
                            )}
                          </span>
                        </td>
                      </tr>
                    );
                  })
                )}
              </tbody>
            </table>
          </div>
        </div>

        {/* Right Form Inspector */}
        <div className="cosmic-panel lg:col-span-5 flex flex-col min-h-0 rounded-xl bg-[var(--bg-surface)] border border-[var(--border)] overflow-hidden">
          <div className="px-4 py-3 border-b border-[var(--border)] bg-[var(--bg-elevated)] flex flex-wrap items-center justify-between gap-2">
            <div>
              <h2 className="text-[13.5px] font-semibold text-[var(--text-primary)]">
                {editingCustomerId
                  ? `Hồ sơ hộ ${customerCode || ''}`
                  : 'Thêm hộ & công tơ mới'}
              </h2>
              <p className="text-[11.5px] text-[var(--text-muted)]">
                {editingCustomerId
                  ? 'Cập nhật thông tin định danh hoặc đổi công tơ giữa kỳ'
                  : 'Nhập đầy đủ thông tin hộ tiêu thụ điện mới'}
              </p>
            </div>
            {selectedItem && (
              <div className="flex flex-wrap items-center gap-1.5">
                <button
                  type="button"
                  disabled={saving}
                  onClick={() =>
                    setContractModalTarget({
                      customerId: selectedItem.customerId,
                      contractId: selectedItem.contractId ?? null,
                      isNewlyRegistered: false,
                    })
                  }
                  title="Xem và xuất Hợp đồng mua bán điện (DOC/PDF/Điện tử)"
                  className="h-7 px-2.5 rounded-md text-[11.5px] font-medium flex items-center gap-1 bg-emerald-500/15 text-emerald-400 border border-emerald-500/30 hover:opacity-85 transition-opacity cursor-pointer"
                >
                  <FileText className="w-3 h-3" />
                  Hợp đồng
                </button>
                {canEdit && isSelectedActive && (
                  <button
                    type="button"
                    disabled={saving}
                    onClick={() => setReplaceModalOpen(true)}
                    className="h-7 px-2.5 rounded-md text-[11.5px] font-medium flex items-center gap-1 bg-[var(--accent-soft)] text-[var(--accent-text)] hover:opacity-85 transition-opacity cursor-pointer"
                  >
                    <ArrowLeftRight className="w-3 h-3" />
                    Đổi công tơ
                  </button>
                )}
                {canEdit && (
                  <>
                    <button
                      type="button"
                      disabled={saving}
                      onClick={() => setConfirmToggleOpen(true)}
                      className={`h-7 px-2.5 rounded-md text-[11.5px] font-medium flex items-center gap-1 border transition-colors cursor-pointer ${
                        isSelectedActive
                          ? 'bg-[var(--danger-soft)] text-[var(--danger-text)] border-transparent hover:opacity-85'
                          : 'bg-[var(--success-soft)] text-[var(--success-text)] border-transparent hover:opacity-85'
                      }`}
                    >
                      <Power className="w-3 h-3" />
                      {isSelectedActive ? 'Ngừng' : 'Kích hoạt'}
                    </button>
                    <button
                      type="button"
                      disabled={saving}
                      onClick={() => setConfirmDeleteOpen(true)}
                      title="Xóa vĩnh viễn khách hàng và toàn bộ dữ liệu liên quan"
                      className="h-7 px-2.5 rounded-md text-[11.5px] font-medium flex items-center gap-1 bg-[var(--danger-soft)] text-[var(--danger-text)] border border-[var(--danger)]/30 hover:opacity-85 transition-opacity cursor-pointer disabled:opacity-40 disabled:cursor-not-allowed"
                    >
                      <Trash2 className="w-3 h-3" />
                      Xóa
                    </button>
                  </>
                )}
              </div>
            )}
          </div>

          <form onSubmit={handleSave} className="flex-1 overflow-y-auto p-4 space-y-3.5">
            {formError && (
              <div className="p-2.5 rounded-lg bg-[var(--danger-soft)] border border-[var(--danger)]/30 text-[12px] text-[var(--danger-text)]">
                {formError}
              </div>
            )}

            <div className="grid grid-cols-2 gap-3">
              <div>
                <label className="block text-[11.5px] font-medium text-[var(--text-secondary)] mb-1">
                  Mã khách hàng *
                </label>
                <input
                  type="text"
                  disabled={!canEdit}
                  value={customerCode}
                  onChange={(e) => {
                    const val = e.target.value;
                    setCustomerCode(val);
                    if (!editingCustomerId && !accountUsernameTouched) {
                      setAccountUsername(val.trim().toLowerCase().replace(/\s+/g, ''));
                    }
                  }}
                  placeholder="VD: KH004"
                  className="w-full h-8.5 px-2.5 rounded-lg bg-[var(--bg-input)] border border-[var(--border)] focus:border-[var(--accent)] text-[13px] font-mono uppercase text-[var(--text-primary)] outline-none disabled:opacity-60"
                />
              </div>

              <div>
                <label className="block text-[11.5px] font-medium text-[var(--text-secondary)] mb-1">
                  Nhóm khách hàng *
                </label>
                <select
                  disabled={!canEdit}
                  value={customerType}
                  onChange={(e) => setCustomerType(e.target.value as CustomerType)}
                  className="w-full h-8.5 px-2.5 rounded-lg bg-[var(--bg-input)] border border-[var(--border)] text-[12.5px] text-[var(--text-primary)] outline-none disabled:opacity-60"
                >
                  <option value="Household">Sinh hoạt</option>
                  <option value="Business">Kinh doanh / Dịch vụ</option>
                </select>
              </div>
            </div>

            <div className="grid grid-cols-2 gap-3">
              <div>
                <label className="block text-[11.5px] font-medium text-[var(--text-secondary)] mb-1">
                  Họ và tên chủ hộ *
                </label>
                <input
                  type="text"
                  disabled={!canEdit}
                  value={fullName}
                  onChange={(e) => setFullName(e.target.value)}
                  placeholder="VD: Phạm Minh Tuấn"
                  className="w-full h-8.5 px-2.5 rounded-lg bg-[var(--bg-input)] border border-[var(--border)] focus:border-[var(--accent)] text-[13px] text-[var(--text-primary)] outline-none disabled:opacity-60"
                />
              </div>

              <div>
                <label className="block text-[11.5px] font-medium text-[var(--text-secondary)] mb-1">
                  Số sê-ri công tơ *
                </label>
                <input
                  type="text"
                  disabled={!canEdit}
                  value={meterSerialNumber}
                  onChange={(e) => setMeterSerialNumber(e.target.value)}
                  placeholder="VD: CT-2026-0004"
                  className="w-full h-8.5 px-2.5 rounded-lg bg-[var(--bg-input)] border border-[var(--border)] focus:border-[var(--accent)] text-[13px] font-mono uppercase text-[var(--text-primary)] outline-none disabled:opacity-60"
                />
              </div>
            </div>

            <div>
              <label className="block text-[11.5px] font-medium text-[var(--text-secondary)] mb-1">
                Địa chỉ sử dụng điện *
              </label>
              <input
                type="text"
                disabled={!canEdit}
                value={address}
                onChange={(e) => setAddress(e.target.value)}
                placeholder="Số nhà, đường, phường/xã..."
                className="w-full h-8.5 px-2.5 rounded-lg bg-[var(--bg-input)] border border-[var(--border)] focus:border-[var(--accent)] text-[13px] text-[var(--text-primary)] outline-none disabled:opacity-60"
              />
            </div>

            <div className="grid grid-cols-2 gap-3">
              <div>
                <label className="block text-[11.5px] font-medium text-[var(--text-secondary)] mb-1">
                  CCCD / Mã số thuế
                </label>
                <input
                  type="text"
                  disabled={!canEdit}
                  value={cccdMst}
                  onChange={(e) => setCccdMst(e.target.value)}
                  placeholder="VD: 001095012345"
                  className="w-full h-8.5 px-2.5 rounded-lg bg-[var(--bg-input)] border border-[var(--border)] focus:border-[var(--accent)] text-[13px] font-mono text-[var(--text-primary)] outline-none disabled:opacity-60"
                />
              </div>

              <div>
                <div className="flex items-center justify-between mb-1">
                  <label className="block text-[11.5px] font-medium text-[var(--text-secondary)]">
                    Số điện thoại (tối đa 10 số)
                  </label>
                  <span
                    className={`text-[10.5px] font-mono tabular-nums ${
                      phone.length > 10
                        ? 'text-[var(--danger-text)] font-semibold'
                        : 'text-[var(--text-muted)]'
                    }`}
                  >
                    {phone.length}/10
                  </span>
                </div>
                <input
                  type="tel"
                  inputMode="numeric"
                  maxLength={10}
                  disabled={!canEdit}
                  value={phone}
                  onChange={(e) => setPhone(e.target.value.replace(/\D/g, '').slice(0, 10))}
                  placeholder="VD: 0912345678"
                  className="w-full h-8.5 px-2.5 rounded-lg bg-[var(--bg-input)] border border-[var(--border)] focus:border-[var(--accent)] text-[13px] font-mono text-[var(--text-primary)] outline-none disabled:opacity-60"
                />
                {phone.length > 0 && (!/^\d+$/.test(phone) || phone.length > 10) && (
                  <p className="mt-0.5 text-[10.5px] text-[var(--danger-text)]">
                    Số điện thoại cũ đang vượt quá 10 số hoặc chứa ký tự không hợp lệ, vui lòng chỉnh lại.
                  </p>
                )}
              </div>
            </div>

            <div className="grid grid-cols-3 gap-3">
              <div className="col-span-2">
                <label className="block text-[11.5px] font-medium text-[var(--text-secondary)] mb-1">
                  Email nhận hợp đồng &amp; HĐĐT
                </label>
                <input
                  type="email"
                  disabled={!canEdit}
                  value={email}
                  onChange={(e) => setEmail(e.target.value)}
                  placeholder="VD: khachhang@example.com"
                  className="w-full h-8.5 px-2.5 rounded-lg bg-[var(--bg-input)] border border-[var(--border)] focus:border-[var(--accent)] text-[13px] text-[var(--text-primary)] outline-none disabled:opacity-60"
                />
              </div>

              <div>
                <label className="block text-[11.5px] font-medium text-[var(--text-secondary)] mb-1">
                  Số hộ dùng chung
                </label>
                <input
                  type="number"
                  min={1}
                  disabled={!canEdit}
                  value={householdCountInput}
                  onChange={(e) => setHouseholdCountInput(e.target.value)}
                  className="w-full h-8.5 px-2.5 rounded-lg bg-[var(--bg-input)] border border-[var(--border)] focus:border-[var(--accent)] text-[13px] font-mono tabular-nums text-[var(--text-primary)] outline-none disabled:opacity-60"
                />
              </div>
            </div>

            <div className="pt-2 border-t border-[var(--border)]">
              <div className="flex items-center justify-between mb-2">
                <span className="text-[11.5px] font-semibold uppercase tracking-wider text-[var(--text-muted)]">
                  Thông số khởi tạo công tơ
                </span>
                {hasReadingHistory && (
                  <span className="inline-flex items-center gap-1 text-[11px] text-[var(--warning-text)]">
                    <Lock className="w-3 h-3" /> Đã khóa do có lịch sử ghi điện
                  </span>
                )}
              </div>

              <div className="grid grid-cols-3 gap-2.5">
                <div>
                  <label className="block text-[11.5px] font-medium text-[var(--text-secondary)] mb-1">
                    Tháng bắt đầu
                  </label>
                  <select
                    disabled={!canEdit || hasReadingHistory}
                    value={startMonth}
                    onChange={(e) => setStartMonth(Number(e.target.value))}
                    className="w-full h-8.5 px-2 rounded-lg bg-[var(--bg-input)] border border-[var(--border)] text-[12.5px] text-[var(--text-primary)] outline-none disabled:opacity-55"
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
                    Năm bắt đầu
                  </label>
                  <select
                    disabled={!canEdit || hasReadingHistory}
                    value={startYear}
                    onChange={(e) => setStartYear(Number(e.target.value))}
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
                    Chỉ số ban đầu
                  </label>
                  <input
                    type="text"
                    inputMode="numeric"
                    disabled={!canEdit || hasReadingHistory}
                    value={initialIndexInput}
                    onChange={(e) => setInitialIndexInput(e.target.value)}
                    className="w-full h-8.5 px-2.5 rounded-lg bg-[var(--bg-input)] border border-[var(--border)] focus:border-[var(--accent)] text-[13px] font-mono tabular-nums text-[var(--text-primary)] outline-none disabled:opacity-55"
                  />
                </div>
              </div>
            </div>

            <div className="pt-2 border-t border-[var(--border)]">
              <div className="flex items-center justify-between mb-2">
                <span className="text-[11.5px] font-semibold uppercase tracking-wider text-[var(--text-muted)] flex items-center gap-1.5">
                  <KeyRound className="w-3.5 h-3.5 text-[var(--accent-text)]" />
                  Tài khoản đăng nhập khách hàng
                </span>
                {!editingCustomerId ? (
                  <span className="text-[10.5px] px-2 py-0.5 rounded-full bg-[var(--accent-soft)] text-[var(--accent-text)] font-medium">
                    Bắt buộc
                  </span>
                ) : linkedUsername ? (
                  <span className="text-[10.5px] px-2 py-0.5 rounded-full bg-[var(--success-soft)] text-[var(--success-text)] font-medium">
                    Đã gắn tài khoản
                  </span>
                ) : (
                  <span className="text-[10.5px] px-2 py-0.5 rounded-full bg-[var(--warning-soft)] text-[var(--warning-text)] font-medium">
                    Chưa có tài khoản
                  </span>
                )}
              </div>

              {editingCustomerId && linkedUsername ? (
                <div className="p-2.5 rounded-lg bg-[var(--bg-elevated)] border border-[var(--border)] text-[12px] space-y-2.5">
                  <div>
                    <div className="text-[var(--text-secondary)]">
                      Tài khoản đang gắn:{' '}
                      <span className="font-mono font-semibold text-[var(--accent-text)]">
                        @{linkedUsername}
                      </span>
                    </div>
                    {!isAdmin && (
                      <div className="text-[11px] text-[var(--text-muted)] mt-0.5">
                        Khách hàng dùng tài khoản này để đăng nhập xem hóa đơn. Liên hệ Quản trị viên nếu cần xem hoặc đổi mật khẩu.
                      </div>
                    )}
                  </div>

                  {isAdmin && (
                    <div className="pt-2 border-t border-[var(--border)] space-y-2">
                      {loadingLinkedAccount ? (
                        <div className="flex items-center gap-1.5 text-[11px] text-[var(--text-muted)]">
                          <Loader2 className="w-3.5 h-3.5 animate-spin" /> Đang tải thông tin mật khẩu...
                        </div>
                      ) : linkedUserAccount ? (
                        <>
                          <div className="flex items-center justify-between gap-2">
                            <span className="text-[11px] text-[var(--text-secondary)]">
                              Mật khẩu hiện tại:
                            </span>
                            {linkedUserAccount.currentPassword ? (
                              <div className="inline-flex items-center gap-1">
                                <span className="font-mono font-semibold text-[12px] text-[var(--text-primary)] px-2 py-0.5 rounded bg-[var(--bg-input)] border border-[var(--border)]">
                                  {showLinkedCurrentPassword ? linkedUserAccount.currentPassword : '••••••••'}
                                </span>
                                <button
                                  type="button"
                                  onClick={() => setShowLinkedCurrentPassword((v) => !v)}
                                  title={showLinkedCurrentPassword ? 'Ẩn mật khẩu' : 'Hiện mật khẩu'}
                                  className="w-6.5 h-6.5 rounded flex items-center justify-center bg-[var(--bg-surface)] hover:bg-[var(--bg-hover)] text-[var(--text-secondary)] border border-[var(--border)] cursor-pointer"
                                >
                                  {showLinkedCurrentPassword ? <EyeOff className="w-3.5 h-3.5" /> : <Eye className="w-3.5 h-3.5" />}
                                </button>
                                <button
                                  type="button"
                                  onClick={() => void handleCopyLinkedPassword()}
                                  title="Sao chép mật khẩu"
                                  className="w-6.5 h-6.5 rounded flex items-center justify-center bg-[var(--bg-surface)] hover:bg-[var(--bg-hover)] text-[var(--text-secondary)] border border-[var(--border)] cursor-pointer"
                                >
                                  <Copy className="w-3 h-3" />
                                </button>
                              </div>
                            ) : (
                              <span className="text-[11px] italic text-[var(--text-muted)]">
                                Chưa đồng bộ (đặt mới bên dưới)
                              </span>
                            )}
                          </div>

                          <div className="flex items-center gap-2">
                            <div className="relative flex-1">
                              <input
                                type={showLinkedNewPassword ? 'text' : 'password'}
                                value={linkedNewPassword}
                                onChange={(e) => setLinkedNewPassword(e.target.value)}
                                placeholder="Nhập mật khẩu mới (>= 6 ký tự)"
                                className="w-full h-8 pl-2.5 pr-8 rounded-md bg-[var(--bg-input)] border border-[var(--border)] focus:border-[var(--accent)] text-[12.5px] text-[var(--text-primary)] outline-none"
                              />
                              <button
                                type="button"
                                onClick={() => setShowLinkedNewPassword((v) => !v)}
                                title={showLinkedNewPassword ? 'Ẩn mật khẩu' : 'Hiện mật khẩu'}
                                className="absolute right-2 top-1/2 -translate-y-1/2 text-[var(--text-muted)] hover:text-[var(--text-primary)] cursor-pointer"
                              >
                                {showLinkedNewPassword ? <EyeOff className="w-3.5 h-3.5" /> : <Eye className="w-3.5 h-3.5" />}
                              </button>
                            </div>
                            <button
                              type="button"
                              disabled={!linkedNewPassword || changingLinkedPassword}
                              onClick={() => void handleChangeLinkedPassword()}
                              className="h-8 px-2.5 rounded-md text-[11.5px] font-semibold bg-[var(--accent)] hover:bg-[var(--accent-hover)] text-white inline-flex items-center gap-1 cursor-pointer disabled:opacity-45 shrink-0"
                            >
                              {changingLinkedPassword ? (
                                <Loader2 className="w-3.5 h-3.5 animate-spin" />
                              ) : (
                                <KeyRound className="w-3.5 h-3.5" />
                              )}
                              Đổi mật khẩu
                            </button>
                          </div>
                        </>
                      ) : (
                        <div className="text-[11px] text-[var(--text-muted)]">
                          Không tìm thấy bản ghi tài khoản liên kết.
                        </div>
                      )}
                    </div>
                  )}
                </div>
              ) : (
                <div className="space-y-2">
                  <div className="grid grid-cols-2 gap-3">
                    <div>
                      <label className="block text-[11.5px] font-medium text-[var(--text-secondary)] mb-1">
                        Tên đăng nhập {!editingCustomerId ? '*' : ''}
                      </label>
                      <input
                        type="text"
                        disabled={!canEdit}
                        value={accountUsername}
                        onChange={(e) => {
                          setAccountUsernameTouched(true);
                          setAccountUsername(e.target.value);
                        }}
                        placeholder="VD: kh004"
                        className="w-full h-8.5 px-2.5 rounded-lg bg-[var(--bg-input)] border border-[var(--border)] focus:border-[var(--accent)] text-[13px] font-mono lowercase text-[var(--text-primary)] outline-none disabled:opacity-60"
                      />
                    </div>

                    <div>
                      <label className="block text-[11.5px] font-medium text-[var(--text-secondary)] mb-1">
                        Mật khẩu đăng nhập {!editingCustomerId ? '*' : ''}
                      </label>
                      <div className="relative">
                        <input
                          type={showAccountPassword ? 'text' : 'password'}
                          disabled={!canEdit}
                          value={accountPassword}
                          onChange={(e) => setAccountPassword(e.target.value)}
                          placeholder="Ít nhất 6 ký tự"
                          className="w-full h-8.5 pl-2.5 pr-8 rounded-lg bg-[var(--bg-input)] border border-[var(--border)] focus:border-[var(--accent)] text-[13px] text-[var(--text-primary)] outline-none disabled:opacity-60"
                        />
                        <button
                          type="button"
                          onClick={() => setShowAccountPassword((v) => !v)}
                          title={showAccountPassword ? 'Ẩn mật khẩu' : 'Hiện mật khẩu'}
                          className="absolute right-2 top-1/2 -translate-y-1/2 text-[var(--text-muted)] hover:text-[var(--text-primary)] cursor-pointer"
                        >
                          {showAccountPassword ? <EyeOff className="w-3.5 h-3.5" /> : <Eye className="w-3.5 h-3.5" />}
                        </button>
                      </div>
                    </div>
                  </div>
                  <p className="text-[11px] text-[var(--text-muted)]">
                    {!editingCustomerId
                      ? 'Khách hàng dùng tài khoản này để đăng nhập phần mềm và chỉ xem được hóa đơn tiền điện của riêng hộ mình.'
                      : 'Hộ này chưa có tài khoản khách hàng. Nhập tên đăng nhập & mật khẩu nếu muốn tạo và gắn ngay cho hộ.'}
                  </p>
                </div>
              )}
            </div>

            {canEdit && (
              <div className="pt-2 flex items-center justify-end gap-2">
                <button
                  type="button"
                  onClick={startNew}
                  className="h-8.5 px-3.5 rounded-lg text-[12.5px] font-medium bg-[var(--bg-elevated)] hover:bg-[var(--bg-hover)] text-[var(--text-secondary)] border border-[var(--border)] transition-colors cursor-pointer"
                >
                  Làm mới
                </button>
                <button
                  type="submit"
                  disabled={saving}
                  className="h-8.5 px-4 rounded-lg text-[12.5px] font-semibold bg-[var(--accent)] hover:bg-[var(--accent-hover)] text-white flex items-center gap-1.5 transition-colors cursor-pointer disabled:opacity-50"
                >
                  {saving ? (
                    <Loader2 className="w-3.5 h-3.5 animate-spin" />
                  ) : (
                    <Save className="w-3.5 h-3.5" />
                  )}
                  {editingCustomerId ? 'Lưu cập nhật' : 'Tạo hộ mới'}
                </button>
              </div>
            )}

            {replacements.length > 0 && (
              <div className="pt-3 border-t border-[var(--border)] space-y-2">
                <div className="text-[11.5px] font-semibold uppercase tracking-wider text-[var(--text-muted)]">
                  Lịch sử đổi công tơ ({replacements.length})
                </div>
                <div className="space-y-1.5">
                  {replacements.map((rep) => (
                    <div
                      key={rep.id}
                      className="p-2.5 rounded-lg bg-[var(--bg-elevated)] border border-[var(--border)] text-[11.5px] space-y-0.5"
                    >
                      <div className="flex items-center justify-between font-mono font-semibold text-[var(--text-primary)]">
                        <span>
                          {rep.oldMeterSerial} → {rep.newMeterSerial}
                        </span>
                        <span className="text-[var(--accent-text)]">
                          Kỳ {formatPeriod(rep.periodYear, rep.periodMonth)}
                        </span>
                      </div>
                      <div className="text-[var(--text-secondary)]">
                        Chốt cũ: {formatNumber(rep.oldMeterFinalIndex)} (+{formatNumber(rep.oldMeterKwh)} kWh) · Đầu mới: {formatNumber(rep.newMeterInitialIndex)}
                      </div>
                      <div className="text-[var(--text-muted)]">{rep.reason}</div>
                    </div>
                  ))}
                </div>
              </div>
            )}
          </form>
        </div>
      </div>

      <ConfirmModal
        open={confirmToggleOpen}
        title="Xác nhận trạng thái công tơ"
        message={
          selectedItem
            ? `Bạn muốn ${isSelectedActive ? 'ngừng sử dụng' : 'kích hoạt lại'} hộ ${selectedItem.customerCode} – công tơ ${selectedItem.meterSerialNumber}?\n\nDữ liệu lịch sử ghi điện và hóa đơn cũ luôn được giữ nguyên.`
            : ''
        }
        confirmLabel={isSelectedActive ? 'Ngừng sử dụng' : 'Kích hoạt lại'}
        variant={isSelectedActive ? 'danger' : 'primary'}
        busy={saving}
        onConfirm={() => void handleToggleActive()}
        onCancel={() => setConfirmToggleOpen(false)}
      />

      <ConfirmModal
        open={confirmDeleteOpen}
        title="Xóa vĩnh viễn khách hàng"
        message={
          selectedItem
            ? selectedItem.hasReadingHistory
              ? `Khách hàng ${selectedItem.customerCode} (${selectedItem.fullName}) ĐÃ CÓ lịch sử ghi điện / hóa đơn.\n\nNếu tiếp tục, hệ thống sẽ XÓA VĨNH VIỄN hồ sơ khách hàng, công tơ ${selectedItem.meterSerialNumber}, hợp đồng và toàn bộ chỉ số, hóa đơn, thanh toán liên quan. Thao tác này không thể hoàn tác!`
              : `Bạn có chắc muốn XÓA vĩnh viễn khách hàng ${selectedItem.customerCode} (${selectedItem.fullName}) và công tơ ${selectedItem.meterSerialNumber}?`
            : ''
        }
        confirmLabel="Xóa khách hàng"
        variant="danger"
        busy={saving}
        onConfirm={() => void handleDeleteMeter()}
        onCancel={() => setConfirmDeleteOpen(false)}
      />

      <ReplaceMeterModal
        open={replaceModalOpen}
        target={selectedItem}
        onClose={() => setReplaceModalOpen(false)}
        onSuccess={(rep) => void loadList(rep.newMeterId)}
        onToast={onToast}
      />

      <ContractExportModal
        open={contractModalTarget !== null}
        customerId={contractModalTarget?.customerId ?? null}
        contractId={contractModalTarget?.contractId ?? null}
        isNewlyRegistered={contractModalTarget?.isNewlyRegistered ?? false}
        onClose={() => setContractModalTarget(null)}
        onToast={onToast}
      />
    </div>
  );
};
