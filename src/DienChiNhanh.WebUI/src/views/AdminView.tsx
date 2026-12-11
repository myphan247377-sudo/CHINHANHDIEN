import React, { useCallback, useEffect, useState } from 'react';
import {
  Users,
  History,
  Plus,
  RefreshCw,
  Save,
  Lock,
  Unlock,
  Search,
  Loader2,
  Trash2,
  Landmark,
  PlugZap,
  CheckCircle2,
  AlertTriangle,
  Eye,
  EyeOff,
  Copy,
  KeyRound,
} from 'lucide-react';
import { BridgeError, invoke } from '../lib/bridge';
import { formatDateTime } from '../lib/format';
import {
  AuditLogDto,
  CustomerMeterDto,
  SePaySettingsViewDto,
  SePayTestConnectionResultDto,
  ToastItem,
  UserDto,
  UserRole,
} from '../lib/types';
import { ConfirmModal } from '../components/ConfirmModal';

interface AdminViewProps {
  currentUser: UserDto;
  onToast: (toast: Omit<ToastItem, 'id'>) => void;
}

const ROLE_OPTIONS: { value: UserRole; label: string }[] = [
  { value: 'Admin', label: 'Quản trị viên (Toàn quyền)' },
  { value: 'BranchDirector', label: 'Giám đốc Chi nhánh (Duyệt giá, cắt điện & báo cáo)' },
  { value: 'MeterReader', label: 'Nhân viên ghi điện (Hộ, Ghi điện & AMR)' },
  { value: 'BillingClerk', label: 'Nhân viên kinh doanh (Hợp đồng & Phát hành HĐĐT)' },
  { value: 'Cashier', label: 'Thu ngân (VietQR, Quầy & Đối soát)' },
  { value: 'Customer', label: 'Khách hàng (Gắn 1-1 với hộ mua điện)' },
];

export function formatRoleName(role: UserRole): string {
  switch (role) {
    case 'Admin':
      return 'Quản trị viên';
    case 'BranchDirector':
      return 'Giám đốc CN';
    case 'MeterReader':
      return 'NV Ghi điện';
    case 'BillingClerk':
      return 'NV Kinh doanh';
    case 'Cashier':
      return 'Thu ngân';
    case 'Customer':
      return 'Khách hàng';
    default:
      return role;
  }
}

export const AdminView: React.FC<AdminViewProps> = ({ currentUser, onToast }) => {
  const [subTab, setSubTab] = useState<'users' | 'audit' | 'sepay'>('users');

  // Users state
  const [users, setUsers] = useState<UserDto[]>([]);
  const [activeCustomers, setActiveCustomers] = useState<CustomerMeterDto[]>([]);
  const [selectedUserId, setSelectedUserId] = useState<number | null>(null);
  const [editingId, setEditingId] = useState<number | null>(null);
  const [username, setUsername] = useState('');
  const [fullName, setFullName] = useState('');
  const [role, setRole] = useState<UserRole>('MeterReader');
  const [customerId, setCustomerId] = useState<number | null>(null);
  const [password, setPassword] = useState('');
  const [userFormError, setUserFormError] = useState<string | null>(null);
  const [loadingUsers, setLoadingUsers] = useState(false);
  const [savingUser, setSavingUser] = useState(false);
  const [changingPassword, setChangingPassword] = useState(false);
  const [deleteTargetUser, setDeleteTargetUser] = useState<UserDto | null>(null);
  const [userSearch, setUserSearch] = useState('');
  const [roleFilter, setRoleFilter] = useState<'all' | 'customer' | 'staff'>('all');
  const [revealedPasswordIds, setRevealedPasswordIds] = useState<Record<number, boolean>>({});
  const [showFormCurrentPassword, setShowFormCurrentPassword] = useState(false);
  const [showFormNewPassword, setShowFormNewPassword] = useState(false);

  // Audit state
  const [logs, setLogs] = useState<AuditLogDto[]>([]);
  const [auditSearch, setAuditSearch] = useState('');
  const [loadingAudit, setLoadingAudit] = useState(false);

  // SePay config state
  const [sePayView, setSePayView] = useState<SePaySettingsViewDto | null>(null);
  const [sePayApiToken, setSePayApiToken] = useState('');
  const [sePayBankId, setSePayBankId] = useState('TPB');
  const [sePayBankName, setSePayBankName] = useState('TPBank');
  const [sePayAccountNumber, setSePayAccountNumber] = useState('10007032005');
  const [sePayHolderName, setSePayHolderName] = useState('PHAN VAN MY');
  const [sePayWebhookKey, setSePayWebhookKey] = useState('');
  const [loadingSePay, setLoadingSePay] = useState(false);
  const [savingSePay, setSavingSePay] = useState(false);
  const [testingSePay, setTestingSePay] = useState(false);
  const [sePayTestResult, setSePayTestResult] = useState<SePayTestConnectionResultDto | null>(null);

  const activeAdminCount = React.useMemo(
    () => users.filter((u) => u.role === 'Admin' && u.isActive).length,
    [users],
  );

  const canDeleteSubordinate = useCallback(
    (u: UserDto) =>
      currentUser.role === 'Admin' &&
      u.id !== currentUser.id &&
      !(u.role === 'Admin' && u.isActive && activeAdminCount <= 1),
    [currentUser.id, currentUser.role, activeAdminCount],
  );

  const uniqueActiveCustomers = React.useMemo(() => {
    const map = new Map<number, CustomerMeterDto>();
    for (const c of activeCustomers) {
      if (!map.has(c.customerId)) {
        map.set(c.customerId, c);
      }
    }
    return Array.from(map.values());
  }, [activeCustomers]);

  const filteredUsers = React.useMemo(() => {
    const q = userSearch.trim().toLowerCase();
    return users.filter((u) => {
      if (roleFilter === 'customer' && u.role !== 'Customer') return false;
      if (roleFilter === 'staff' && u.role === 'Customer') return false;
      if (!q) return true;
      return (
        u.username.toLowerCase().includes(q) ||
        u.fullName.toLowerCase().includes(q) ||
        (u.customerCode ?? '').toLowerCase().includes(q) ||
        (u.customerName ?? '').toLowerCase().includes(q)
      );
    });
  }, [users, userSearch, roleFilter]);

  const selectedUser = users.find((u) => u.id === selectedUserId) ?? null;

  const populateUser = useCallback((u: UserDto) => {
    setSelectedUserId(u.id);
    setEditingId(u.id);
    setUsername(u.username);
    setFullName(u.fullName);
    setRole(u.role);
    setCustomerId(u.customerId ?? null);
    setPassword('');
    setShowFormCurrentPassword(false);
    setShowFormNewPassword(false);
    setUserFormError(null);
  }, []);

  const startNewUser = () => {
    setSelectedUserId(null);
    setEditingId(null);
    setUsername('');
    setFullName('');
    setRole('MeterReader');
    setCustomerId(null);
    setPassword('');
    setShowFormCurrentPassword(false);
    setShowFormNewPassword(false);
    setUserFormError(null);
  };

  const loadUsers = useCallback(
    async (keepId?: number | null) => {
      setLoadingUsers(true);
      try {
        const [list, custs] = await Promise.all([
          invoke<UserDto[]>('users.list'),
          invoke<CustomerMeterDto[]>('customers.search', { searchText: '', activeOnly: true }).catch(() => []),
        ]);
        setUsers(list);
        setActiveCustomers(custs);
        const target = keepId !== undefined ? keepId : selectedUserId;
        const found = (target ? list.find((u) => u.id === target) : null) ?? list[0] ?? null;
        if (found) {
          populateUser(found);
        }
      } catch (err) {
        onToast({
          kind: 'error',
          title: 'Lỗi tải danh sách tài khoản',
          message: err instanceof Error ? err.message : String(err),
        });
      } finally {
        setLoadingUsers(false);
      }
    },
    [selectedUserId, populateUser, onToast],
  );

  const loadAudit = useCallback(async () => {
    setLoadingAudit(true);
    try {
      const data = await invoke<AuditLogDto[]>('audit.list', {
        searchText: auditSearch,
        limit: 200,
      });
      setLogs(data);
    } catch (err) {
      onToast({
        kind: 'error',
        title: 'Lỗi tải nhật ký thao tác',
        message: err instanceof Error ? err.message : String(err),
      });
    } finally {
      setLoadingAudit(false);
    }
  }, [auditSearch, onToast]);

  const loadSePaySettings = useCallback(async () => {
    setLoadingSePay(true);
    try {
      const cfg = await invoke<SePaySettingsViewDto>('sepay.getSettings');
      setSePayView(cfg);
      setSePayBankId(cfg.bankId || 'TPB');
      setSePayBankName(cfg.bankName || 'TPBank');
      setSePayAccountNumber(cfg.accountNumber || '10007032005');
      setSePayHolderName(cfg.accountHolderName || 'PHAN VAN MY');
      setSePayApiToken('');
      setSePayWebhookKey('');
    } catch (err) {
      onToast({
        kind: 'error',
        title: 'Lỗi tải cấu hình SePay',
        message: err instanceof Error ? err.message : String(err),
      });
    } finally {
      setLoadingSePay(false);
    }
  }, [onToast]);

  useEffect(() => {
    if (subTab === 'users') {
      void loadUsers(undefined);
    } else if (subTab === 'audit') {
      void loadAudit();
    } else {
      void loadSePaySettings();
    }
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [subTab]);

  const handleSaveUser = async (e: React.FormEvent) => {
    e.preventDefault();
    if (savingUser) return;
    setUserFormError(null);
    setSavingUser(true);
    try {
      const saved = await invoke<UserDto>('users.save', {
        id: editingId,
        username,
        fullName,
        role,
        password: password || null,
        customerId: role === 'Customer' ? customerId : null,
      });
      onToast({
        kind: 'success',
        message: `Đã lưu tài khoản '${saved.username}' (${formatRoleName(saved.role)}).`,
      });
      await loadUsers(saved.id);
    } catch (err) {
      const msg =
        err instanceof BridgeError
          ? err.message
          : err instanceof Error
            ? err.message
            : String(err);
      setUserFormError(msg);
      onToast({ kind: 'error', message: msg });
    } finally {
      setSavingUser(false);
    }
  };

  const handleToggleUserActive = async (u: UserDto) => {
    if (savingUser) return;
    setSavingUser(true);
    try {
      await invoke('users.setActive', {
        userId: u.id,
        isActive: !u.isActive,
      });
      onToast({
        kind: 'success',
        message: !u.isActive
          ? `Đã mở khóa tài khoản '${u.username}'.`
          : `Đã khóa tài khoản '${u.username}'.`,
      });
      await loadUsers(u.id);
    } catch (err) {
      onToast({
        kind: 'error',
        message: err instanceof Error ? err.message : String(err),
      });
    } finally {
      setSavingUser(false);
    }
  };

  const handleCopyUserPassword = async (u: UserDto) => {
    if (!u.currentPassword) return;
    try {
      await navigator.clipboard.writeText(u.currentPassword);
      onToast({
        kind: 'success',
        message: `Đã sao chép mật khẩu tài khoản '${u.username}'.`,
      });
    } catch {
      onToast({
        kind: 'info',
        message: `Mật khẩu tài khoản '${u.username}': ${u.currentPassword}`,
      });
    }
  };

  const handleChangePasswordQuick = async () => {
    if (!editingId || changingPassword || savingUser) return;
    setUserFormError(null);
    setChangingPassword(true);
    try {
      const updated = await invoke<UserDto>('users.changePassword', {
        userId: editingId,
        newPassword: password,
      });
      setUsers((prev) => prev.map((u) => (u.id === updated.id ? updated : u)));
      setPassword('');
      setShowFormCurrentPassword(true);
      setShowFormNewPassword(false);
      onToast({
        kind: 'success',
        message: `Đã đổi mật khẩu cho tài khoản '${updated.username}'.`,
      });
    } catch (err) {
      const msg =
        err instanceof BridgeError
          ? err.message
          : err instanceof Error
            ? err.message
            : String(err);
      setUserFormError(msg);
      onToast({ kind: 'error', message: msg });
    } finally {
      setChangingPassword(false);
    }
  };

  const handleDeleteUser = async () => {
    const target = deleteTargetUser;
    if (!target || savingUser) return;
    setSavingUser(true);
    try {
      await invoke('users.delete', { userId: target.id });
      setDeleteTargetUser(null);
      if (editingId === target.id) {
        startNewUser();
      }
      onToast({
        kind: 'success',
        message: `Đã xóa vĩnh viễn tài khoản '@${target.username}' (${target.fullName}).`,
      });
      await loadUsers(editingId === target.id ? null : selectedUserId);
      await loadAudit();
    } catch (err) {
      onToast({
        kind: 'error',
        title: 'Không thể xóa tài khoản',
        message: err instanceof Error ? err.message : String(err),
      });
    } finally {
      setSavingUser(false);
    }
  };

  const handleSaveSePaySettings = async (e: React.FormEvent) => {
    e.preventDefault();
    if (savingSePay) return;
    setSavingSePay(true);
    try {
      const saved = await invoke<SePaySettingsViewDto>('sepay.saveSettings', {
        apiToken: sePayApiToken.trim() || null,
        bankId: sePayBankId.trim() || 'TPB',
        bankName: sePayBankName.trim() || 'TPBank',
        accountNumber: sePayAccountNumber.trim() || '10007032005',
        accountHolderName: sePayHolderName.trim() || 'PHAN VAN MY',
        webhookApiKey: sePayWebhookKey.trim() || null,
      });
      setSePayView(saved);
      setSePayApiToken('');
      setSePayWebhookKey('');
      onToast({
        kind: 'success',
        message: `Đã lưu cấu hình SePay cho ${saved.bankName} (${saved.accountNumber}).`,
      });
    } catch (err) {
      onToast({
        kind: 'error',
        title: 'Không thể lưu cấu hình SePay',
        message: err instanceof Error ? err.message : String(err),
      });
    } finally {
      setSavingSePay(false);
    }
  };

  const handleTestSePayConnection = async () => {
    if (testingSePay) return;
    setTestingSePay(true);
    setSePayTestResult(null);
    try {
      const res = await invoke<SePayTestConnectionResultDto>('sepay.testConnection', {
        apiToken: sePayApiToken.trim() || null,
      });
      setSePayTestResult(res);
      onToast({
        kind: res.success ? 'success' : 'error',
        title: res.success ? 'Kết nối SePay thành công' : 'Kiểm tra kết nối SePay thất bại',
        message: res.message,
      });
    } catch (err) {
      onToast({
        kind: 'error',
        title: 'Lỗi kiểm tra kết nối SePay',
        message: err instanceof Error ? err.message : String(err),
      });
    } finally {
      setTestingSePay(false);
    }
  };

  return (
    <div className="h-full flex flex-col gap-3.5 animate-fade-in">
      {/* Header */}
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div>
          <h1 className="text-[17px] font-semibold tracking-tight text-[var(--text-primary)]">
            07. Quản trị tài khoản &amp; Nhật ký thao tác
          </h1>
          <p className="text-[12px] text-[var(--text-muted)]">
            Phân quyền 6 vai trò (mỗi tài khoản Khách hàng gắn 1-1 với khách hàng đang mua điện) và theo dõi Audit Log.
          </p>
        </div>

        <div className="inline-flex p-0.5 rounded-lg bg-[var(--bg-surface)] border border-[var(--border)]">
          <button
            type="button"
            onClick={() => setSubTab('users')}
            className={`px-3 h-7.5 rounded-md text-[12px] font-medium flex items-center gap-1.5 cursor-pointer transition-colors ${
              subTab === 'users'
                ? 'bg-[var(--accent)] text-white'
                : 'text-[var(--text-secondary)] hover:text-[var(--text-primary)]'
            }`}
          >
            <Users className="w-3.5 h-3.5" />
            Tài khoản &amp; Phân quyền
          </button>
          <button
            type="button"
            onClick={() => setSubTab('audit')}
            className={`px-3 h-7.5 rounded-md text-[12px] font-medium flex items-center gap-1.5 cursor-pointer transition-colors ${
              subTab === 'audit'
                ? 'bg-[var(--accent)] text-white'
                : 'text-[var(--text-secondary)] hover:text-[var(--text-primary)]'
            }`}
          >
            <History className="w-3.5 h-3.5" />
            Nhật ký thao tác (Audit Log)
          </button>
          <button
            type="button"
            onClick={() => setSubTab('sepay')}
            className={`px-3 h-7.5 rounded-md text-[12px] font-medium flex items-center gap-1.5 cursor-pointer transition-colors ${
              subTab === 'sepay'
                ? 'bg-[var(--accent)] text-white'
                : 'text-[var(--text-secondary)] hover:text-[var(--text-primary)]'
            }`}
          >
            <Landmark className="w-3.5 h-3.5" />
            Cấu hình SePay
          </button>
        </div>
      </div>

      {subTab === 'users' ? (
        <div className="flex-1 min-h-0 grid grid-cols-1 lg:grid-cols-12 gap-3.5">
          {/* Users Table */}
          <div className="cosmic-panel lg:col-span-7 flex flex-col min-h-0 rounded-xl bg-[var(--bg-surface)] border border-[var(--border)] overflow-hidden">
            <div className="px-4 py-2.5 border-b border-[var(--border)] bg-[var(--bg-elevated)] space-y-2">
              <div className="flex items-center justify-between gap-2">
                <span className="text-[12px] font-semibold text-[var(--text-primary)]">
                  Danh sách tài khoản ({filteredUsers.length}/{users.length})
                </span>
                <div className="flex items-center gap-1.5">
                  <button
                    type="button"
                    disabled={loadingUsers}
                    onClick={() => void loadUsers(selectedUserId)}
                    className="h-7 px-2.5 rounded-md text-[11.5px] font-medium bg-[var(--bg-surface)] hover:bg-[var(--bg-hover)] text-[var(--text-secondary)] border border-[var(--border)] flex items-center gap-1 cursor-pointer"
                  >
                    <RefreshCw className={`w-3 h-3 ${loadingUsers ? 'animate-spin' : ''}`} />
                    Tải lại
                  </button>
                  <button
                    type="button"
                    onClick={startNewUser}
                    className="h-7 px-2.5 rounded-md text-[11.5px] font-semibold bg-[var(--accent)] hover:bg-[var(--accent-hover)] text-white flex items-center gap-1 cursor-pointer"
                  >
                    <Plus className="w-3 h-3" /> Thêm tài khoản
                  </button>
                </div>
              </div>

              <div className="flex flex-wrap items-center gap-2">
                <div className="relative flex-1 min-w-[180px]">
                  <Search className="w-3.5 h-3.5 text-[var(--text-muted)] absolute left-2.5 top-1/2 -translate-y-1/2" />
                  <input
                    type="text"
                    value={userSearch}
                    onChange={(e) => setUserSearch(e.target.value)}
                    placeholder="Tìm tài khoản, họ tên, mã khách hàng..."
                    className="w-full h-7.5 pl-8 pr-2.5 rounded-md bg-[var(--bg-input)] border border-[var(--border)] focus:border-[var(--accent)] text-[12px] text-[var(--text-primary)] outline-none"
                  />
                </div>
                <div className="inline-flex p-0.5 rounded-md bg-[var(--bg-surface)] border border-[var(--border)] text-[11px]">
                  {(
                    [
                      { key: 'all', label: 'Tất cả' },
                      { key: 'customer', label: 'Khách hàng' },
                      { key: 'staff', label: 'Nhân viên & QT' },
                    ] as const
                  ).map((f) => (
                    <button
                      key={f.key}
                      type="button"
                      onClick={() => setRoleFilter(f.key)}
                      className={`px-2 py-1 rounded font-medium cursor-pointer transition-colors ${
                        roleFilter === f.key
                          ? 'bg-[var(--accent)] text-white'
                          : 'text-[var(--text-secondary)] hover:text-[var(--text-primary)]'
                      }`}
                    >
                      {f.label}
                    </button>
                  ))}
                </div>
              </div>
            </div>

            <div className="flex-1 overflow-auto">
              <table className="w-full border-collapse text-left text-[12.5px]">
                <thead className="sticky top-0 bg-[var(--bg-elevated)] border-b border-[var(--border)] text-[11px] uppercase tracking-wider text-[var(--text-muted)]">
                  <tr>
                    <th className="py-2.5 px-3">Tài khoản</th>
                    <th className="py-2.5 px-3">Họ tên</th>
                    <th className="py-2.5 px-3">Vai trò</th>
                    <th className="py-2.5 px-3">Mật khẩu</th>
                    <th className="py-2.5 px-3 text-center">Trạng thái</th>
                    <th className="py-2.5 px-3 text-right">Thao tác</th>
                  </tr>
                </thead>
                <tbody className="divide-y divide-[var(--border)]">
                  {filteredUsers.map((u) => {
                    const selected = u.id === selectedUserId;
                    const isRevealed = Boolean(revealedPasswordIds[u.id]);
                    return (
                      <tr
                        key={u.id}
                        onClick={() => populateUser(u)}
                        className={`cursor-pointer transition-colors ${
                          selected ? 'bg-[var(--accent-soft)]' : 'hover:bg-[var(--bg-hover)]'
                        }`}
                      >
                        <td className="py-2.5 px-3 font-mono font-semibold text-[var(--accent-text)]">
                          {u.username}
                          {u.id === currentUser.id && (
                            <span className="ml-1.5 text-[10px] px-1.5 py-0.5 rounded bg-[var(--bg-elevated)] text-[var(--text-muted)]">
                              Bạn
                            </span>
                          )}
                        </td>
                        <td className="py-2.5 px-3 font-medium text-[var(--text-primary)]">
                          {u.fullName}
                        </td>
                        <td className="py-2.5 px-3">
                          <span className="px-2 py-0.5 rounded-md text-[11px] font-medium bg-[var(--bg-elevated)] border border-[var(--border)] text-[var(--text-secondary)]">
                            {formatRoleName(u.role)}
                          </span>
                          {u.role === 'Customer' && (
                            <div className="mt-1 text-[10.5px] font-mono">
                              {u.customerId ? (
                                <span className="text-[var(--accent-text)]">
                                  Hộ {u.customerCode} – {u.customerName}
                                </span>
                              ) : (
                                <span className="text-[var(--warning-text)]">
                                  Chưa gắn hộ mua điện
                                </span>
                              )}
                            </div>
                          )}
                        </td>
                        <td className="py-2.5 px-3" onClick={(e) => e.stopPropagation()}>
                          {u.currentPassword ? (
                            <div className="inline-flex items-center gap-1">
                              <span className="font-mono text-[12px] text-[var(--text-primary)] min-w-[70px]">
                                {isRevealed ? u.currentPassword : '••••••••'}
                              </span>
                              <button
                                type="button"
                                onClick={() =>
                                  setRevealedPasswordIds((prev) => ({
                                    ...prev,
                                    [u.id]: !prev[u.id],
                                  }))
                                }
                                title={isRevealed ? 'Ẩn mật khẩu' : 'Hiện mật khẩu'}
                                className="w-6 h-6 rounded flex items-center justify-center text-[var(--text-muted)] hover:text-[var(--text-primary)] hover:bg-[var(--bg-hover)] cursor-pointer"
                              >
                                {isRevealed ? <EyeOff className="w-3.5 h-3.5" /> : <Eye className="w-3.5 h-3.5" />}
                              </button>
                              <button
                                type="button"
                                onClick={() => void handleCopyUserPassword(u)}
                                title="Sao chép mật khẩu"
                                className="w-6 h-6 rounded flex items-center justify-center text-[var(--text-muted)] hover:text-[var(--text-primary)] hover:bg-[var(--bg-hover)] cursor-pointer"
                              >
                                <Copy className="w-3 h-3" />
                              </button>
                            </div>
                          ) : (
                            <span className="text-[11px] text-[var(--text-muted)] italic">
                              Chưa đồng bộ
                            </span>
                          )}
                        </td>
                        <td className="py-2.5 px-3 text-center">
                          <span
                            className={`px-2 py-0.5 rounded-full text-[11px] font-medium ${
                              u.isActive
                                ? 'bg-[var(--success-soft)] text-[var(--success-text)]'
                                : 'bg-[var(--danger-soft)] text-[var(--danger-text)]'
                            }`}
                          >
                            {u.isActive ? 'Hoạt động' : 'Đã khóa'}
                          </span>
                        </td>
                        <td className="py-2.5 px-3 text-right" onClick={(e) => e.stopPropagation()}>
                          {canDeleteSubordinate(u) ? (
                            <button
                              type="button"
                              disabled={savingUser}
                              onClick={() => setDeleteTargetUser(u)}
                              title={`Xóa vĩnh viễn tài khoản '${u.username}'`}
                              className="h-6.5 px-2 rounded-md text-[11px] font-medium bg-[var(--danger-soft)] text-[var(--danger-text)] border border-[var(--danger)]/30 hover:opacity-85 inline-flex items-center gap-1 cursor-pointer disabled:opacity-50"
                            >
                              <Trash2 className="w-3 h-3" /> Xóa
                            </button>
                          ) : (
                            <span className="text-[10.5px] text-[var(--text-muted)]">
                              {u.id === currentUser.id ? 'Tài khoản của bạn' : 'Admin gốc'}
                            </span>
                          )}
                        </td>
                      </tr>
                    );
                  })}
                </tbody>
              </table>
            </div>
          </div>

          {/* Right Form */}
          <div className="cosmic-panel lg:col-span-5 flex flex-col min-h-0 rounded-xl bg-[var(--bg-surface)] border border-[var(--border)] overflow-hidden">
            <div className="px-4 py-3 border-b border-[var(--border)] bg-[var(--bg-elevated)] flex items-center justify-between">
              <h2 className="text-[13.5px] font-semibold text-[var(--text-primary)]">
                {editingId ? `Sửa tài khoản: ${username}` : 'Tạo tài khoản mới'}
              </h2>
              {editingId && selectedUserId && (
                <div className="flex items-center gap-1.5">
                  <button
                    type="button"
                    disabled={savingUser}
                    onClick={() => {
                      const target = users.find((x) => x.id === selectedUserId);
                      if (target) void handleToggleUserActive(target);
                    }}
                    className="h-7 px-2.5 rounded-md text-[11.5px] font-medium bg-[var(--bg-surface)] hover:bg-[var(--bg-hover)] text-[var(--text-secondary)] border border-[var(--border)] flex items-center gap-1 cursor-pointer"
                  >
                    {users.find((x) => x.id === selectedUserId)?.isActive ? (
                      <>
                        <Lock className="w-3 h-3" /> Khóa
                      </>
                    ) : (
                      <>
                        <Unlock className="w-3 h-3" /> Mở khóa
                      </>
                    )}
                  </button>
                  {(() => {
                    const target = users.find((x) => x.id === selectedUserId);
                    return target && canDeleteSubordinate(target) ? (
                      <button
                        type="button"
                        disabled={savingUser}
                        onClick={() => setDeleteTargetUser(target)}
                        className="h-7 px-2.5 rounded-md text-[11.5px] font-medium bg-[var(--danger-soft)] text-[var(--danger-text)] border border-[var(--danger)]/30 hover:opacity-85 flex items-center gap-1 cursor-pointer"
                      >
                        <Trash2 className="w-3 h-3" /> Xóa
                      </button>
                    ) : null;
                  })()}
                </div>
              )}
            </div>

            <form onSubmit={(e) => void handleSaveUser(e)} className="p-4 space-y-3.5 overflow-y-auto flex-1">
              {userFormError && (
                <div className="p-2.5 rounded-lg bg-[var(--danger-soft)] border border-[var(--danger)]/30 text-[12px] text-[var(--danger-text)]">
                  {userFormError}
                </div>
              )}

              <div>
                <label className="block text-[11.5px] font-medium text-[var(--text-secondary)] mb-1">
                  Tên đăng nhập *
                </label>
                <input
                  type="text"
                  value={username}
                  onChange={(e) => setUsername(e.target.value)}
                  placeholder="VD: nhanvien1"
                  className="w-full h-8.5 px-2.5 rounded-lg bg-[var(--bg-input)] border border-[var(--border)] focus:border-[var(--accent)] font-mono text-[13px] text-[var(--text-primary)] outline-none"
                />
              </div>

              <div>
                <label className="block text-[11.5px] font-medium text-[var(--text-secondary)] mb-1">
                  Họ và tên nhân viên *
                </label>
                <input
                  type="text"
                  value={fullName}
                  onChange={(e) => setFullName(e.target.value)}
                  placeholder="VD: Phạm Thị Lan"
                  className="w-full h-8.5 px-2.5 rounded-lg bg-[var(--bg-input)] border border-[var(--border)] focus:border-[var(--accent)] text-[13px] text-[var(--text-primary)] outline-none"
                />
              </div>

              <div>
                <label className="block text-[11.5px] font-medium text-[var(--text-secondary)] mb-1">
                  Vai trò phân quyền *
                </label>
                <select
                  value={role}
                  onChange={(e) => {
                    const nextRole = e.target.value as UserRole;
                    setRole(nextRole);
                    if (nextRole !== 'Customer') {
                      setCustomerId(null);
                    }
                  }}
                  className="w-full h-8.5 px-2.5 rounded-lg bg-[var(--bg-input)] border border-[var(--border)] text-[12.5px] text-[var(--text-primary)] outline-none"
                >
                  {ROLE_OPTIONS.map((opt) => (
                    <option key={opt.value} value={opt.value}>
                      {opt.label}
                    </option>
                  ))}
                </select>
              </div>

              {role === 'Customer' && (
                <div>
                  <label className="block text-[11.5px] font-medium text-[var(--text-secondary)] mb-1">
                    Khách hàng đang mua điện tại chi nhánh (Gắn 1-1) *
                  </label>
                  <select
                    value={customerId ?? ''}
                    onChange={(e) => {
                      const nextCid = e.target.value ? Number(e.target.value) : null;
                      setCustomerId(nextCid);
                      if (nextCid) {
                        const found = uniqueActiveCustomers.find((c) => c.customerId === nextCid);
                        if (found) setFullName(found.fullName);
                      }
                    }}
                    className="w-full h-8.5 px-2.5 rounded-lg bg-[var(--bg-input)] border border-[var(--border)] text-[12.5px] text-[var(--text-primary)] outline-none"
                  >
                    <option value="">-- Chọn khách hàng đang mua điện --</option>
                    {uniqueActiveCustomers.map((c) => {
                      const owner = users.find(
                        (u) => u.role === 'Customer' && u.customerId === c.customerId && u.id !== editingId,
                      );
                      return (
                        <option key={c.customerId} value={c.customerId} disabled={Boolean(owner)}>
                          {c.customerCode} – {c.fullName} ({c.address})
                          {owner ? ` [Đã có TK: @${owner.username}]` : ''}
                        </option>
                      );
                    })}
                  </select>
                  <p className="mt-1 text-[11px] text-[var(--text-muted)]">
                    Mỗi khách hàng đang hoạt động chỉ gắn tối đa 1 tài khoản đăng nhập và chỉ xem được hóa đơn của hộ mình.
                  </p>
                </div>
              )}

              {editingId && (
                <div className="p-3 rounded-lg bg-[var(--bg-elevated)] border border-[var(--border)] space-y-1.5">
                  <div className="flex items-center justify-between gap-2">
                    <span className="text-[11px] font-semibold uppercase tracking-wider text-[var(--text-muted)] flex items-center gap-1">
                      <KeyRound className="w-3.5 h-3.5 text-[var(--accent-text)]" />
                      Mật khẩu hiện tại
                    </span>
                    {selectedUser?.currentPassword && (
                      <div className="flex items-center gap-1">
                        <button
                          type="button"
                          onClick={() => setShowFormCurrentPassword((v) => !v)}
                          className="h-6 px-2 rounded text-[11px] font-medium bg-[var(--bg-surface)] hover:bg-[var(--bg-hover)] text-[var(--text-secondary)] border border-[var(--border)] inline-flex items-center gap-1 cursor-pointer"
                        >
                          {showFormCurrentPassword ? <EyeOff className="w-3 h-3" /> : <Eye className="w-3 h-3" />}
                          {showFormCurrentPassword ? 'Ẩn' : 'Xem'}
                        </button>
                        <button
                          type="button"
                          onClick={() => selectedUser && void handleCopyUserPassword(selectedUser)}
                          className="h-6 px-2 rounded text-[11px] font-medium bg-[var(--bg-surface)] hover:bg-[var(--bg-hover)] text-[var(--text-secondary)] border border-[var(--border)] inline-flex items-center gap-1 cursor-pointer"
                        >
                          <Copy className="w-3 h-3" /> Chép
                        </button>
                      </div>
                    )}
                  </div>
                  {selectedUser?.currentPassword ? (
                    <div className="font-mono text-[13px] font-semibold text-[var(--text-primary)] px-2 py-1 rounded bg-[var(--bg-input)] border border-[var(--border)]">
                      {showFormCurrentPassword ? selectedUser.currentPassword : '••••••••••••'}
                    </div>
                  ) : (
                    <p className="text-[11.5px] text-[var(--text-muted)]">
                      Tài khoản cũ chưa lưu bản sao mật khẩu cho Admin. Hãy đặt mật khẩu mới bên dưới để đồng bộ.
                    </p>
                  )}
                </div>
              )}

              <div>
                <label className="block text-[11.5px] font-medium text-[var(--text-secondary)] mb-1">
                  {editingId ? 'Đặt / Đổi mật khẩu mới (>= 6 ký tự)' : 'Mật khẩu khởi tạo (>= 6 ký tự) *'}
                </label>
                <div className="flex items-center gap-2">
                  <div className="relative flex-1">
                    <input
                      type={showFormNewPassword ? 'text' : 'password'}
                      value={password}
                      onChange={(e) => setPassword(e.target.value)}
                      placeholder={editingId ? 'Nhập mật khẩu mới nếu muốn đổi' : 'Ít nhất 6 ký tự'}
                      className="w-full h-8.5 pl-2.5 pr-8 rounded-lg bg-[var(--bg-input)] border border-[var(--border)] focus:border-[var(--accent)] text-[13px] text-[var(--text-primary)] outline-none"
                    />
                    <button
                      type="button"
                      onClick={() => setShowFormNewPassword((v) => !v)}
                      title={showFormNewPassword ? 'Ẩn mật khẩu' : 'Hiện mật khẩu'}
                      className="absolute right-2 top-1/2 -translate-y-1/2 text-[var(--text-muted)] hover:text-[var(--text-primary)] cursor-pointer"
                    >
                      {showFormNewPassword ? <EyeOff className="w-3.5 h-3.5" /> : <Eye className="w-3.5 h-3.5" />}
                    </button>
                  </div>
                  {editingId && (
                    <button
                      type="button"
                      disabled={!password || changingPassword || savingUser}
                      onClick={() => void handleChangePasswordQuick()}
                      className="h-8.5 px-3 rounded-lg text-[12px] font-semibold bg-[var(--bg-elevated)] hover:bg-[var(--bg-hover)] text-[var(--accent-text)] border border-[var(--border-strong)] inline-flex items-center gap-1 cursor-pointer disabled:opacity-45 shrink-0"
                    >
                      {changingPassword ? <Loader2 className="w-3.5 h-3.5 animate-spin" /> : <KeyRound className="w-3.5 h-3.5" />}
                      Đổi MK
                    </button>
                  )}
                </div>
              </div>

              <div className="pt-2 flex justify-end gap-2">
                <button
                  type="button"
                  onClick={startNewUser}
                  className="h-8.5 px-3.5 rounded-lg text-[12.5px] font-medium bg-[var(--bg-elevated)] hover:bg-[var(--bg-hover)] text-[var(--text-secondary)] border border-[var(--border)] cursor-pointer"
                >
                  Làm mới
                </button>
                <button
                  type="submit"
                  disabled={savingUser}
                  className="h-8.5 px-4 rounded-lg text-[12.5px] font-semibold bg-[var(--accent)] hover:bg-[var(--accent-hover)] text-white flex items-center gap-1.5 cursor-pointer disabled:opacity-50"
                >
                  {savingUser ? (
                    <Loader2 className="w-3.5 h-3.5 animate-spin" />
                  ) : (
                    <Save className="w-3.5 h-3.5" />
                  )}
                  {editingId ? 'Cập nhật tài khoản' : 'Tạo tài khoản'}
                </button>
              </div>
            </form>
          </div>
        </div>
      ) : subTab === 'audit' ? (
        <div className="flex-1 min-h-0 flex flex-col gap-3">
          <div className="flex items-center gap-2">
            <form
              onSubmit={(e) => {
                e.preventDefault();
                void loadAudit();
              }}
              className="relative flex-1 max-w-[420px]"
            >
              <Search className="w-3.5 h-3.5 text-[var(--text-muted)] absolute left-3 top-1/2 -translate-y-1/2" />
              <input
                type="text"
                value={auditSearch}
                onChange={(e) => setAuditSearch(e.target.value)}
                placeholder="Tìm theo tài khoản, mã đối tượng, nội dung thao tác..."
                className="w-full h-8 pl-8.5 pr-3 rounded-lg bg-[var(--bg-surface)] border border-[var(--border)] focus:border-[var(--accent)] text-[12.5px] text-[var(--text-primary)] outline-none"
              />
            </form>
            <button
              type="button"
              disabled={loadingAudit}
              onClick={() => void loadAudit()}
              className="h-8 px-3 rounded-lg text-[12.5px] font-medium bg-[var(--bg-surface)] hover:bg-[var(--bg-hover)] text-[var(--text-primary)] border border-[var(--border)] flex items-center gap-1.5 cursor-pointer"
            >
              <RefreshCw className={`w-3.5 h-3.5 ${loadingAudit ? 'animate-spin' : ''}`} />
              Tải nhật ký
            </button>
          </div>

          <div className="cosmic-panel flex-1 min-h-0 rounded-xl bg-[var(--bg-surface)] border border-[var(--border)] overflow-hidden flex flex-col">
            <div className="flex-1 overflow-auto">
              <table className="w-full border-collapse text-left text-[12.5px]">
                <thead className="sticky top-0 bg-[var(--bg-elevated)] border-b border-[var(--border)] text-[11px] uppercase tracking-wider text-[var(--text-muted)]">
                  <tr>
                    <th className="py-2.5 px-3">Thời gian</th>
                    <th className="py-2.5 px-3">Người thực hiện</th>
                    <th className="py-2.5 px-3">Hành động</th>
                    <th className="py-2.5 px-3">Đối tượng</th>
                    <th className="py-2.5 px-3">Chi tiết nghiệp vụ</th>
                  </tr>
                </thead>
                <tbody className="divide-y divide-[var(--border)] selectable">
                  {logs.length === 0 ? (
                    <tr>
                      <td colSpan={5} className="py-14 text-center text-[var(--text-muted)]">
                        {loadingAudit ? 'Đang tải nhật ký...' : 'Chưa có bản ghi nhật ký phù hợp.'}
                      </td>
                    </tr>
                  ) : (
                    logs.map((log) => (
                      <tr key={log.id} className="hover:bg-[var(--bg-hover)]">
                        <td className="py-2.5 px-3 font-mono text-[11.5px] tabular-nums text-[var(--text-muted)] whitespace-nowrap">
                          {formatDateTime(log.timestamp)}
                        </td>
                        <td className="py-2.5 px-3 whitespace-nowrap">
                          <span className="font-semibold text-[var(--text-primary)]">
                            {log.actorFullName}
                          </span>
                          <span className="ml-1.5 text-[11px] font-mono text-[var(--text-muted)]">
                            ({log.username} · {log.actorRole})
                          </span>
                        </td>
                        <td className="py-2.5 px-3">
                          <span className="px-2 py-0.5 rounded font-mono text-[11px] bg-[var(--accent-soft)] text-[var(--accent-text)]">
                            {log.action}
                          </span>
                        </td>
                        <td className="py-2.5 px-3 font-mono text-[12px] text-[var(--text-secondary)]">
                          {log.entityKey}
                        </td>
                        <td className="py-2.5 px-3 text-[var(--text-primary)]">{log.summary}</td>
                      </tr>
                    ))
                  )}
                </tbody>
              </table>
            </div>
          </div>
        </div>
      ) : (
        <div className="flex-1 min-h-0 overflow-auto">
          <div className="cosmic-panel max-w-3xl rounded-xl bg-[var(--bg-surface)] border border-[var(--border)] overflow-hidden">
            <div className="px-5 py-3 border-b border-[var(--border)] bg-[var(--bg-elevated)] flex items-center justify-between gap-2">
              <div>
                <h2 className="text-[13.5px] font-semibold text-[var(--text-primary)]">
                  Tích hợp tự động xác thực giao dịch ngân hàng qua SePay
                </h2>
                <p className="text-[11.5px] text-[var(--text-muted)]">
                  Token được lưu cục bộ trên máy chủ/thiết bị ({sePayView?.configPath || 'sepay-config.json'}), không đồng bộ lên Git.
                </p>
              </div>
              <button
                type="button"
                disabled={loadingSePay}
                onClick={() => void loadSePaySettings()}
                className="h-7 px-2.5 rounded-md text-[11.5px] font-medium bg-[var(--bg-surface)] hover:bg-[var(--bg-hover)] text-[var(--text-secondary)] border border-[var(--border)] flex items-center gap-1 cursor-pointer"
              >
                <RefreshCw className={`w-3 h-3 ${loadingSePay ? 'animate-spin' : ''}`} />
                Tải lại
              </button>
            </div>

            <form onSubmit={(e) => void handleSaveSePaySettings(e)} className="p-5 space-y-4">
              <div className="p-3 rounded-lg bg-[var(--bg-elevated)] border border-[var(--border)] flex flex-wrap items-center justify-between gap-2 text-[12px]">
                <span className="text-[var(--text-secondary)]">
                  Trạng thái API Token:{' '}
                  {sePayView?.hasApiToken ? (
                    <strong className="text-[var(--success-text)] font-mono">
                      Đã cấu hình ({sePayView.maskedApiToken})
                    </strong>
                  ) : (
                    <strong className="text-[var(--warning-text)]">Chưa cấu hình</strong>
                  )}
                </span>
                <span className="text-[var(--text-muted)] font-mono text-[11px]">
                  Webhook: POST /api/v1/payments/sepay-webhook
                </span>
              </div>

              <div>
                <label className="block text-[11.5px] font-medium text-[var(--text-secondary)] mb-1">
                  SePay API Token (User API Bearer)
                </label>
                <input
                  type="password"
                  value={sePayApiToken}
                  onChange={(e) => setSePayApiToken(e.target.value)}
                  placeholder={
                    sePayView?.hasApiToken
                      ? `Để trống để giữ nguyên token (${sePayView.maskedApiToken})`
                      : 'Nhập SePay API Token...'
                  }
                  className="w-full h-9 px-3 rounded-lg bg-[var(--bg-elevated)] border border-[var(--border)] text-[12.5px] font-mono text-[var(--text-primary)] focus:outline-none focus:border-[var(--accent)]"
                />
              </div>

              <div className="grid grid-cols-1 md:grid-cols-2 gap-3">
                <div>
                  <label className="block text-[11.5px] font-medium text-[var(--text-secondary)] mb-1">
                    Mã ngân hàng VietQR (Bank ID)
                  </label>
                  <input
                    type="text"
                    value={sePayBankId}
                    onChange={(e) => setSePayBankId(e.target.value)}
                    className="w-full h-9 px-3 rounded-lg bg-[var(--bg-elevated)] border border-[var(--border)] text-[12.5px] font-mono text-[var(--text-primary)] focus:outline-none focus:border-[var(--accent)]"
                  />
                </div>
                <div>
                  <label className="block text-[11.5px] font-medium text-[var(--text-secondary)] mb-1">
                    Tên ngân hàng hiển thị
                  </label>
                  <input
                    type="text"
                    value={sePayBankName}
                    onChange={(e) => setSePayBankName(e.target.value)}
                    className="w-full h-9 px-3 rounded-lg bg-[var(--bg-elevated)] border border-[var(--border)] text-[12.5px] text-[var(--text-primary)] focus:outline-none focus:border-[var(--accent)]"
                  />
                </div>
                <div>
                  <label className="block text-[11.5px] font-medium text-[var(--text-secondary)] mb-1">
                    Số tài khoản nhận tiền
                  </label>
                  <input
                    type="text"
                    value={sePayAccountNumber}
                    onChange={(e) => setSePayAccountNumber(e.target.value)}
                    className="w-full h-9 px-3 rounded-lg bg-[var(--bg-elevated)] border border-[var(--border)] text-[12.5px] font-mono text-[var(--text-primary)] focus:outline-none focus:border-[var(--accent)]"
                  />
                </div>
                <div>
                  <label className="block text-[11.5px] font-medium text-[var(--text-secondary)] mb-1">
                    Tên chủ tài khoản
                  </label>
                  <input
                    type="text"
                    value={sePayHolderName}
                    onChange={(e) => setSePayHolderName(e.target.value)}
                    className="w-full h-9 px-3 rounded-lg bg-[var(--bg-elevated)] border border-[var(--border)] text-[12.5px] text-[var(--text-primary)] focus:outline-none focus:border-[var(--accent)]"
                  />
                </div>
              </div>

              <div>
                <label className="block text-[11.5px] font-medium text-[var(--text-secondary)] mb-1">
                  Webhook API Key (tùy chọn, dùng cho Header Authorization: Apikey ...)
                </label>
                <input
                  type="password"
                  value={sePayWebhookKey}
                  onChange={(e) => setSePayWebhookKey(e.target.value)}
                  placeholder={
                    sePayView?.hasWebhookApiKey
                      ? `Để trống để giữ nguyên (${sePayView.maskedWebhookApiKey})`
                      : 'Để trống nếu dùng chung với SePay API Token'
                  }
                  className="w-full h-9 px-3 rounded-lg bg-[var(--bg-elevated)] border border-[var(--border)] text-[12.5px] font-mono text-[var(--text-primary)] focus:outline-none focus:border-[var(--accent)]"
                />
              </div>

              {sePayTestResult && (
                <div
                  className={`p-3 rounded-lg border text-[12px] flex items-start gap-2 ${
                    sePayTestResult.success
                      ? 'bg-[var(--success-bg)] border-[var(--success-border)] text-[var(--success-text)]'
                      : 'bg-[var(--danger-bg)] border-[var(--danger-border)] text-[var(--danger-text)]'
                  }`}
                >
                  {sePayTestResult.success ? (
                    <CheckCircle2 className="w-4 h-4 shrink-0 mt-0.5" />
                  ) : (
                    <AlertTriangle className="w-4 h-4 shrink-0 mt-0.5" />
                  )}
                  <span>{sePayTestResult.message}</span>
                </div>
              )}

              <div className="pt-2 flex flex-wrap items-center justify-end gap-2">
                <button
                  type="button"
                  disabled={testingSePay}
                  onClick={() => void handleTestSePayConnection()}
                  className="h-9 px-3.5 rounded-lg text-[12.5px] font-medium bg-[var(--bg-elevated)] hover:bg-[var(--bg-hover)] text-[var(--text-primary)] border border-[var(--border)] flex items-center gap-1.5 cursor-pointer disabled:opacity-50"
                >
                  {testingSePay ? (
                    <Loader2 className="w-3.5 h-3.5 animate-spin" />
                  ) : (
                    <PlugZap className="w-3.5 h-3.5" />
                  )}
                  Kiểm tra kết nối SePay
                </button>
                <button
                  type="submit"
                  disabled={savingSePay}
                  className="h-9 px-4 rounded-lg text-[12.5px] font-semibold bg-[var(--accent)] hover:bg-[var(--accent-hover)] text-white flex items-center gap-1.5 cursor-pointer disabled:opacity-50"
                >
                  {savingSePay ? (
                    <Loader2 className="w-3.5 h-3.5 animate-spin" />
                  ) : (
                    <Save className="w-3.5 h-3.5" />
                  )}
                  Lưu cấu hình SePay
                </button>
              </div>
            </form>
          </div>
        </div>
      )}
      <ConfirmModal
        open={deleteTargetUser !== null}
        title="Xóa tài khoản dưới quyền"
        message={
          deleteTargetUser
            ? `Bạn có chắc muốn xóa vĩnh viễn tài khoản '@${deleteTargetUser.username}' (${deleteTargetUser.fullName} – ${formatRoleName(deleteTargetUser.role)})? Hành động này không thể hoàn tác.`
            : ''
        }
        confirmLabel="Xóa tài khoản"
        variant="danger"
        busy={savingUser}
        onConfirm={() => void handleDeleteUser()}
        onCancel={() => setDeleteTargetUser(null)}
      />
    </div>
  );
};
