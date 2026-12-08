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
} from 'lucide-react';
import { BridgeError, invoke } from '../lib/bridge';
import { formatDateTime } from '../lib/format';
import { AuditLogDto, CustomerMeterDto, ToastItem, UserDto, UserRole } from '../lib/types';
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
  const [subTab, setSubTab] = useState<'users' | 'audit'>('users');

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
  const [confirmDeleteUserOpen, setConfirmDeleteUserOpen] = useState(false);

  // Audit state
  const [logs, setLogs] = useState<AuditLogDto[]>([]);
  const [auditSearch, setAuditSearch] = useState('');
  const [loadingAudit, setLoadingAudit] = useState(false);

  const uniqueActiveCustomers = React.useMemo(() => {
    const map = new Map<number, CustomerMeterDto>();
    for (const c of activeCustomers) {
      if (!map.has(c.customerId)) {
        map.set(c.customerId, c);
      }
    }
    return Array.from(map.values());
  }, [activeCustomers]);

  const populateUser = useCallback((u: UserDto) => {
    setSelectedUserId(u.id);
    setEditingId(u.id);
    setUsername(u.username);
    setFullName(u.fullName);
    setRole(u.role);
    setCustomerId(u.customerId ?? null);
    setPassword('');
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

  useEffect(() => {
    if (subTab === 'users') {
      void loadUsers(undefined);
    } else {
      void loadAudit();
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

  const handleDeleteUser = async () => {
    if (!editingId || savingUser) return;
    setSavingUser(true);
    try {
      await invoke('users.delete', { userId: editingId });
      setConfirmDeleteUserOpen(false);
      onToast({
        kind: 'success',
        message: `Đã xóa tài khoản '${username}'.`,
      });
      await loadUsers(null);
    } catch (err) {
      onToast({
        kind: 'error',
        message: err instanceof Error ? err.message : String(err),
      });
    } finally {
      setSavingUser(false);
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
        </div>
      </div>

      {subTab === 'users' ? (
        <div className="flex-1 min-h-0 grid grid-cols-1 lg:grid-cols-12 gap-3.5">
          {/* Users Table */}
          <div className="cosmic-panel lg:col-span-7 flex flex-col min-h-0 rounded-xl bg-[var(--bg-surface)] border border-[var(--border)] overflow-hidden">
            <div className="px-4 py-2.5 border-b border-[var(--border)] bg-[var(--bg-elevated)] flex items-center justify-between">
              <span className="text-[12px] font-semibold text-[var(--text-primary)]">
                Danh sách tài khoản ({users.length})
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

            <div className="flex-1 overflow-auto">
              <table className="w-full border-collapse text-left text-[12.5px]">
                <thead className="sticky top-0 bg-[var(--bg-elevated)] border-b border-[var(--border)] text-[11px] uppercase tracking-wider text-[var(--text-muted)]">
                  <tr>
                    <th className="py-2.5 px-3">Tài khoản</th>
                    <th className="py-2.5 px-3">Họ tên</th>
                    <th className="py-2.5 px-3">Vai trò</th>
                    <th className="py-2.5 px-3 text-center">Trạng thái</th>
                  </tr>
                </thead>
                <tbody className="divide-y divide-[var(--border)]">
                  {users.map((u) => {
                    const selected = u.id === selectedUserId;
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
                  {selectedUserId !== currentUser.id && (
                    <button
                      type="button"
                      disabled={savingUser}
                      onClick={() => setConfirmDeleteUserOpen(true)}
                      className="h-7 px-2.5 rounded-md text-[11.5px] font-medium bg-[var(--danger-soft)] text-[var(--danger-text)] border border-[var(--danger)]/30 hover:opacity-85 flex items-center gap-1 cursor-pointer"
                    >
                      <Trash2 className="w-3 h-3" /> Xóa
                    </button>
                  )}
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

              <div>
                <label className="block text-[11.5px] font-medium text-[var(--text-secondary)] mb-1">
                  {editingId ? 'Mật khẩu mới (để trống nếu giữ nguyên)' : 'Mật khẩu khởi tạo (>= 6 ký tự) *'}
                </label>
                <input
                  type="password"
                  value={password}
                  onChange={(e) => setPassword(e.target.value)}
                  placeholder="••••••••"
                  className="w-full h-8.5 px-2.5 rounded-lg bg-[var(--bg-input)] border border-[var(--border)] focus:border-[var(--accent)] text-[13px] text-[var(--text-primary)] outline-none"
                />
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
      ) : (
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
      )}
      <ConfirmModal
        open={confirmDeleteUserOpen}
        title="Xóa tài khoản"
        message={`Bạn có chắc muốn xóa vĩnh viễn tài khoản '${username}'?`}
        confirmLabel="Xóa tài khoản"
        variant="danger"
        busy={savingUser}
        onConfirm={() => void handleDeleteUser()}
        onCancel={() => setConfirmDeleteUserOpen(false)}
      />
    </div>
  );
};
