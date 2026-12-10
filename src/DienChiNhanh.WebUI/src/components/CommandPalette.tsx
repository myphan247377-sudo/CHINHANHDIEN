import React, { useEffect, useMemo, useRef, useState } from 'react';
import {
  Search,
  Sun,
  Moon,
  Sparkles,
  Database,
  CornerDownLeft,
  PanelLeft,
  LogOut,
  DownloadCloud,
} from 'lucide-react';
import { NAV_ITEMS } from './Sidebar';
import { TabKey, ThemeMode, UserDto } from '../lib/types';

interface CommandPaletteProps {
  open: boolean;
  theme: ThemeMode;
  currentUser: UserDto | null;
  onClose: () => void;
  onSelectTab: (tab: TabKey) => void;
  onToggleTheme: () => void;
  onOpenThemeSettings: () => void;
  onToggleSidebar: () => void;
  onOpenDbSettings: () => void;
  onOpenUpdateModal: () => void;
  onLogout: () => void;
}

interface PaletteCommand {
  id: string;
  group: string;
  label: string;
  hint: string;
  icon: React.ComponentType<{ className?: string }>;
  keywords: string;
  run: () => void;
}

export const CommandPalette: React.FC<CommandPaletteProps> = ({
  open,
  theme,
  currentUser,
  onClose,
  onSelectTab,
  onToggleTheme,
  onOpenThemeSettings,
  onToggleSidebar,
  onOpenDbSettings,
  onOpenUpdateModal,
  onLogout,
}) => {
  const [query, setQuery] = useState('');
  const [selectedIndex, setSelectedIndex] = useState(0);
  const inputRef = useRef<HTMLInputElement>(null);

  const commands = useMemo<PaletteCommand[]>(() => {
    const navCommands: PaletteCommand[] = currentUser
      ? NAV_ITEMS.filter((item) => item.allowedRoles.includes(currentUser.role)).map(
          (item) => ({
            id: `nav:${item.key}`,
            group: 'Điều hướng màn hình',
            label: `${item.step}. ${item.label}`,
            hint: item.description,
            icon: item.icon,
            keywords: `${item.label} ${item.description} ${item.step}`,
            run: () => onSelectTab(item.key),
          }),
        )
      : [];

    const sysCommands: PaletteCommand[] = [
      {
        id: 'action:custom-theme',
        group: 'Hệ thống',
        label: 'Tùy chỉnh giao diện kính mờ & hình nền',
        hint: 'Chọn ảnh nền riêng, độ mờ kính và viền Vàng – Xanh',
        icon: Sparkles,
        keywords: 'custom theme wallpaper hình nền kính mờ vàng xanh glass',
        run: onOpenThemeSettings,
      },
      {
        id: 'action:theme',
        group: 'Hệ thống',
        label:
          theme === 'cosmic'
            ? 'Chuyển sang giao diện Sáng (Light Mode)'
            : theme === 'light'
              ? 'Chuyển sang giao diện Tối cổ điển (Dark Mode)'
              : 'Chuyển sang giao diện Kính mờ Vàng-Xanh (Cosmic)',
        hint: 'Chuyển đổi nhanh chế độ màu toàn ứng dụng',
        icon: theme === 'light' ? Moon : Sun,
        keywords: 'theme sáng tối dark light cosmic kính mờ màu giao diện',
        run: onToggleTheme,
      },
      {
        id: 'action:sidebar',
        group: 'Hệ thống',
        label: 'Thu gọn / Mở rộng thanh điều hướng bên trái',
        hint: 'Thay đổi không gian hiển thị',
        icon: PanelLeft,
        keywords: 'sidebar thu gọn mở rộng menu',
        run: onToggleSidebar,
      },
      {
        id: 'action:checkupdate',
        group: 'Hệ thống',
        label: 'Kiểm tra bản cập nhật mới (GitHub Releases)',
        hint: 'So sánh phiên bản, tải về và xác thực SHA-256',
        icon: DownloadCloud,
        keywords: 'update cập nhật phiên bản github release',
        run: onOpenUpdateModal,
      },
    ];

    if (currentUser?.role === 'Admin') {
      sysCommands.push({
        id: 'action:dbsettings',
        group: 'Hệ thống',
        label: 'Cấu hình kết nối SQL Server / API Server',
        hint: 'Đổi chế độ DirectSql / ApiServer hoặc tài khoản CSDL',
        icon: Database,
        keywords: 'sql server api server signalr database db kết nối cấu hình',
        run: onOpenDbSettings,
      });
    }

    if (currentUser) {
      sysCommands.push({
        id: 'action:logout',
        group: 'Hệ thống',
        label: `Đăng xuất khỏi tài khoản ${currentUser.username}`,
        hint: 'Chuyển sang tài khoản khác',
        icon: LogOut,
        keywords: 'logout đăng xuất đổi tài khoản user',
        run: onLogout,
      });
    }

    return [...navCommands, ...sysCommands];
  }, [
    currentUser,
    theme,
    onSelectTab,
    onToggleTheme,
    onOpenThemeSettings,
    onToggleSidebar,
    onOpenDbSettings,
    onOpenUpdateModal,
    onLogout,
  ]);

  const filtered = useMemo(() => {
    const term = query.trim().toLowerCase();
    if (!term) return commands;
    return commands.filter(
      (c) =>
        c.label.toLowerCase().includes(term) ||
        c.hint.toLowerCase().includes(term) ||
        c.keywords.toLowerCase().includes(term),
    );
  }, [commands, query]);

  useEffect(() => {
    if (open) {
      setQuery('');
      setSelectedIndex(0);
      setTimeout(() => inputRef.current?.focus(), 10);
    }
  }, [open]);

  useEffect(() => {
    setSelectedIndex(0);
  }, [query]);

  if (!open) return null;

  const handleKeyDown = (e: React.KeyboardEvent) => {
    if (e.key === 'Escape') {
      e.preventDefault();
      onClose();
    } else if (e.key === 'ArrowDown') {
      e.preventDefault();
      setSelectedIndex((prev) =>
        filtered.length === 0 ? 0 : (prev + 1) % filtered.length,
      );
    } else if (e.key === 'ArrowUp') {
      e.preventDefault();
      setSelectedIndex((prev) =>
        filtered.length === 0
          ? 0
          : (prev - 1 + filtered.length) % filtered.length,
      );
    } else if (e.key === 'Enter' && filtered[selectedIndex]) {
      e.preventDefault();
      filtered[selectedIndex].run();
      onClose();
    }
  };

  return (
    <div
      className="fixed inset-0 z-50 flex items-start justify-center pt-[14vh] bg-black/55 backdrop-blur-[2px]"
      onMouseDown={(e) => {
        if (e.target === e.currentTarget) onClose();
      }}
      onKeyDown={handleKeyDown}
    >
      <div className="animate-modal-in w-full max-w-[540px] mx-4 rounded-xl bg-[var(--bg-surface)] border border-[var(--border-strong)] shadow-[var(--shadow-modal)] overflow-hidden">
        <div className="flex items-center gap-2.5 px-3.5 h-12 border-b border-[var(--border)]">
          <Search className="w-4 h-4 text-[var(--text-muted)] shrink-0" />
          <input
            ref={inputRef}
            type="text"
            value={query}
            onChange={(e) => setQuery(e.target.value)}
            placeholder="Nhập tên màn hình hoặc lệnh nhanh..."
            className="flex-1 bg-transparent text-[13.5px] text-[var(--text-primary)] placeholder:text-[var(--text-muted)] outline-none"
          />
          <kbd className="text-[10.5px] font-mono px-1.5 py-0.5 rounded bg-[var(--bg-elevated)] text-[var(--text-muted)] border border-[var(--border)]">
            ESC
          </kbd>
        </div>

        <div className="max-h-[340px] overflow-y-auto p-1.5">
          {filtered.length === 0 ? (
            <div className="py-10 text-center text-[13px] text-[var(--text-muted)]">
              Không tìm thấy lệnh phù hợp với "{query}"
            </div>
          ) : (
            filtered.map((cmd, idx) => {
              const Icon = cmd.icon;
              const selected = idx === selectedIndex;
              return (
                <button
                  key={cmd.id}
                  type="button"
                  onMouseEnter={() => setSelectedIndex(idx)}
                  onClick={() => {
                    cmd.run();
                    onClose();
                  }}
                  className={`w-full flex items-center gap-3 px-3 py-2.5 rounded-lg text-left transition-colors cursor-pointer ${
                    selected
                      ? 'bg-[var(--accent-soft)] text-[var(--text-primary)]'
                      : 'text-[var(--text-secondary)] hover:bg-[var(--bg-hover)]'
                  }`}
                >
                  <div
                    className={`w-7 h-7 rounded-md flex items-center justify-center shrink-0 border ${
                      selected
                        ? 'bg-[var(--accent)] text-white border-transparent'
                        : 'bg-[var(--bg-elevated)] text-[var(--text-secondary)] border-[var(--border)]'
                    }`}
                  >
                    <Icon className="w-3.5 h-3.5" />
                  </div>
                  <div className="flex-1 min-w-0">
                    <div className="text-[13px] font-medium text-[var(--text-primary)] truncate">
                      {cmd.label}
                    </div>
                    <div className="text-[11.5px] text-[var(--text-muted)] truncate">
                      {cmd.hint}
                    </div>
                  </div>
                  {selected && (
                    <CornerDownLeft className="w-3.5 h-3.5 text-[var(--accent-text)] shrink-0" />
                  )}
                </button>
              );
            })
          )}
        </div>
      </div>
    </div>
  );
};
