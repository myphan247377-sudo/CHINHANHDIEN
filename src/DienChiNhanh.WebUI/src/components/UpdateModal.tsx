import React, { useCallback, useEffect, useRef, useState } from 'react';
import {
  DownloadCloud,
  CheckCircle2,
  AlertTriangle,
  Loader2,
  X,
  RefreshCw,
  ExternalLink,
  ShieldCheck,
  RotateCw,
} from 'lucide-react';
import { invoke } from '../lib/bridge';
import {
  AppDownloadUpdateResult,
  AppUpdateProgressDto,
  AppVersionCheckResult,
  ToastItem,
} from '../lib/types';

interface UpdateModalProps {
  open: boolean;
  initialCheckResult: AppVersionCheckResult | null;
  autoStartDownload: boolean;
  progress: AppUpdateProgressDto | null;
  onUpdateChecked: (res: AppVersionCheckResult) => void;
  onClearAutoStart: () => void;
  onClose: () => void;
  onToast: (toast: Omit<ToastItem, 'id'>) => void;
}

function formatSizeMb(bytes?: number | null): string | null {
  if (!bytes || bytes <= 0) return null;
  return `${(bytes / (1024 * 1024)).toFixed(1)} MB`;
}

export const UpdateModal: React.FC<UpdateModalProps> = ({
  open,
  initialCheckResult,
  autoStartDownload,
  progress,
  onUpdateChecked,
  onClearAutoStart,
  onClose,
  onToast,
}) => {
  const [checking, setChecking] = useState(false);
  const [downloading, setDownloading] = useState(false);
  const downloadingRef = useRef(false);
  const [checkResult, setCheckResult] = useState<AppVersionCheckResult | null>(initialCheckResult);
  const [downloadResult, setDownloadResult] = useState<AppDownloadUpdateResult | null>(null);
  const [errorMsg, setErrorMsg] = useState<string | null>(null);

  const handleDownload = useCallback(
    async (targetResult?: AppVersionCheckResult | null) => {
      const target = targetResult ?? checkResult;
      if (!target?.downloadUrl || downloadingRef.current) return;

      downloadingRef.current = true;
      setDownloading(true);
      setErrorMsg(null);
      setDownloadResult(null);
      try {
        const res = await invoke<AppDownloadUpdateResult>('app.downloadUpdate', {
          downloadUrl: target.downloadUrl,
          assetName: target.downloadAssetName ?? 'DienChiNhanh.Desktop.exe',
          checksumUrl: target.checksumUrl ?? null,
          launchInstaller: true,
        });
        setDownloadResult(res);
        onToast({
          kind: 'success',
          message:
            res.message ||
            (res.checksumVerified
              ? `Đã tải ${res.fileName} và xác thực SHA-256 thành công!`
              : `Đã tải bản cập nhật về ${res.fileName}.`),
        });
      } catch (err) {
        setErrorMsg(err instanceof Error ? err.message : String(err));
      } finally {
        downloadingRef.current = false;
        setDownloading(false);
      }
    },
    [checkResult, onToast],
  );

  const runCheck = useCallback(async () => {
    setChecking(true);
    setErrorMsg(null);
    setDownloadResult(null);
    try {
      const res = await invoke<AppVersionCheckResult>('app.checkUpdate');
      setCheckResult(res);
      onUpdateChecked(res);
    } catch (err) {
      setErrorMsg(err instanceof Error ? err.message : String(err));
    } finally {
      setChecking(false);
    }
  }, [onUpdateChecked]);

  useEffect(() => {
    if (!open) return;

    if (initialCheckResult) {
      setCheckResult(initialCheckResult);
      setErrorMsg(null);
      if (autoStartDownload && initialCheckResult.hasUpdate && initialCheckResult.downloadUrl) {
        onClearAutoStart();
        void handleDownload(initialCheckResult);
      }
    } else {
      void runCheck();
    }
  }, [open, initialCheckResult, autoStartDownload, onClearAutoStart, handleDownload, runCheck]);

  if (!open) return null;

  const handleOpenReleases = () => {
    const url = checkResult?.releaseUrl || 'https://github.com/myphan732005-crypto/DIenChiNhanh/releases';
    void invoke('app.openExternalUrl', { url }).catch(() => {});
  };

  const sizeLabel = formatSizeMb(checkResult?.downloadSizeBytes);
  const pct = Math.max(0, Math.min(100, progress?.percent ?? 0));

  return (
    <div
      className="fixed inset-0 z-50 flex items-center justify-center bg-black/60 backdrop-blur-[2px] p-4"
      onMouseDown={(e) => {
        if (e.target === e.currentTarget && !downloading) onClose();
      }}
    >
      <div className="animate-modal-in w-full max-w-[520px] rounded-xl bg-[var(--bg-surface)] border border-[var(--border-strong)] shadow-[var(--shadow-modal)] overflow-hidden">
        <div className="px-5 py-3.5 border-b border-[var(--border)] bg-[var(--bg-elevated)] flex items-center justify-between">
          <div className="flex items-center gap-2.5">
            <div className="w-8 h-8 rounded-lg bg-[var(--accent-soft)] text-[var(--accent-text)] flex items-center justify-center">
              <DownloadCloud className="w-4 h-4" />
            </div>
            <div>
              <h3 className="text-[14px] font-semibold text-[var(--text-primary)]">
                Cập nhật ứng dụng tự động
              </h3>
              <p className="text-[11.5px] text-[var(--text-muted)]">
                Tải trực tiếp từ GitHub Releases, xác thực SHA-256 và tự thay thế bản mới.
              </p>
            </div>
          </div>

          <button
            type="button"
            disabled={downloading}
            onClick={onClose}
            className="w-7 h-7 rounded-md flex items-center justify-center text-[var(--text-muted)] hover:text-[var(--text-primary)] hover:bg-[var(--bg-hover)] cursor-pointer disabled:opacity-40"
          >
            <X className="w-4 h-4" />
          </button>
        </div>

        <div className="p-5 space-y-4">
          {checking && (
            <div className="py-6 flex flex-col items-center justify-center gap-2 text-[12.5px] text-[var(--text-secondary)]">
              <Loader2 className="w-5 h-5 animate-spin text-[var(--accent-text)]" />
              Đang kiểm tra phiên bản mới trên GitHub Releases...
            </div>
          )}

          {errorMsg && (
            <div className="p-3 rounded-lg bg-[var(--danger-soft)] border border-[var(--danger)]/30 flex items-start gap-2 text-[12px] text-[var(--danger-text)]">
              <AlertTriangle className="w-4 h-4 shrink-0 mt-0.5" />
              <span>{errorMsg}</span>
            </div>
          )}

          {!checking && checkResult && (
            <div className="space-y-3">
              <div className="grid grid-cols-2 gap-2.5">
                <div className="p-3 rounded-lg bg-[var(--bg-elevated)] border border-[var(--border)]">
                  <div className="text-[11px] text-[var(--text-muted)]">Phiên bản đang cài</div>
                  <div className="text-[16px] font-mono font-bold text-[var(--text-primary)]">
                    v{checkResult.currentVersion}
                  </div>
                </div>
                <div className="p-3 rounded-lg bg-[var(--bg-elevated)] border border-[var(--border)]">
                  <div className="text-[11px] text-[var(--text-muted)]">Mới nhất trên GitHub</div>
                  <div className="text-[16px] font-mono font-bold text-[var(--accent-text)]">
                    v{checkResult.latestVersion}
                  </div>
                </div>
              </div>

              <div
                className={`p-3 rounded-lg border flex items-start gap-2.5 text-[12.5px] ${
                  checkResult.hasUpdate
                    ? 'bg-[var(--accent-soft)] border-[var(--accent)]/40 text-[var(--accent-text)]'
                    : 'bg-[var(--success-soft)] border-[var(--success)]/30 text-[var(--success-text)]'
                }`}
              >
                <CheckCircle2 className="w-4 h-4 shrink-0 mt-0.5" />
                <div className="space-y-1">
                  <div className="font-semibold">
                    {checkResult.hasUpdate
                      ? `Có bản cập nhật mới: ${checkResult.releaseName || 'v' + checkResult.latestVersion}`
                      : 'Bạn đang dùng phiên bản mới nhất.'}
                  </div>
                  {checkResult.releaseNotes && (
                    <p className="text-[11.5px] opacity-90 whitespace-pre-line line-clamp-4">
                      {checkResult.releaseNotes}
                    </p>
                  )}
                </div>
              </div>

              {downloading && (
                <div className="p-3.5 rounded-lg bg-[var(--bg-elevated)] border border-[var(--border-strong)] space-y-2">
                  <div className="flex items-center justify-between gap-2 text-[12px]">
                    <span className="font-medium text-[var(--text-primary)] flex items-center gap-1.5">
                      <Loader2 className="w-3.5 h-3.5 animate-spin text-[var(--accent-text)]" />
                      {progress?.message || 'Đang tải phiên bản mới...'}
                    </span>
                    <span className="font-mono font-semibold text-[var(--accent-text)] tabular-nums">
                      {pct}%
                    </span>
                  </div>
                  <div className="w-full h-2 rounded-full bg-[var(--bg-input)] overflow-hidden border border-[var(--border)]">
                    <div
                      className="h-full bg-[var(--accent)] transition-all duration-150"
                      style={{ width: `${pct}%` }}
                    />
                  </div>
                </div>
              )}

              {downloadResult && (
                <div className="p-3 rounded-lg bg-[var(--bg-elevated)] border border-[var(--border)] text-[11.5px] space-y-1.5">
                  <div className="flex items-center gap-1.5 font-semibold text-[var(--success-text)]">
                    <ShieldCheck className="w-4 h-4 shrink-0" />
                    {downloadResult.checksumVerified
                      ? 'Đã xác thực toàn vẹn SHA-256 trùng khớp!'
                      : 'Đã tải xong tệp cập nhật'}
                  </div>
                  {downloadResult.message && (
                    <div className="text-[var(--text-primary)]">{downloadResult.message}</div>
                  )}
                  {downloadResult.willRestart && (
                    <div className="flex items-center gap-1.5 text-[var(--accent-text)] font-medium">
                      <RotateCw className="w-3.5 h-3.5 animate-spin shrink-0" />
                      Ứng dụng đang tự động đóng để chuyển sang phiên bản mới...
                    </div>
                  )}
                  <div className="font-mono text-[var(--text-muted)] break-all">
                    {downloadResult.filePath}
                  </div>
                </div>
              )}
            </div>
          )}

          <div className="pt-3 border-t border-[var(--border)] flex flex-wrap items-center justify-between gap-2">
            <button
              type="button"
              onClick={handleOpenReleases}
              className="h-8.5 px-2.5 rounded-lg text-[11.5px] font-medium text-[var(--text-muted)] hover:text-[var(--text-primary)] hover:bg-[var(--bg-hover)] flex items-center gap-1.5 cursor-pointer"
            >
              <ExternalLink className="w-3.5 h-3.5" />
              Mở trang Releases
            </button>

            <div className="flex items-center gap-2">
              <button
                type="button"
                disabled={checking || downloading}
                onClick={() => void runCheck()}
                className="h-8.5 px-3 rounded-lg text-[12px] font-medium bg-[var(--bg-elevated)] hover:bg-[var(--bg-hover)] text-[var(--text-primary)] border border-[var(--border-strong)] flex items-center gap-1.5 cursor-pointer disabled:opacity-50"
              >
                <RefreshCw className={`w-3.5 h-3.5 ${checking ? 'animate-spin' : ''}`} />
                Kiểm tra lại
              </button>

              {checkResult?.hasUpdate && checkResult.downloadUrl && (
                <button
                  type="button"
                  disabled={downloading}
                  onClick={() => void handleDownload()}
                  className="h-8.5 px-4 rounded-lg text-[12px] font-semibold bg-[var(--accent)] hover:bg-[var(--accent-hover)] text-white flex items-center gap-1.5 cursor-pointer disabled:opacity-50"
                >
                  {downloading ? (
                    <Loader2 className="w-3.5 h-3.5 animate-spin" />
                  ) : (
                    <DownloadCloud className="w-3.5 h-3.5" />
                  )}
                  {sizeLabel ? `Cập nhật ngay (${sizeLabel})` : 'Cập nhật ngay'}
                </button>
              )}
            </div>
          </div>
        </div>
      </div>
    </div>
  );
};
