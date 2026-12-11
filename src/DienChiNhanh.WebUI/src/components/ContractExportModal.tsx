import React, { useCallback, useEffect, useState } from 'react';
import {
  CheckCircle2,
  Copy,
  Download,
  ExternalLink,
  FileCode2,
  FileSpreadsheet,
  FileText,
  Loader2,
  Printer,
  ShieldCheck,
  X,
} from 'lucide-react';
import { BridgeError, invoke } from '../lib/bridge';
import { formatDateOnly, formatDateTime } from '../lib/format';
import {
  ContractDocumentBundleDto,
  ContractExportResultDto,
  ToastItem,
} from '../lib/types';

interface ContractExportModalProps {
  open: boolean;
  customerId: number | null;
  contractId?: number | null;
  isNewlyRegistered?: boolean;
  onClose: () => void;
  onToast: (toast: Omit<ToastItem, 'id'>) => void;
}

export const ContractExportModal: React.FC<ContractExportModalProps> = ({
  open,
  customerId,
  contractId = null,
  isNewlyRegistered = false,
  onClose,
  onToast,
}) => {
  const [loading, setLoading] = useState(false);
  const [busyAction, setBusyAction] = useState<string | null>(null);
  const [bundle, setBundle] = useState<ContractDocumentBundleDto | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [previewTab, setPreviewTab] = useState<'electronic' | 'xml'>('electronic');
  const [lastExported, setLastExported] = useState<{ filePath: string; format: string } | null>(null);

  const loadDocument = useCallback(async () => {
    if (!open || !customerId) return;
    setLoading(true);
    setError(null);
    setLastExported(null);
    try {
      const res = await invoke<ContractDocumentBundleDto>('contracts.getDocument', {
        customerId,
        contractId,
      });
      setBundle(res);
    } catch (err) {
      const msg =
        err instanceof BridgeError
          ? err.message
          : err instanceof Error
            ? err.message
            : 'Không thể tải dữ liệu hợp đồng.';
      setError(msg);
    } finally {
      setLoading(false);
    }
  }, [open, customerId, contractId]);

  useEffect(() => {
    if (open && customerId) {
      setPreviewTab('electronic');
      void loadDocument();
    } else {
      setBundle(null);
      setError(null);
      setLastExported(null);
    }
  }, [open, customerId, loadDocument]);

  if (!open) return null;

  const doc = bundle?.document;

  const handleExportWord = async (format: 'docx' | 'doc') => {
    if (!customerId || busyAction) return;
    setBusyAction(format);
    try {
      const res = await invoke<ContractExportResultDto>('contracts.exportDocx', {
        customerId,
        contractId: doc?.contractId ?? contractId,
        format,
      });
      if (res.cancelled) return;
      if (res.saved && res.filePath) {
        const usedFormat = res.format ?? format;
        setLastExported({ filePath: res.filePath, format: usedFormat });
        onToast({
          kind: 'success',
          title: `Đã xuất file Word (.${usedFormat})`,
          message: res.filePath,
        });
      }
    } catch (err) {
      onToast({
        kind: 'error',
        title: 'Lỗi xuất file Word',
        message: err instanceof Error ? err.message : String(err),
      });
    } finally {
      setBusyAction(null);
    }
  };

  const handleExportPdf = async () => {
    if (!customerId || busyAction) return;
    setBusyAction('pdf');
    try {
      const res = await invoke<ContractExportResultDto>('contracts.exportPdf', {
        customerId,
        contractId: doc?.contractId ?? contractId,
      });
      if (res.cancelled) return;
      if (res.saved && res.filePath) {
        setLastExported({ filePath: res.filePath, format: 'pdf' });
        onToast({
          kind: 'success',
          title: 'Đã xuất file PDF hợp đồng',
          message: res.filePath,
        });
      } else if (res.fallbackPreviewOpened) {
        onToast({
          kind: 'info',
          title: 'Đã mở bản xem trước in PDF',
          message: res.message || 'Chọn Microsoft Print to PDF để lưu thành tệp PDF.',
        });
      }
    } catch (err) {
      onToast({
        kind: 'error',
        title: 'Lỗi xuất PDF hợp đồng',
        message: err instanceof Error ? err.message : String(err),
      });
    } finally {
      setBusyAction(null);
    }
  };

  const handleExportElectronic = async (format: 'html' | 'xml') => {
    if (!customerId || busyAction) return;
    setBusyAction(`e-${format}`);
    try {
      const res = await invoke<ContractExportResultDto>('contracts.exportElectronic', {
        customerId,
        contractId: doc?.contractId ?? contractId,
        format,
      });
      if (res.cancelled) return;
      if (res.saved && res.filePath) {
        setLastExported({ filePath: res.filePath, format });
        onToast({
          kind: 'success',
          title: `Đã xuất Hợp đồng điện tử (.${format})`,
          message: res.filePath,
        });
      }
    } catch (err) {
      onToast({
        kind: 'error',
        title: 'Lỗi xuất Hợp đồng điện tử',
        message: err instanceof Error ? err.message : String(err),
      });
    } finally {
      setBusyAction(null);
    }
  };

  const handleNativePrint = async () => {
    if (!customerId || busyAction) return;
    setBusyAction('print');
    try {
      await invoke('contracts.printNative', {
        customerId,
        contractId: doc?.contractId ?? contractId,
      });
    } catch (err) {
      onToast({
        kind: 'error',
        title: 'Không thể mở cửa sổ in',
        message: err instanceof Error ? err.message : String(err),
      });
    } finally {
      setBusyAction(null);
    }
  };

  const handleOpenExportedFile = async () => {
    if (!lastExported?.filePath) return;
    try {
      await invoke('contracts.openExportedFile', { filePath: lastExported.filePath });
    } catch (err) {
      onToast({
        kind: 'error',
        title: 'Không mở được tệp',
        message: err instanceof Error ? err.message : String(err),
      });
    }
  };

  const handleCopyXml = async () => {
    if (!bundle?.electronicXml) return;
    try {
      await navigator.clipboard.writeText(bundle.electronicXml);
      onToast({ kind: 'success', message: 'Đã sao chép nội dung XML Hợp đồng điện tử.' });
    } catch {
      onToast({ kind: 'info', message: 'Không thể truy cập clipboard.' });
    }
  };

  return (
    <div className="fixed inset-0 z-50 flex items-center justify-center bg-black/65 backdrop-blur-xs p-3 sm:p-5">
      <div className="w-full max-w-5xl h-[90vh] flex flex-col rounded-2xl bg-[var(--bg-surface)] border border-[var(--border)] shadow-2xl overflow-hidden animate-fade-in">
        {/* Header */}
        <div className="px-5 py-3.5 border-b border-[var(--border)] bg-[var(--bg-elevated)] flex items-center justify-between gap-3">
          <div className="flex items-center gap-2.5 min-w-0">
            <div className="w-9 h-9 rounded-xl bg-[var(--accent-soft)] text-[var(--accent-text)] flex items-center justify-center shrink-0">
              <FileText className="w-4.5 h-4.5" />
            </div>
            <div className="min-w-0">
              <div className="flex flex-wrap items-center gap-2">
                <h3 className="text-[14.5px] font-semibold text-[var(--text-primary)] truncate">
                  {isNewlyRegistered
                    ? 'Hợp đồng mua bán điện & Hợp đồng điện tử'
                    : 'Xem & Xuất hợp đồng đã ký'}
                  {doc ? ` · ${doc.contractNumber}` : ''}
                </h3>
                {doc && (
                  <span className="inline-flex items-center gap-1 px-2 py-0.5 rounded-full text-[10.5px] font-semibold bg-emerald-500/15 text-emerald-500 border border-emerald-500/30">
                    <ShieldCheck className="w-3 h-3" />
                    Đã ký ngày {formatDateOnly(doc.signedDate)}
                  </span>
                )}
              </div>
              <p className="text-[11.5px] text-[var(--text-muted)] truncate">
                {doc
                  ? `${doc.customerCode} – ${doc.customerFullName} · Mã HĐĐT: ${doc.electronicContractCode}`
                  : 'Đang nạp thông tin hợp đồng...'}
              </p>
            </div>
          </div>

          <button
            type="button"
            onClick={onClose}
            className="w-8 h-8 rounded-lg flex items-center justify-center text-[var(--text-muted)] hover:text-[var(--text-primary)] hover:bg-[var(--bg-hover)] cursor-pointer shrink-0"
            title="Đóng"
          >
            <X className="w-4 h-4" />
          </button>
        </div>

        {/* Success banner when newly registered */}
        {isNewlyRegistered && doc && (
          <div className="px-5 py-2.5 bg-emerald-500/12 border-b border-emerald-500/30 flex flex-wrap items-center justify-between gap-2 text-[12.5px]">
            <div className="flex items-center gap-2 text-emerald-400 font-medium">
              <CheckCircle2 className="w-4 h-4 shrink-0" />
              <span>
                Đăng ký khách hàng &amp; lập Hợp đồng mua bán điện thành công! Số HĐ:{' '}
                <strong className="font-mono">{doc.contractNumber}</strong>
                {doc.linkedUsername ? (
                  <>
                    {' '}
                    · Tài khoản KH: <strong className="font-mono">@{doc.linkedUsername}</strong>
                  </>
                ) : null}
              </span>
            </div>
            <span className="text-[11.5px] font-mono text-emerald-300">
              {doc.electronicContractCode}
            </span>
          </div>
        )}

        {/* Export Action Toolbar */}
        <div className="px-5 py-2.5 border-b border-[var(--border)] bg-[var(--bg-surface)] flex flex-wrap items-center justify-between gap-2">
          <div className="flex flex-wrap items-center gap-1.5">
            <button
              type="button"
              disabled={!bundle || busyAction !== null}
              onClick={() => void handleExportWord('docx')}
              className="h-8 px-3 rounded-lg text-[12px] font-semibold bg-blue-600 hover:bg-blue-500 text-white inline-flex items-center gap-1.5 cursor-pointer disabled:opacity-45"
            >
              {busyAction === 'docx' ? (
                <Loader2 className="w-3.5 h-3.5 animate-spin" />
              ) : (
                <FileSpreadsheet className="w-3.5 h-3.5" />
              )}
              Xuất Word (.docx)
            </button>

            <button
              type="button"
              disabled={!bundle || busyAction !== null}
              onClick={() => void handleExportWord('doc')}
              className="h-8 px-2.5 rounded-lg text-[12px] font-medium bg-[var(--bg-elevated)] hover:bg-[var(--bg-hover)] text-[var(--text-primary)] border border-[var(--border)] inline-flex items-center gap-1.5 cursor-pointer disabled:opacity-45"
            >
              {busyAction === 'doc' ? (
                <Loader2 className="w-3.5 h-3.5 animate-spin" />
              ) : (
                <Download className="w-3.5 h-3.5" />
              )}
              Xuất .doc
            </button>

            <button
              type="button"
              disabled={!bundle || busyAction !== null}
              onClick={() => void handleExportPdf()}
              className="h-8 px-3 rounded-lg text-[12px] font-semibold bg-rose-600 hover:bg-rose-500 text-white inline-flex items-center gap-1.5 cursor-pointer disabled:opacity-45"
            >
              {busyAction === 'pdf' ? (
                <Loader2 className="w-3.5 h-3.5 animate-spin" />
              ) : (
                <FileText className="w-3.5 h-3.5" />
              )}
              Xuất PDF (.pdf)
            </button>

            <button
              type="button"
              disabled={!bundle || busyAction !== null}
              onClick={() => void handleExportElectronic('html')}
              className="h-8 px-3 rounded-lg text-[12px] font-semibold bg-emerald-600 hover:bg-emerald-500 text-white inline-flex items-center gap-1.5 cursor-pointer disabled:opacity-45"
            >
              {busyAction === 'e-html' ? (
                <Loader2 className="w-3.5 h-3.5 animate-spin" />
              ) : (
                <ShieldCheck className="w-3.5 h-3.5" />
              )}
              HĐ điện tử (.html)
            </button>

            <button
              type="button"
              disabled={!bundle || busyAction !== null}
              onClick={() => void handleExportElectronic('xml')}
              className="h-8 px-2.5 rounded-lg text-[12px] font-medium bg-[var(--bg-elevated)] hover:bg-[var(--bg-hover)] text-[var(--text-primary)] border border-[var(--border)] inline-flex items-center gap-1.5 cursor-pointer disabled:opacity-45"
            >
              {busyAction === 'e-xml' ? (
                <Loader2 className="w-3.5 h-3.5 animate-spin" />
              ) : (
                <FileCode2 className="w-3.5 h-3.5" />
              )}
              HĐĐT (.xml)
            </button>

            <button
              type="button"
              disabled={!bundle || busyAction !== null}
              onClick={() => void handleNativePrint()}
              className="h-8 px-2.5 rounded-lg text-[12px] font-medium bg-[var(--bg-elevated)] hover:bg-[var(--bg-hover)] text-[var(--text-secondary)] border border-[var(--border)] inline-flex items-center gap-1.5 cursor-pointer disabled:opacity-45"
            >
              <Printer className="w-3.5 h-3.5" />
              Xem &amp; In A4
            </button>
          </div>

          <div className="inline-flex p-0.5 rounded-lg bg-[var(--bg-elevated)] border border-[var(--border)] text-[11.5px]">
            <button
              type="button"
              onClick={() => setPreviewTab('electronic')}
              className={`px-2.5 h-6.5 rounded-md font-medium cursor-pointer transition-colors ${
                previewTab === 'electronic'
                  ? 'bg-[var(--accent)] text-white'
                  : 'text-[var(--text-secondary)] hover:text-[var(--text-primary)]'
              }`}
            >
              Bản thể hiện A4
            </button>
            <button
              type="button"
              onClick={() => setPreviewTab('xml')}
              className={`px-2.5 h-6.5 rounded-md font-medium cursor-pointer transition-colors ${
                previewTab === 'xml'
                  ? 'bg-[var(--accent)] text-white'
                  : 'text-[var(--text-secondary)] hover:text-[var(--text-primary)]'
              }`}
            >
              Chứng thực &amp; XML
            </button>
          </div>
        </div>

        {/* Last Exported File Banner */}
        {lastExported && (
          <div className="px-5 py-2 bg-[var(--accent-soft)] border-b border-[var(--border)] flex flex-wrap items-center justify-between gap-2 text-[12px]">
            <div className="truncate text-[var(--text-primary)]">
              Đã lưu tệp <strong>.{lastExported.format}</strong>:{' '}
              <span className="font-mono text-[11.5px]">{lastExported.filePath}</span>
            </div>
            <button
              type="button"
              onClick={() => void handleOpenExportedFile()}
              className="h-7 px-2.5 rounded-md bg-[var(--accent)] hover:bg-[var(--accent-hover)] text-white font-medium inline-flex items-center gap-1 cursor-pointer shrink-0"
            >
              <ExternalLink className="w-3 h-3" /> Mở tệp vừa xuất
            </button>
          </div>
        )}

        {/* Preview Body */}
        <div className="flex-1 min-h-0 bg-[var(--bg-base)] overflow-hidden flex flex-col">
          {loading ? (
            <div className="flex-1 flex items-center justify-center gap-2 text-[var(--text-muted)] text-[13px]">
              <Loader2 className="w-5 h-5 animate-spin" />
              Đang khởi tạo hợp đồng điện tử &amp; chữ ký số...
            </div>
          ) : error ? (
            <div className="flex-1 flex flex-col items-center justify-center gap-3 p-6 text-center">
              <div className="text-[13.5px] text-[var(--danger-text)] font-medium">{error}</div>
              <button
                type="button"
                onClick={() => void loadDocument()}
                className="h-8 px-3.5 rounded-lg text-[12.5px] bg-[var(--accent)] text-white cursor-pointer"
              >
                Thử lại
              </button>
            </div>
          ) : bundle && doc ? (
            previewTab === 'electronic' ? (
              <iframe
                title={`Hợp đồng điện tử ${doc.contractNumber}`}
                srcDoc={bundle.electronicHtml}
                className="w-full flex-1 border-0 bg-slate-200"
              />
            ) : (
              <div className="flex-1 overflow-auto p-5 space-y-4">
                <div className="p-4 rounded-xl bg-[var(--bg-surface)] border border-emerald-500/35 space-y-2 text-[12.5px]">
                  <div className="flex items-center justify-between gap-2">
                    <span className="font-semibold text-emerald-400 flex items-center gap-1.5">
                      <ShieldCheck className="w-4 h-4" /> Chứng thực Hợp đồng điện tử (SHA-256)
                    </span>
                    <span className="font-mono text-[11.5px] px-2 py-0.5 rounded bg-emerald-500/15 text-emerald-300">
                      HỢP LỆ
                    </span>
                  </div>
                  <div className="grid grid-cols-1 sm:grid-cols-2 gap-2 text-[12px] text-[var(--text-secondary)]">
                    <div>
                      Mã HĐ điện tử:{' '}
                      <strong className="font-mono text-[var(--text-primary)]">
                        {doc.electronicContractCode}
                      </strong>
                    </div>
                    <div>
                      Ngày ký hợp đồng:{' '}
                      <strong className="text-[var(--text-primary)]">
                        {formatDateOnly(doc.signedDate)}
                      </strong>
                    </div>
                    <div className="sm:col-span-2 break-all">
                      Mã băm chữ ký số:{' '}
                      <code className="font-mono text-[11.5px] text-[var(--accent-text)]">
                        {doc.digitalSignatureHash}
                      </code>
                    </div>
                    <div>
                      Thời điểm xác thực:{' '}
                      <strong className="text-[var(--text-primary)]">
                        {formatDateTime(doc.signedAtUtc)}
                      </strong>
                    </div>
                    <div>
                      Hotline CSKH:{' '}
                      <strong className="text-[var(--text-primary)]">{doc.hotline}</strong>
                    </div>
                  </div>
                </div>

                <div className="rounded-xl bg-[var(--bg-surface)] border border-[var(--border)] overflow-hidden">
                  <div className="px-4 py-2.5 border-b border-[var(--border)] bg-[var(--bg-elevated)] flex items-center justify-between">
                    <span className="text-[12px] font-semibold text-[var(--text-primary)]">
                      Cấu trúc dữ liệu XML Hợp đồng điện tử (&lt;HopDongDienTu&gt;)
                    </span>
                    <button
                      type="button"
                      onClick={() => void handleCopyXml()}
                      className="h-7 px-2.5 rounded-md text-[11.5px] font-medium bg-[var(--bg-surface)] hover:bg-[var(--bg-hover)] border border-[var(--border)] inline-flex items-center gap-1 cursor-pointer"
                    >
                      <Copy className="w-3 h-3" /> Sao chép XML
                    </button>
                  </div>
                  <pre className="p-4 text-[11.5px] font-mono text-[var(--text-secondary)] overflow-auto max-h-[42vh] whitespace-pre-wrap">
                    {bundle.electronicXml}
                  </pre>
                </div>
              </div>
            )
          ) : null}
        </div>
      </div>
    </div>
  );
};
