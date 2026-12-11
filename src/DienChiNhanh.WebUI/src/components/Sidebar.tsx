import React from 'react';
import {
  LayoutDashboard,
  Users,
  Gauge,
  Layers,
  ReceiptText,
  BarChart3,
  ShieldCheck,
  PanelLeftClose,
  PanelLeftOpen,
  Database,
  Settings2,
  LogOut,
  Sparkles,
  DownloadCloud,
  Workflow,
  Phone,
  Copy,
} from 'lucide-react';
import { AppInfoDto, AppVersionCheckResult, TabKey, ToastItem, UserDto, UserRole } from '../lib/types';
import { formatRoleName } from '../views/AdminView';

export interface NavItemConfig {
  key: TabKey;
  step: string;
  label: string;
  shortLabel: string;
  description: string;
  allowedRoles: UserRole[];
  icon: React.ComponentType<{ className?: string }>;
}

export const NAV_ITEMS: NavItemConfig[] = [
  {
    key: 'dashboard',
    step: '00',
    label: 'Tổng quan chi nhánh',
    shortLabel: 'Tổng quan',
    description: 'Biểu đồ 6 kỳ, sản lượng, doanh thu & cảnh báo',
    allowedRoles: ['Admin', 'BranchDirector', 'MeterReader', 'BillingClerk', 'Cashier'],
    icon: LayoutDashboard,
  },
  {
    key: 'customers',
    step: '01',
    label: 'Khách hàng & công tơ',
    shortLabel: 'Khách hàng',
    description: 'Quản lý hộ Sinh hoạt / Kinh doanh & đổi công tơ',
    allowedRoles: ['Admin', 'BranchDirector', 'MeterReader', 'BillingClerk'],
    icon: Users,
  },
  {
    key: 'readings',
    step: '02',
    label: 'Ghi điện theo kỳ',
    shortLabel: 'Ghi điện',
    description: 'Nhập chỉ số mới, cộng dồn & nhập CSV',
    allowedRoles: ['Admin', 'MeterReader'],
    icon: Gauge,
  },
  {
    key: 'tariffs',
    step: '03',
    label: 'Biểu giá bậc thang',
    shortLabel: 'Biểu giá',
    description: 'Thiết lập giá Sinh hoạt / Kinh doanh & VAT',
    allowedRoles: ['Admin', 'BranchDirector', 'BillingClerk'],
    icon: Layers,
  },
  {
    key: 'invoices',
    step: '04',
    label: 'Hóa đơn & thu tiền',
    shortLabel: 'Hóa đơn',
    description: 'Xem trước, phát hành, thu tiền & in A4',
    allowedRoles: ['Admin', 'BranchDirector', 'BillingClerk', 'Cashier', 'Customer'],
    icon: ReceiptText,
  },
  {
    key: 'operations',
    step: '05',
    label: 'Nghiệp vụ ProMax',
    shortLabel: 'ProMax',
    description: 'Hợp đồng đa mục đích, AMR ±30%, HĐĐT CQT, VietQR & Cắt điện',
    allowedRoles: ['Admin', 'BranchDirector', 'MeterReader', 'BillingClerk', 'Cashier'],
    icon: Workflow,
  },
  {
    key: 'reports',
    step: '06',
    label: 'Báo cáo đối chiếu',
    shortLabel: 'Báo cáo',
    description: 'Thống kê sản lượng, VAT, tuổi nợ & xuất CSV',
    allowedRoles: ['Admin', 'BranchDirector', 'BillingClerk', 'Cashier'],
    icon: BarChart3,
  },
  {
    key: 'admin',
    step: '07',
    label: 'Tài khoản & Nhật ký',
    shortLabel: 'Quản trị',
    description: 'Phân quyền nhân viên & nhật ký thao tác',
    allowedRoles: ['Admin'],
    icon: ShieldCheck,
  },
];

interface SidebarProps {
  activeTab: TabKey;
  collapsed: boolean;
  appInfo: AppInfoDto | null;
  updateInfo?: AppVersionCheckResult | null;
  currentUser: UserDto | null;
  onSelectTab: (tab: TabKey) => void;
  onToggleCollapse: () => void;
  onOpenThemeSettings: () => void;
  onOpenDbSettings: () => void;
  onOpenUpdateModal: () => void;
  onLogout: () => void;
  onToast?: (toast: Omit<ToastItem, 'id'>) => void;
}

export const Sidebar: React.FC<SidebarProps> = ({
  activeTab,
  collapsed,
  appInfo,
  updateInfo,
  currentUser,
  onSelectTab,
  onToggleCollapse,
  onOpenThemeSettings,
  onOpenDbSettings,
  onOpenUpdateModal,
  onLogout,
  onToast,
}) => {
  const handleCopySupport = async () => {
    try {
      await navigator.clipboard.writeText('0346902527');
      onToast?.({
        kind: 'success',
        message: 'Đã sao chép số hỗ trợ khách hàng 0346 902 527.',
      });
    } catch {
      onToast?.({
        kind: 'info',
        message: 'Số hỗ trợ khách hàng: 0346 902 527.',
      });
    }
  };
  const hasUpdate = Boolean(updateInfo?.hasUpdate);
  const isAdmin = currentUser?.role === 'Admin';
  const isConnected = appInfo?.connected ?? true;
  const isInitializing = appInfo?.initializing ?? false;
  const isApiMode = appInfo?.connectionMode === 'ApiServer';
  const serverLabel = appInfo
    ? isApiMode
      ? appInfo.apiBaseUrl
      : `${appInfo.server} · ${appInfo.database}`
    : '. · DienChiNhanh';

  const visibleItems = currentUser
    ? NAV_ITEMS.filter((item) => item.allowedRoles.includes(currentUser.role))
    : [];

  return (
    <aside
      className={`dcn-glass-sidebar no-select shrink-0 flex flex-col border-r border-[var(--border)] bg-[var(--bg-sidebar)] transition-[width] duration-150 ${
        collapsed ? 'w-[64px]' : 'w-[244px]'
      }`}
    >
      {/* Header row */}
      <div
        className={`flex items-center px-3 pt-3 pb-2 ${
          collapsed ? 'justify-center' : 'justify-between'
        }`}
      >
        {!collapsed && (
          <span className="text-[11px] font-semibold uppercase tracking-wider text-[var(--text-muted)] px-1.5">
            Quy trình nghiệp vụ
          </span>
        )}
        <button
          type="button"
          onClick={onToggleCollapse}
          title={collapsed ? 'Mở rộng thanh bên' : 'Thu gọn thanh bên'}
          className="w-7 h-7 rounded-md flex items-center justify-center text-[var(--text-muted)] hover:text-[var(--text-primary)] hover:bg-[var(--bg-hover)] transition-colors cursor-pointer"
        >
          {collapsed ? (
            <PanelLeftOpen className="w-4 h-4" />
          ) : (
            <PanelLeftClose className="w-4 h-4" />
          )}
        </button>
      </div>

      {/* Custom Theme Entry */}
      <div className="px-2.5 pb-1.5">
        <button
          type="button"
          onClick={onOpenThemeSettings}
          title="Tùy chỉnh giao diện kính mờ, ảnh nền & viền Vàng-Xanh"
          className={`w-full flex items-center gap-2 rounded-lg border border-[var(--border)] bg-[var(--bg-elevated)] hover:bg-[var(--bg-hover)] hover:border-[var(--border-strong)] transition-all cursor-pointer ${
            collapsed ? 'justify-center px-0 py-2' : 'px-2.5 py-1.5'
          }`}
        >
          <Sparkles className="w-3.5 h-3.5 text-[var(--gold)] shrink-0" />
          {!collapsed && (
            <span className="text-[12px] font-medium text-[var(--gold)] truncate">
              Giao diện tùy chỉnh
            </span>
          )}
        </button>
      </div>

      {/* Navigation */}
      <nav className="flex-1 px-2.5 py-1 space-y-1 overflow-y-auto">
        {visibleItems.map((item) => {
          const Icon = item.icon;
          const active = activeTab === item.key;
          return (
            <button
              key={item.key}
              type="button"
              onClick={() => onSelectTab(item.key)}
              title={collapsed ? `${item.step}. ${item.label}` : item.description}
              className={`w-full group flex items-center gap-2.5 rounded-lg transition-all cursor-pointer ${
                collapsed ? 'justify-center px-0 py-2.5' : 'px-2.5 py-2'
              } ${
                active
                  ? 'cosmic-nav-active bg-[var(--accent-soft)] text-[var(--accent-text)] border border-[var(--border-strong)]'
                  : 'text-[var(--text-secondary)] hover:text-[var(--text-primary)] hover:bg-[var(--bg-hover)] border border-transparent'
              }`}
            >
              <Icon
                className={`w-4 h-4 shrink-0 ${
                  active
                    ? 'text-[var(--accent-text)]'
                    : 'text-[var(--text-muted)] group-hover:text-[var(--text-primary)]'
                }`}
              />
              {!collapsed && (
                <div className="flex-1 flex items-center justify-between min-w-0">
                  <span className="text-[13px] font-medium truncate">
                    {item.label}
                  </span>
                  <span
                    className={`text-[10.5px] font-mono px-1.5 py-0.5 rounded ${
                      active
                        ? 'bg-[var(--accent)] text-white'
                        : 'text-[var(--text-muted)] bg-[var(--bg-elevated)]'
                    }`}
                  >
                    {item.step}
                  </span>
                </div>
              )}
            </button>
          );
        })}
      </nav>

      {/* Footer status & User Card */}
      <div className="p-2.5 border-t border-[var(--border)] space-y-2">
        {currentUser && !collapsed && (
          <div className="rounded-lg bg-[var(--bg-elevated)] border border-[var(--border)] p-2.5 flex items-center justify-between gap-2">
            <div className="min-w-0">
              <div className="text-[12.5px] font-semibold text-[var(--text-primary)] truncate">
                {currentUser.fullName}
              </div>
              <div className="text-[11px] text-[var(--accent-text)] font-medium truncate">
                {formatRoleName(currentUser.role)} · @{currentUser.username}
              </div>
            </div>
            <button
              type="button"
              onClick={onLogout}
              title="Đăng xuất"
              className="w-7 h-7 rounded-md flex items-center justify-center text-[var(--text-muted)] hover:text-[var(--danger-text)] hover:bg-[var(--danger-soft)] transition-colors cursor-pointer shrink-0"
            >
              <LogOut className="w-3.5 h-3.5" />
            </button>
          </div>
        )}

        {currentUser && collapsed && (
          <button
            type="button"
            onClick={onLogout}
            title={`Đăng xuất (${currentUser.fullName})`}
            className="w-full h-9 rounded-lg flex items-center justify-center text-[var(--text-muted)] hover:text-[var(--danger-text)] hover:bg-[var(--danger-soft)] transition-colors cursor-pointer"
          >
            <LogOut className="w-4 h-4" />
          </button>
        )}

        {collapsed ? (
          <div className="space-y-1.5">
            <button
              type="button"
              onClick={() => void handleCopySupport()}
              title="Hỗ trợ khách hàng: 0346 902 527 (bấm để sao chép)"
              className="w-full h-9 rounded-lg flex items-center justify-center text-[var(--accent-text)] bg-[var(--bg-elevated)] hover:bg-[var(--bg-hover)] border border-[var(--border)] transition-colors cursor-pointer"
            >
              <Phone className="w-4 h-4" />
            </button>
            {hasUpdate && (
              <button
                type="button"
                onClick={onOpenUpdateModal}
                title={`Có bản mới v${updateInfo?.latestVersion} — bấm để cập nhật`}
                className="w-full h-9 rounded-lg flex items-center justify-center text-emerald-400 bg-emerald-500/15 hover:bg-emerald-500/25 border border-emerald-400/40 transition-colors cursor-pointer relative"
              >
                <DownloadCloud className="w-4 h-4" />
                <span className="w-2 h-2 rounded-full bg-emerald-400 animate-ping absolute top-1.5 right-2.5" />
              </button>
            )}
            {isAdmin && (
              <button
                type="button"
                onClick={onOpenDbSettings}
                title={`Cấu hình SQL Server (${serverLabel})`}
                className="w-full h-9 rounded-lg flex items-center justify-center text-[var(--text-muted)] hover:text-[var(--text-primary)] hover:bg-[var(--bg-hover)] transition-colors cursor-pointer relative"
              >
                <Database className="w-4 h-4" />
                <span
                  className={`w-2 h-2 rounded-full absolute top-1.5 right-2.5 ${
                    isInitializing
                      ? 'bg-amber-400 animate-pulse'
                      : isConnected
                        ? 'bg-emerald-500'
                        : 'bg-rose-500'
                  }`}
                />
              </button>
            )}
          </div>
        ) : (
          <div className="space-y-2">
            {isAdmin ? (
              <div className="rounded-lg bg-[var(--bg-surface)] border border-[var(--border)] p-2.5 space-y-2">
                <div className="flex items-center justify-between gap-1.5">
                  <div className="flex items-center gap-1.5 min-w-0">
                    <span
                      className={`w-2 h-2 rounded-full shrink-0 ${
                        isInitializing
                          ? 'bg-amber-400 animate-pulse'
                          : isConnected
                            ? 'bg-emerald-500'
                            : 'bg-rose-500'
                      }`}
                    />
                    <span className="text-[11.5px] font-medium text-[var(--text-primary)] truncate">
                      {isInitializing
                        ? isApiMode
                          ? 'Đang kết nối API...'
                          : 'Đang kết nối SQL...'
                        : isConnected
                          ? isApiMode
                            ? appInfo?.signalRConnected
                              ? 'API + SignalR'
                              : 'API Server'
                            : 'SQL Server'
                          : isApiMode
                            ? 'Mất kết nối API'
                            : 'Mất kết nối SQL'}
                    </span>
                  </div>
                  <button
                    type="button"
                    onClick={onOpenUpdateModal}
                    title={
                      hasUpdate
                        ? `Có bản mới v${updateInfo?.latestVersion} — bấm để cập nhật`
                        : 'Kiểm tra phiên bản mới trên GitHub Releases'
                    }
                    className={`text-[10.5px] font-mono px-1.5 py-0.5 rounded border inline-flex items-center gap-1 cursor-pointer shrink-0 ${
                      hasUpdate
                        ? 'bg-emerald-500/20 hover:bg-emerald-500/30 text-emerald-300 border-emerald-400/50 font-semibold'
                        : 'bg-[var(--bg-elevated)] hover:bg-[var(--bg-hover)] text-[var(--accent-text)] border-[var(--border)]'
                    }`}
                  >
                    {hasUpdate && <span className="w-1.5 h-1.5 rounded-full bg-emerald-400 animate-pulse" />}
                    <DownloadCloud className="w-3 h-3" />
                    {hasUpdate ? `Có v${updateInfo?.latestVersion}` : `v${appInfo?.version ?? '5.0.11'}`}
                  </button>
                </div>
                <p className="text-[11px] font-mono text-[var(--text-muted)] truncate" title={serverLabel}>
                  {serverLabel}
                </p>
                <button
                  type="button"
                  onClick={onOpenDbSettings}
                  className="w-full flex items-center justify-center gap-1.5 h-7 rounded-md text-[11.5px] font-medium text-[var(--text-secondary)] hover:text-[var(--text-primary)] bg-[var(--bg-elevated)] hover:bg-[var(--bg-hover)] border border-[var(--border)] transition-colors cursor-pointer"
                >
                  <Settings2 className="w-3.5 h-3.5" />
                  {isApiMode ? 'Cấu hình kết nối API' : 'Cấu hình kết nối'}
                </button>
              </div>
            ) : (
              <div className="flex items-center justify-between gap-2 px-1">
                <span className="text-[11px] text-[var(--text-muted)]">Phiên bản</span>
                <button
                  type="button"
                  onClick={onOpenUpdateModal}
                  title={
                    hasUpdate
                      ? `Có bản mới v${updateInfo?.latestVersion} — bấm để cập nhật`
                      : 'Kiểm tra phiên bản mới trên GitHub Releases'
                  }
                  className={`text-[10.5px] font-mono px-1.5 py-0.5 rounded border inline-flex items-center gap-1 cursor-pointer shrink-0 ${
                    hasUpdate
                      ? 'bg-emerald-500/20 hover:bg-emerald-500/30 text-emerald-300 border-emerald-400/50 font-semibold'
                      : 'bg-[var(--bg-elevated)] hover:bg-[var(--bg-hover)] text-[var(--accent-text)] border-[var(--border)]'
                  }`}
                >
                  {hasUpdate && <span className="w-1.5 h-1.5 rounded-full bg-emerald-400 animate-pulse" />}
                  <DownloadCloud className="w-3 h-3" />
                  {hasUpdate ? `Có v${updateInfo?.latestVersion}` : `v${appInfo?.version ?? '5.0.11'}`}
                </button>
              </div>
            )}
            <div className="rounded-lg bg-[var(--bg-surface)] border border-[var(--border)] px-2.5 py-2 flex items-center justify-between gap-2">
              <div className="min-w-0">
                <div className="text-[10.5px] text-[var(--text-muted)]">Hỗ trợ khách hàng</div>
                <a
                  href="tel:0346902527"
                  className="text-[12px] font-bold font-mono text-[var(--accent-text)] hover:underline"
                >
                  0346 902 527
                </a>
                <div className="text-[10.5px] text-[var(--text-muted)] truncate" title="FBU Hà Nội-31-DVH">
                  Địa chỉ: FBU Hà Nội-31-DVH
                </div>
              </div>
              <button
                type="button"
                onClick={() => void handleCopySupport()}
                title="Sao chép số hỗ trợ 0346 902 527"
                className="w-7 h-7 rounded-md flex items-center justify-center text-[var(--text-muted)] hover:text-[var(--text-primary)] hover:bg-[var(--bg-hover)] border border-[var(--border)] cursor-pointer shrink-0"
              >
                <Copy className="w-3.5 h-3.5" />
              </button>
            </div>
          </div>
        )}
      </div>
    </aside>
  );
};
