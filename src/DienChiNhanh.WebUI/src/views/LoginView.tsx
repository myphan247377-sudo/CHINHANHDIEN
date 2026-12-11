import React, { useState } from 'react';
import {
  Zap,
  Lock,
  User,
  LogIn,
  Loader2,
  AlertCircle,
  Sparkles,
  Phone,
  Copy,
  Eye,
  EyeOff,
} from 'lucide-react';
import { invoke } from '../lib/bridge';
import { AppInfoDto, ToastItem, UserDto } from '../lib/types';

interface LoginViewProps {
  appInfo: AppInfoDto | null;
  onLoginSuccess: (user: UserDto) => void;
  onOpenThemeSettings?: () => void;
  onToast: (toast: Omit<ToastItem, 'id'>) => void;
}

const SUPPORT_PHONE_DISPLAY = '0346 902 527';
const SUPPORT_PHONE_RAW = '0346902527';

export const LoginView: React.FC<LoginViewProps> = ({
  appInfo,
  onLoginSuccess,
  onOpenThemeSettings,
  onToast,
}) => {
  const [username, setUsername] = useState('');
  const [password, setPassword] = useState('');
  const [showPassword, setShowPassword] = useState(false);
  const [submitting, setSubmitting] = useState(false);
  const [errorMsg, setErrorMsg] = useState<string | null>(null);

  const handleCopySupportPhone = async () => {
    try {
      await navigator.clipboard.writeText(SUPPORT_PHONE_RAW);
      onToast({
        kind: 'success',
        message: `Đã sao chép số hỗ trợ ${SUPPORT_PHONE_DISPLAY}.`,
      });
    } catch {
      onToast({
        kind: 'info',
        message: `Số điện thoại hỗ trợ khách hàng: ${SUPPORT_PHONE_DISPLAY}.`,
      });
    }
  };

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    if (submitting) return;
    setErrorMsg(null);
    setSubmitting(true);
    try {
      const user = await invoke<UserDto>('auth.login', {
        username: username.trim(),
        password,
      });
      onToast({
        kind: 'success',
        message: `Xin chào ${user.fullName}!`,
      });
      onLoginSuccess(user);
    } catch (err) {
      setErrorMsg(err instanceof Error ? err.message : String(err));
    } finally {
      setSubmitting(false);
    }
  };

  return (
    <div className="h-full w-full flex items-center justify-center p-4 animate-fade-in">
      <div className="cosmic-frame cosmic-panel relative w-full max-w-[420px] rounded-2xl bg-[var(--bg-surface)] border border-[var(--border-strong)] shadow-[var(--shadow-modal)] overflow-hidden">
        <svg
          aria-hidden="true"
          viewBox="0 0 88 44"
          className="cosmic-only pointer-events-none absolute top-2 right-3 w-16 h-8 opacity-75 z-10"
          fill="none"
        >
          <path
            d="M12 22 C28 10, 48 30, 74 12"
            stroke="url(#dcnLoginGoldCyan)"
            strokeWidth="1.3"
            strokeLinecap="round"
            opacity="0.7"
          />
          <circle cx="74" cy="12" r="2.2" fill="#fbbf24" />
          <circle cx="48" cy="21" r="1.6" fill="#38bdf8" />
          <circle cx="24" cy="17" r="1.2" fill="#fde68a" />
          <defs>
            <linearGradient id="dcnLoginGoldCyan" x1="12" y1="22" x2="74" y2="12" gradientUnits="userSpaceOnUse">
              <stop stopColor="#38bdf8" />
              <stop offset="1" stopColor="#fbbf24" />
            </linearGradient>
          </defs>
        </svg>
        <div className="px-6 pt-6 pb-4 border-b border-[var(--border)] bg-[var(--bg-elevated)] flex items-center gap-3">
          <div className="w-10 h-10 rounded-xl bg-gradient-to-br from-amber-400 via-sky-400 to-cyan-400 flex items-center justify-center shadow-md shrink-0">
            <Zap className="w-5 h-5 text-white stroke-[2.2]" />
          </div>
          <div className="min-w-0">
            <h1 className="text-[16px] font-bold text-[var(--text-primary)] tracking-tight">
              Đăng nhập Electricity bill ProMax
            </h1>
            <p className="text-[12px] text-[var(--text-muted)]">
              Phân quyền theo vai trò &amp; ghi nhận nhật ký thao tác
            </p>
          </div>
        </div>

        <form onSubmit={(e) => void handleSubmit(e)} className="p-6 space-y-4">
          {errorMsg && (
            <div className="p-3 rounded-lg bg-[var(--danger-soft)] border border-[var(--danger)]/30 flex items-start gap-2 text-[12px] text-[var(--danger-text)]">
              <AlertCircle className="w-4 h-4 shrink-0 mt-0.5" />
              <span>{errorMsg}</span>
            </div>
          )}

          <div>
            <label className="block text-[12px] font-medium text-[var(--text-secondary)] mb-1">
              Tên đăng nhập
            </label>
            <div className="relative">
              <User className="w-4 h-4 text-[var(--text-muted)] absolute left-3 top-1/2 -translate-y-1/2" />
              <input
                type="text"
                autoFocus
                value={username}
                onChange={(e) => setUsername(e.target.value)}
                placeholder="Nhập tên đăng nhập"
                className="w-full h-9.5 pl-9 pr-3 rounded-lg bg-[var(--bg-input)] border border-[var(--border)] focus:border-[var(--accent)] text-[13px] text-[var(--text-primary)] outline-none"
              />
            </div>
          </div>

          <div>
            <label className="block text-[12px] font-medium text-[var(--text-secondary)] mb-1">
              Mật khẩu
            </label>
            <div className="relative">
              <Lock className="w-4 h-4 text-[var(--text-muted)] absolute left-3 top-1/2 -translate-y-1/2" />
              <input
                type={showPassword ? 'text' : 'password'}
                value={password}
                onChange={(e) => setPassword(e.target.value)}
                placeholder="Nhập mật khẩu"
                className="w-full h-9.5 pl-9 pr-9 rounded-lg bg-[var(--bg-input)] border border-[var(--border)] focus:border-[var(--accent)] text-[13px] text-[var(--text-primary)] outline-none"
              />
              <button
                type="button"
                onClick={() => setShowPassword((v) => !v)}
                title={showPassword ? 'Ẩn mật khẩu' : 'Hiện mật khẩu'}
                className="absolute right-2.5 top-1/2 -translate-y-1/2 text-[var(--text-muted)] hover:text-[var(--text-primary)] cursor-pointer"
              >
                {showPassword ? <EyeOff className="w-4 h-4" /> : <Eye className="w-4 h-4" />}
              </button>
            </div>
          </div>

          <button
            type="submit"
            disabled={submitting}
            className="cosmic-btn-accent w-full h-9.5 rounded-lg text-[13px] font-semibold bg-[var(--accent)] hover:bg-[var(--accent-hover)] text-white flex items-center justify-center gap-2 transition-colors cursor-pointer disabled:opacity-50"
          >
            {submitting ? (
              <Loader2 className="w-4 h-4 animate-spin" />
            ) : (
              <LogIn className="w-4 h-4" />
            )}
            Đăng nhập Electricity bill ProMax
          </button>

          {/* Hỗ trợ khách hàng */}
          <div className="pt-3 border-t border-[var(--border)]">
            <div className="p-3 rounded-xl bg-[var(--bg-elevated)] border border-[var(--border)] space-y-2">
              <div className="flex items-center justify-between gap-2">
                <div className="flex items-center gap-1.5 text-[11px] font-semibold uppercase tracking-wider text-[var(--accent-text)]">
                  <Phone className="w-3.5 h-3.5" />
                  Liên hệ hỗ trợ khách hàng
                </div>
                <button
                  type="button"
                  onClick={() => void handleCopySupportPhone()}
                  className="h-6.5 px-2 rounded-md text-[11px] font-medium bg-[var(--bg-surface)] hover:bg-[var(--bg-hover)] text-[var(--text-secondary)] border border-[var(--border)] inline-flex items-center gap-1 cursor-pointer"
                >
                  <Copy className="w-3 h-3" />
                  Sao chép
                </button>
              </div>
              <a
                href={`tel:${SUPPORT_PHONE_RAW}`}
                className="inline-flex items-center gap-2 text-[15px] font-bold font-mono text-[var(--text-primary)] hover:text-[var(--accent-text)] transition-colors"
              >
                {SUPPORT_PHONE_DISPLAY}
              </a>
              <p className="text-[11px] text-[var(--text-muted)] leading-relaxed">
                Hỗ trợ cấp lại mật khẩu, tra cứu hóa đơn &amp; giải đáp dịch vụ điện lực.
              </p>
            </div>
          </div>
        </form>

        <div className="px-6 py-3 bg-[var(--bg-elevated)] border-t border-[var(--border)] flex items-center justify-between text-[11.5px] text-[var(--text-muted)]">
          <span className="truncate">
            {appInfo
              ? appInfo.connected
                ? 'Hệ thống · Đã sẵn sàng'
                : 'Hệ thống · Chưa kết nối'
              : 'Đang kiểm tra kết nối...'}
          </span>
          <div className="flex items-center gap-3 shrink-0 ml-2">
            {onOpenThemeSettings && (
              <button
                type="button"
                onClick={onOpenThemeSettings}
                className="inline-flex items-center gap-1 text-[var(--gold)] hover:underline cursor-pointer"
              >
                <Sparkles className="w-3 h-3" /> Đổi nền
              </button>
            )}
          </div>
        </div>
      </div>
    </div>
  );
};
