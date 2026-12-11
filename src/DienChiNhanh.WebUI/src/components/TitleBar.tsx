import React from 'react';
import {
  Zap,
  Search,
  Sun,
  Moon,
  Sparkles,
  DownloadCloud,
  Minus,
  Square,
  Copy,
  X,
} from 'lucide-react';
import { AppVersionCheckResult, ThemeMode } from '../lib/types';
import { invoke } from '../lib/bridge';

interface TitleBarProps {
  theme: ThemeMode;
  maximized: boolean;
  updateInfo: AppVersionCheckResult | null;
  currentVersion?: string;
  onClickUpdate: () => void;
  onToggleTheme: () => void;
  onOpenThemeSettings: () => void;
  onOpenPalette: () => void;
}

export const TitleBar: React.FC<TitleBarProps> = ({
  theme,
  maximized,
  updateInfo,
  currentVersion,
  onClickUpdate,
  onToggleTheme,
  onOpenThemeSettings,
  onOpenPalette,
}) => {
  const handleMouseDown = (e: React.MouseEvent<HTMLDivElement>) => {
    if (e.button !== 0) return;
    const target = e.target as HTMLElement;
    if (target.closest('button, input, select, [data-no-drag="true"]')) return;
    void invoke('window.drag').catch(() => {});
  };

  const handleDoubleClick = (e: React.MouseEvent<HTMLDivElement>) => {
    const target = e.target as HTMLElement;
    if (target.closest('button, input, select, [data-no-drag="true"]')) return;
    void invoke('window.toggleMaximize').catch(() => {});
  };

  const hasUpdate = Boolean(updateInfo?.hasUpdate);
  const displayVersion = currentVersion || updateInfo?.currentVersion || '5.0.11';

  return (
    <header
      onMouseDown={handleMouseDown}
      onDoubleClick={handleDoubleClick}
      className="dcn-glass-header no-select h-10 shrink-0 flex items-center justify-between px-3 border-b border-[var(--border)] bg-[var(--bg-sidebar)]"
    >
      {/* Left: Brand */}
      <div className="flex items-center gap-2.5 min-w-[200px]">
        <div
          className={`w-6 h-6 rounded-md flex items-center justify-center shadow-sm ${
            theme === 'cosmic'
              ? 'bg-gradient-to-br from-amber-400 via-sky-400 to-cyan-400 shadow-[0_0_12px_rgba(251,191,36,0.35)]'
              : 'bg-gradient-to-br from-blue-500 to-cyan-400'
          }`}
        >
          <Zap className="w-3.5 h-3.5 text-white stroke-[2.2]" />
        </div>
        <span className="font-semibold text-[13px] tracking-tight text-[var(--text-primary)]">
          Electricity bill ProMax
        </span>
      </div>

      {/* Center: Command Palette trigger */}
      <button
        type="button"
        onClick={onOpenPalette}
        className="group flex items-center gap-3 px-3 h-7 w-72 max-w-[36vw] rounded-md bg-[var(--bg-surface)] hover:bg-[var(--bg-elevated)] border border-[var(--border)] hover:border-[var(--border-strong)] transition-colors cursor-pointer"
        title="Mở bảng lệnh nhanh (Ctrl+K)"
      >
        <Search className="w-3.5 h-3.5 text-[var(--text-muted)] group-hover:text-[var(--text-secondary)]" />
        <span className="text-[12px] text-[var(--text-muted)] flex-1 text-left truncate">
          Tìm nhanh chức năng, lệnh...
        </span>
        <kbd className="text-[10.5px] font-mono px-1.5 py-0.5 rounded bg-[var(--bg-elevated)] text-[var(--text-secondary)] border border-[var(--border)]">
          Ctrl+K
        </kbd>
      </button>

      {/* Right: Update + Theme + Window Controls */}
      <div className="flex items-center h-full -mr-3">
        <button
          type="button"
          onClick={onClickUpdate}
          title={
            hasUpdate
              ? `Có phiên bản mới v${updateInfo?.latestVersion} — bấm để tự động tải và cập nhật ngay`
              : `Kiểm tra cập nhật ứng dụng (hiện tại v${displayVersion})`
          }
          className={`h-7 px-2.5 mr-1.5 rounded-full text-[11.5px] font-semibold flex items-center gap-1.5 transition-all cursor-pointer border ${
            hasUpdate
              ? 'bg-emerald-500/20 hover:bg-emerald-500/30 text-emerald-300 border-emerald-400/50 shadow-[0_0_12px_rgba(16,185,129,0.28)]'
              : 'bg-[var(--bg-surface)] hover:bg-[var(--bg-elevated)] text-[var(--text-secondary)] hover:text-[var(--text-primary)] border-[var(--border)]'
          }`}
        >
          {hasUpdate && (
            <span className="relative flex h-2 w-2 shrink-0">
              <span className="animate-ping absolute inline-flex h-full w-full rounded-full bg-emerald-400 opacity-75" />
              <span className="relative inline-flex rounded-full h-2 w-2 bg-emerald-400" />
            </span>
          )}
          <DownloadCloud className="w-3.5 h-3.5 shrink-0" />
          <span className="whitespace-nowrap">
            {hasUpdate ? `Cập nhật v${updateInfo?.latestVersion}` : 'Cập nhật'}
          </span>
        </button>

        <button
          type="button"
          onClick={onOpenThemeSettings}
          title="Tùy chỉnh giao diện kính mờ & hình nền"
          className={`w-9 h-10 flex items-center justify-center transition-colors cursor-pointer ${
            theme === 'cosmic'
              ? 'text-[var(--gold)] hover:bg-[var(--bg-hover)]'
              : 'text-[var(--text-secondary)] hover:text-[var(--text-primary)] hover:bg-[var(--bg-hover)]'
          }`}
        >
          <Sparkles className="w-3.5 h-3.5" />
        </button>

        <button
          type="button"
          onClick={onToggleTheme}
          title={
            theme === 'cosmic'
              ? 'Chuyển sang giao diện Sáng'
              : theme === 'light'
                ? 'Chuyển sang giao diện Tối cổ điển'
                : 'Chuyển sang giao diện Kính mờ Vàng-Xanh'
          }
          className="w-9 h-10 flex items-center justify-center text-[var(--text-secondary)] hover:text-[var(--text-primary)] hover:bg-[var(--bg-hover)] transition-colors cursor-pointer"
        >
          {theme === 'light' ? (
            <Moon className="w-3.5 h-3.5" />
          ) : (
            <Sun className="w-3.5 h-3.5" />
          )}
        </button>

        <div className="w-px h-4 bg-[var(--border)] mx-1" />

        <button
          type="button"
          onClick={() => void invoke('window.minimize').catch(() => {})}
          title="Thu nhỏ"
          className="w-11 h-10 flex items-center justify-center text-[var(--text-secondary)] hover:text-[var(--text-primary)] hover:bg-[var(--bg-hover)] transition-colors cursor-pointer"
        >
          <Minus className="w-3.5 h-3.5" />
        </button>

        <button
          type="button"
          onClick={() => void invoke('window.toggleMaximize').catch(() => {})}
          title={maximized ? 'Khôi phục kích thước' : 'Phóng to'}
          className="w-11 h-10 flex items-center justify-center text-[var(--text-secondary)] hover:text-[var(--text-primary)] hover:bg-[var(--bg-hover)] transition-colors cursor-pointer"
        >
          {maximized ? (
            <Copy className="w-3 h-3" />
          ) : (
            <Square className="w-3 h-3" />
          )}
        </button>

        <button
          type="button"
          onClick={() => void invoke('window.close').catch(() => {})}
          title="Đóng ứng dụng"
          className="w-11 h-10 flex items-center justify-center text-[var(--text-secondary)] hover:text-white hover:bg-[#E81123] transition-colors cursor-pointer"
        >
          <X className="w-4 h-4" />
        </button>
      </div>
    </header>
  );
};
