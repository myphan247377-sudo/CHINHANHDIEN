import React, { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import {
  Search,
  RefreshCw,
  FileCheck2,
  Banknote,
  Printer,
  CheckCircle2,
  Clock,
  FileText,
  Loader2,
  Layers,
  X,
  QrCode,
  Copy,
  Check,
  CreditCard,
  ShieldCheck,
  AlertTriangle,
  Download,
  ExternalLink,
  History,
} from 'lucide-react';
import { invoke } from '../lib/bridge';
import {
  formatDateOnly,
  formatDateTime,
  formatNumber,
  formatPeriod,
  formatVatPercent,
  formatVnd,
} from '../lib/format';
import {
  BatchIssueResultDto,
  ContractExportResultDto,
  CreateVietQrResponse,
  InvoiceDetailDto,
  InvoiceFocusNav,
  InvoiceListFilter,
  InvoiceListItemDto,
  InvoicePreviewDto,
  PaidInvoiceHistoryItemDto,
  PaymentMethod,
  PaymentResultDto,
  SePayVerifyResultDto,
  ToastItem,
  UserDto,
  UserRole,
} from '../lib/types';
import { PeriodPicker } from '../components/PeriodPicker';
import { ConfirmModal } from '../components/ConfirmModal';
import { ContractExportModal } from '../components/ContractExportModal';

interface InvoicesViewProps {
  userRole: UserRole;
  currentUser?: UserDto | null;
  focusNav: InvoiceFocusNav | null;
  onClearFocusNav: () => void;
  onToast: (toast: Omit<ToastItem, 'id'>) => void;
}

const FILTERS: { key: InvoiceListFilter; label: string }[] = [
  { key: 'All', label: 'Tất cả' },
  { key: 'DraftOnly', label: 'Chờ phát hành' },
  { key: 'UnpaidOnly', label: 'Chưa thu' },
  { key: 'PaidOnly', label: 'Đã thu' },
];

const PAYMENT_METHODS: { key: PaymentMethod; label: string }[] = [
  { key: 'Cash', label: 'Tiền mặt tại quầy' },
  { key: 'BankTransfer', label: 'Chuyển khoản VietQR' },
  { key: 'EWallet', label: 'Ví điện tử' },
  { key: 'AutoDebit', label: 'Trích nợ tự động' },
];

function formatPaymentMethodText(method: PaymentMethod | null | undefined): string {
  switch (method) {
    case 'BankTransfer':
      return 'Chuyển khoản VietQR';
    case 'EWallet':
      return 'Ví điện tử';
    case 'AutoDebit':
      return 'Trích nợ tự động';
    default:
      return 'Tiền mặt';
  }
}

export const InvoicesView: React.FC<InvoicesViewProps> = ({
  userRole,
  currentUser,
  focusNav,
  onClearFocusNav,
  onToast,
}) => {
  const canIssueRole = userRole === 'Admin' || userRole === 'BillingClerk';
  const canCollectRole = userRole === 'Admin' || userRole === 'Cashier';

  const [year, setYear] = useState(focusNav?.year ?? 2026);
  const [month, setMonth] = useState(focusNav?.month ?? 11);
  const [filter, setFilter] = useState<InvoiceListFilter>('All');
  const [searchText, setSearchText] = useState('');

  const [items, setItems] = useState<InvoiceListItemDto[]>([]);
  const [selectedReadingId, setSelectedReadingId] = useState<number | null>(
    focusNav?.readingId ?? null,
  );
  const [previewDoc, setPreviewDoc] = useState<InvoicePreviewDto | null>(null);
  const [issuedDoc, setIssuedDoc] = useState<InvoiceDetailDto | null>(null);
  const [docError, setDocError] = useState<string | null>(null);

  const [loadingList, setLoadingList] = useState(false);
  const [loadingDoc, setLoadingDoc] = useState(false);
  const [actionBusy, setActionBusy] = useState(false);
  const [confirmMode, setConfirmMode] = useState<'issue' | 'pay' | 'issueAll' | null>(null);
  const [paymentMethod, setPaymentMethod] = useState<PaymentMethod>('Cash');
  const [paymentNote, setPaymentNote] = useState('');
  const [vietQrModalOpen, setVietQrModalOpen] = useState(false);
  const [vietQrLoading, setVietQrLoading] = useState(false);
  const [vietQrData, setVietQrData] = useState<CreateVietQrResponse | null>(null);
  const [vietQrImgError, setVietQrImgError] = useState(false);
  const [copiedField, setCopiedField] = useState<string | null>(null);
  const [sePayStatus, setSePayStatus] = useState<SePayVerifyResultDto | null>(null);
  const [sePayChecking, setSePayChecking] = useState(false);
  const [lastCheckedAt, setLastCheckedAt] = useState<string | null>(null);
  const [myContractOpen, setMyContractOpen] = useState(false);
  const [viewTab, setViewTab] = useState<'period' | 'history'>('period');
  const [paidHistory, setPaidHistory] = useState<PaidInvoiceHistoryItemDto[]>([]);
  const [loadingHistory, setLoadingHistory] = useState(false);
  const [historySearch, setHistorySearch] = useState('');
  const [exportingReceiptId, setExportingReceiptId] = useState<number | null>(null);
  const [paymentSuccessModal, setPaymentSuccessModal] = useState<{
    invoiceId: number;
    invoiceNumber: string;
    periodYear: number;
    periodMonth: number;
    customerCode: string;
    customerName: string;
    amountVnd: number;
    paidAt: string;
    paymentMethod: PaymentMethod;
    bankReferenceCode?: string | null;
    note?: string | null;
    exportedPdfPath?: string | null;
  } | null>(null);
  const sePayBusyRef = useRef(false);

  const historySummary = useMemo(() => {
    let totalKwh = 0;
    let totalPaidVnd = 0;
    for (const row of paidHistory) {
      totalKwh += row.consumptionKwh;
      totalPaidVnd += row.paidAmountVnd;
    }
    return {
      count: paidHistory.length,
      totalKwh,
      totalPaidVnd,
    };
  }, [paidHistory]);

  const selectedItem = useMemo(
    () => items.find((x) => x.readingId === selectedReadingId) ?? null,
    [items, selectedReadingId],
  );

  const draftCount = useMemo(
    () => items.filter((x) => x.invoiceId === null).length,
    [items],
  );

  const loadDocument = useCallback(async (item: InvoiceListItemDto | null) => {
    setPreviewDoc(null);
    setIssuedDoc(null);
    setDocError(null);
    if (!item) return;

    setLoadingDoc(true);
    try {
      if (item.invoiceId !== null) {
        const detail = await invoke<InvoiceDetailDto | null>('invoices.detail', {
          invoiceId: item.invoiceId,
        });
        setIssuedDoc(detail);
      } else {
        const preview = await invoke<InvoicePreviewDto>('invoices.preview', {
          readingId: item.readingId,
        });
        setPreviewDoc(preview);
      }
    } catch (err) {
      setDocError(err instanceof Error ? err.message : String(err));
    } finally {
      setLoadingDoc(false);
    }
  }, []);

  const loadList = useCallback(
    async (
      targetYear: number,
      targetMonth: number,
      targetFilter: InvoiceListFilter,
      keepReadingId?: number | null,
    ) => {
      setLoadingList(true);
      try {
        const list = await invoke<InvoiceListItemDto[]>('invoices.list', {
          year: targetYear,
          month: targetMonth,
          searchText,
          filter: targetFilter,
        });
        setItems(list);
        const targetId =
          keepReadingId !== undefined ? keepReadingId : selectedReadingId;
        const found =
          (targetId ? list.find((i) => i.readingId === targetId) : null) ??
          list[0] ??
          null;
        setSelectedReadingId(found?.readingId ?? null);
        await loadDocument(found);
      } catch (err) {
        onToast({
          kind: 'error',
          title: 'Lỗi tải danh sách hóa đơn',
          message: err instanceof Error ? err.message : String(err),
        });
      } finally {
        setLoadingList(false);
      }
    },
    [searchText, selectedReadingId, loadDocument, onToast],
  );

  const loadPaidHistory = useCallback(
    async (overrideSearch?: string) => {
      setLoadingHistory(true);
      try {
        const rows = await invoke<PaidInvoiceHistoryItemDto[]>('invoices.paidHistory', {
          searchText: overrideSearch !== undefined ? overrideSearch : historySearch,
        });
        setPaidHistory(rows);
      } catch (err) {
        onToast({
          kind: 'error',
          title: 'Lỗi tải lịch sử thanh toán',
          message: err instanceof Error ? err.message : String(err),
        });
      } finally {
        setLoadingHistory(false);
      }
    },
    [historySearch, onToast],
  );

  useEffect(() => {
    if (focusNav) {
      setViewTab('period');
      setYear(focusNav.year);
      setMonth(focusNav.month);
      setFilter('All');
      void loadList(focusNav.year, focusNav.month, 'All', focusNav.readingId);
      onClearFocusNav();
      return;
    }
    void loadList(year, month, filter, undefined);
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [focusNav, year, month, filter]);

  useEffect(() => {
    if (userRole === 'Customer' || viewTab === 'history') {
      void loadPaidHistory();
    }
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [userRole, viewTab]);

  const handleExportPaymentReceiptPdf = async (invoiceId: number, invoiceNumber?: string) => {
    if (exportingReceiptId !== null) return;
    setExportingReceiptId(invoiceId);
    try {
      const res = await invoke<ContractExportResultDto>('payments.exportReceiptPdf', {
        invoiceId,
      });
      if (res.cancelled) return;
      if (res.saved && res.filePath) {
        setPaymentSuccessModal((prev) =>
          prev && prev.invoiceId === invoiceId
            ? { ...prev, exportedPdfPath: res.filePath ?? null }
            : prev,
        );
        onToast({
          kind: 'success',
          title: `Đã xuất xác nhận thanh toán PDF${invoiceNumber ? ` (${invoiceNumber})` : ''}`,
          message: res.filePath,
        });
      } else if (res.fallbackPreviewOpened && res.message) {
        onToast({
          kind: 'info',
          title: 'Đã mở bản xem trước để lưu PDF',
          message: res.message,
        });
      }
    } catch (err) {
      onToast({
        kind: 'error',
        title: 'Lỗi xuất xác nhận thanh toán PDF',
        message: err instanceof Error ? err.message : String(err),
      });
    } finally {
      setExportingReceiptId(null);
    }
  };

  const handleOpenExportedPdf = async (filePath: string) => {
    try {
      await invoke('contracts.openExportedFile', { filePath });
    } catch (err) {
      onToast({
        kind: 'error',
        title: 'Không mở được tệp PDF',
        message: err instanceof Error ? err.message : String(err),
      });
    }
  };

  const handleSelectRow = (row: InvoiceListItemDto) => {
    setSelectedReadingId(row.readingId);
    void loadDocument(row);
  };

  const handleIssue = async () => {
    if (!canIssueRole || !selectedItem || selectedItem.invoiceId !== null || actionBusy) return;
    setActionBusy(true);
    try {
      const issued = await invoke<InvoiceDetailDto>('invoices.issue', {
        readingId: selectedItem.readingId,
      });
      setConfirmMode(null);
      onToast({
        kind: 'success',
        message: `Đã phát hành thành công hóa đơn ${issued.invoiceNumber} (${formatVnd(issued.totalVnd)}).`,
      });
      await loadList(year, month, filter, selectedItem.readingId);
    } catch (err) {
      onToast({
        kind: 'error',
        title: 'Không thể phát hành hóa đơn',
        message: err instanceof Error ? err.message : String(err),
      });
    } finally {
      setActionBusy(false);
    }
  };

  const handleCollectPayment = async () => {
    if (!canCollectRole || !selectedItem?.invoiceId || selectedItem.isPaid || actionBusy) return;
    setActionBusy(true);
    try {
      const payment = await invoke<PaymentResultDto>('payments.recordFull', {
        invoiceId: selectedItem.invoiceId,
        paymentMethod,
        note: paymentNote.trim(),
      });
      setConfirmMode(null);
      setPaymentNote('');
      onToast({
        kind: 'success',
        message: `Đã thu đủ ${formatVnd(payment.amountVnd)} cho phiếu ${payment.invoiceNumber}.`,
      });
      await loadList(year, month, filter, selectedItem.readingId);
    } catch (err) {
      onToast({
        kind: 'error',
        title: 'Lỗi thu tiền',
        message: err instanceof Error ? err.message : String(err),
      });
    } finally {
      setActionBusy(false);
    }
  };

  const handlePrintNative = async () => {
    if (!issuedDoc) return;
    try {
      await invoke('invoices.printNative', { invoiceId: issuedDoc.invoiceId });
    } catch (err) {
      onToast({
        kind: 'error',
        title: 'Không thể mở cửa sổ in A4',
        message: err instanceof Error ? err.message : String(err),
      });
    }
  };

  const canPayOnlineVietQr = Boolean(
    issuedDoc &&
      !issuedDoc.isPaid &&
      issuedDoc.invoiceStatus !== 'Draft' &&
      issuedDoc.invoiceStatus !== 'Adjusted' &&
      (userRole === 'Customer' || userRole === 'Admin' || userRole === 'Cashier'),
  );

  const handleOpenVietQr = async () => {
    if (!issuedDoc || vietQrLoading) return;
    setVietQrLoading(true);
    setVietQrImgError(false);
    setCopiedField(null);
    setSePayStatus(null);
    setLastCheckedAt(null);
    try {
      const qr = await invoke<CreateVietQrResponse>('payments.createQr', {
        invoiceId: issuedDoc.invoiceId,
      });
      setVietQrData(qr);
      setVietQrModalOpen(true);
    } catch (err) {
      onToast({
        kind: 'error',
        title: 'Không tạo được mã VietQR',
        message: err instanceof Error ? err.message : String(err),
      });
    } finally {
      setVietQrLoading(false);
    }
  };

  const verifySePayOnce = useCallback(
    async (manualTrigger: boolean) => {
      if (!vietQrData || sePayBusyRef.current) return;
      sePayBusyRef.current = true;
      setSePayChecking(true);
      try {
        const res = await invoke<SePayVerifyResultDto>('payments.verifySePay', {
          invoiceId: vietQrData.invoiceId,
        });
        setSePayStatus(res);
        setLastCheckedAt(new Date().toLocaleTimeString('vi-VN'));

        if (res.paid) {
          const targetInvoiceId = vietQrData.invoiceId;
          const fallbackInvoiceNumber = vietQrData.invoiceNumber;
          const fallbackAmount = vietQrData.amountVnd;
          const fallbackCustomerCode = vietQrData.customerCode;
          const fallbackBankRef = res.bankReferenceCode ?? vietQrData.bankReferenceCode;

          setVietQrModalOpen(false);
          setVietQrData(null);

          let detail: InvoiceDetailDto | null = null;
          try {
            detail = await invoke<InvoiceDetailDto | null>('invoices.detail', {
              invoiceId: targetInvoiceId,
            });
          } catch {
            detail = null;
          }

          setPaymentSuccessModal({
            invoiceId: targetInvoiceId,
            invoiceNumber: detail?.invoiceNumber ?? fallbackInvoiceNumber,
            periodYear: detail?.periodYear ?? year,
            periodMonth: detail?.periodMonth ?? month,
            customerCode: detail?.customerCodeSnapshot ?? fallbackCustomerCode,
            customerName: detail?.customerNameSnapshot ?? issuedDoc?.customerNameSnapshot ?? '',
            amountVnd: detail?.paidAmountVnd ?? detail?.totalVnd ?? fallbackAmount,
            paidAt: detail?.paidAt ?? new Date().toISOString(),
            paymentMethod: detail?.paymentMethod ?? 'BankTransfer',
            bankReferenceCode: detail?.bankReferenceCode ?? fallbackBankRef,
            note: detail?.paymentNote ?? res.message,
            exportedPdfPath: null,
          });

          await Promise.all([
            loadList(year, month, filter, selectedItem?.readingId ?? null),
            loadPaidHistory(),
          ]);
        } else if (manualTrigger) {
          onToast({
            kind: res.status === 'UNDERPAID' || res.status === 'SEPAY_ERROR' || res.status === 'NOT_CONFIGURED' ? 'error' : 'info',
            title: res.status === 'UNDERPAID' ? 'Số tiền chuyển khoản chưa đủ' : 'Chưa ghi nhận chuyển khoản khớp',
            message: res.message,
          });
        }
      } catch (err) {
        const msg = err instanceof Error ? err.message : String(err);
        if (manualTrigger) {
          onToast({
            kind: 'error',
            title: 'Lỗi kiểm tra giao dịch SePay',
            message: msg,
          });
        }
      } finally {
        sePayBusyRef.current = false;
        setSePayChecking(false);
      }
    },
    [
      vietQrData,
      year,
      month,
      filter,
      selectedItem?.readingId,
      issuedDoc?.customerNameSnapshot,
      loadList,
      loadPaidHistory,
      onToast,
    ],
  );

  useEffect(() => {
    if (!vietQrModalOpen || !vietQrData) {
      return;
    }

    const timer = window.setInterval(() => {
      void verifySePayOnce(false);
    }, 5000);

    return () => {
      window.clearInterval(timer);
    };
  }, [vietQrModalOpen, vietQrData, verifySePayOnce]);

  const handleCopyText = async (fieldKey: string, value: string) => {
    try {
      await navigator.clipboard.writeText(value);
      setCopiedField(fieldKey);
      window.setTimeout(() => {
        setCopiedField((cur) => (cur === fieldKey ? null : cur));
      }, 1800);
    } catch {
      // Bỏ qua nếu môi trường WebView từ chối clipboard.
    }
  };

  const handleIssueAllDrafts = async () => {
    if (!canIssueRole || actionBusy) return;
    setActionBusy(true);
    try {
      const res = await invoke<BatchIssueResultDto>('invoices.issueAllDrafts', {
        year,
        month,
      });
      setConfirmMode(null);
      if (res.issuedCount > 0) {
        onToast({
          kind: 'success',
          title: `Phát hành hàng loạt kỳ ${formatPeriod(year, month)}`,
          message: `Đã phát hành ${res.issuedCount} hóa đơn (tổng ${formatVnd(res.totalIssuedVnd)}).${res.failedCount > 0 ? ` Có ${res.failedCount} bản nháp chưa đủ điều kiện.` : ''}`,
        });
      } else {
        onToast({
          kind: 'error',
          title: 'Không phát hành được bản nháp nào',
          message: res.errors[0] || `Không có bản nháp hợp lệ trong kỳ ${formatPeriod(year, month)}.`,
        });
      }
      await loadList(year, month, filter, selectedReadingId);
    } catch (err) {
      onToast({
        kind: 'error',
        title: 'Lỗi phát hành hàng loạt',
        message: err instanceof Error ? err.message : String(err),
      });
    } finally {
      setActionBusy(false);
    }
  };

  const activeTotalText = issuedDoc
    ? formatVnd(issuedDoc.totalVnd)
    : previewDoc
      ? formatVnd(previewDoc.calculation.totalVnd)
      : '0 đ';

  const activeCarryover = issuedDoc
    ? issuedDoc.carryoverKwh
    : previewDoc?.carryoverKwh ?? 0;

  const activeCustomerType = issuedDoc
    ? issuedDoc.customerTypeSnapshot
    : previewDoc?.customerType ?? 'Household';

  return (
    <div className="h-full flex flex-col gap-3.5 animate-fade-in">
      {/* Header */}
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div>
          <h1 className="text-[17px] font-semibold tracking-tight text-[var(--text-primary)]">
            {userRole === 'Customer' ? 'Hóa đơn tiền điện của tôi' : '4. Hóa đơn & thu tiền'}
          </h1>
          <p className="text-[12px] text-[var(--text-muted)]">
            {userRole === 'Customer' && currentUser?.customerCode
              ? `Hộ đang gắn: ${currentUser.customerCode} – ${currentUser.customerName} (chỉ hiển thị hóa đơn thuộc hộ của bạn).`
              : 'Xem trước bảng tính bậc thang, phát hành hóa đơn snapshot bất biến, thu tiền đa hình thức và in phiếu A4.'}
          </p>
        </div>

        <div className="flex flex-wrap items-center gap-2">
          <div className="inline-flex p-0.5 rounded-lg bg-[var(--bg-surface)] border border-[var(--border)]">
            <button
              type="button"
              onClick={() => setViewTab('period')}
              className={`px-3 h-7 rounded-md text-[12px] font-medium inline-flex items-center gap-1.5 cursor-pointer transition-colors ${
                viewTab === 'period'
                  ? 'bg-[var(--accent)] text-white'
                  : 'text-[var(--text-secondary)] hover:text-[var(--text-primary)]'
              }`}
            >
              <FileText className="w-3.5 h-3.5" />
              Hóa đơn theo kỳ
            </button>
            <button
              type="button"
              onClick={() => setViewTab('history')}
              className={`px-3 h-7 rounded-md text-[12px] font-medium inline-flex items-center gap-1.5 cursor-pointer transition-colors ${
                viewTab === 'history'
                  ? 'bg-[var(--accent)] text-white'
                  : 'text-[var(--text-secondary)] hover:text-[var(--text-primary)]'
              }`}
            >
              <History className="w-3.5 h-3.5" />
              Lịch sử đã thanh toán
              {paidHistory.length > 0 && (
                <span
                  className={`px-1.5 py-0.2 rounded-full text-[10.5px] font-mono ${
                    viewTab === 'history'
                      ? 'bg-white/20 text-white'
                      : 'bg-[var(--bg-elevated)] text-[var(--text-primary)]'
                  }`}
                >
                  {paidHistory.length}
                </span>
              )}
            </button>
          </div>
          {userRole === 'Customer' && currentUser?.customerId && (
            <button
              type="button"
              onClick={() => setMyContractOpen(true)}
              className="h-8 px-3 rounded-lg text-[12.5px] font-semibold flex items-center gap-1.5 bg-emerald-600 hover:bg-emerald-500 text-white cursor-pointer"
            >
              <FileText className="w-3.5 h-3.5" />
              Hợp đồng của tôi
            </button>
          )}
          {viewTab === 'period' && (
            <PeriodPicker
              year={year}
              month={month}
              onChange={(y, m) => {
                setYear(y);
                setMonth(m);
              }}
            />
          )}
          {viewTab === 'period' && canIssueRole && draftCount > 0 && (
            <button
              type="button"
              disabled={actionBusy || loadingList}
              onClick={() => setConfirmMode('issueAll')}
              className="h-8 px-3 rounded-lg text-[12.5px] font-semibold flex items-center gap-1.5 bg-[var(--accent)] hover:bg-[var(--accent-hover)] text-white cursor-pointer disabled:opacity-50"
            >
              <Layers className="w-3.5 h-3.5" />
              Phát hành tất cả nháp ({draftCount})
            </button>
          )}
          <button
            type="button"
            disabled={viewTab === 'history' ? loadingHistory : loadingList}
            onClick={() =>
              viewTab === 'history'
                ? void loadPaidHistory()
                : void loadList(year, month, filter, selectedReadingId)
            }
            className="h-8 px-3 rounded-lg text-[12.5px] font-medium flex items-center gap-1.5 bg-[var(--bg-surface)] hover:bg-[var(--bg-hover)] text-[var(--text-secondary)] border border-[var(--border)] cursor-pointer disabled:opacity-50"
          >
            <RefreshCw
              className={`w-3.5 h-3.5 ${
                (viewTab === 'history' ? loadingHistory : loadingList) ? 'animate-spin' : ''
              }`}
            />
            Tải lại
          </button>
        </div>
      </div>

      {viewTab === 'history' ? (
        <div className="flex-1 min-h-0 flex flex-col gap-3.5">
          <div className="grid grid-cols-1 sm:grid-cols-3 gap-3">
            <div className="cosmic-panel rounded-xl bg-[var(--bg-surface)] border border-[var(--border)] p-3.5">
              <div className="text-[11px] uppercase tracking-wider text-[var(--text-muted)]">
                Số đơn đã thanh toán
              </div>
              <div className="mt-1 text-[20px] font-mono font-bold text-[var(--text-primary)]">
                {historySummary.count} hóa đơn
              </div>
            </div>
            <div className="cosmic-panel rounded-xl bg-[var(--bg-surface)] border border-[var(--border)] p-3.5">
              <div className="text-[11px] uppercase tracking-wider text-[var(--text-muted)]">
                Tổng sản lượng đã thanh toán
              </div>
              <div className="mt-1 text-[20px] font-mono font-bold text-[var(--accent-text)]">
                {formatNumber(historySummary.totalKwh)} kWh
              </div>
            </div>
            <div className="cosmic-panel rounded-xl bg-[var(--bg-surface)] border border-[var(--border)] p-3.5">
              <div className="text-[11px] uppercase tracking-wider text-[var(--text-muted)]">
                Tổng số tiền đã thanh toán
              </div>
              <div className="mt-1 text-[20px] font-mono font-bold text-[var(--success-text)]">
                {formatVnd(historySummary.totalPaidVnd)}
              </div>
            </div>
          </div>

          <div className="flex flex-wrap items-center gap-2.5">
            <form
              onSubmit={(e) => {
                e.preventDefault();
                void loadPaidHistory(historySearch);
              }}
              className="relative flex-1 min-w-[220px] max-w-[360px]"
            >
              <Search className="w-3.5 h-3.5 text-[var(--text-muted)] absolute left-3 top-1/2 -translate-y-1/2 pointer-events-none" />
              <input
                type="text"
                value={historySearch}
                onChange={(e) => setHistorySearch(e.target.value)}
                placeholder="Tìm số HĐ, kỳ (MM/yyyy), mã giao dịch..."
                className="w-full h-8 pl-8.5 pr-3 rounded-lg bg-[var(--bg-surface)] border border-[var(--border)] focus:border-[var(--accent)] text-[12.5px] text-[var(--text-primary)] placeholder:text-[var(--text-muted)] outline-none"
              />
            </form>
            <button
              type="button"
              onClick={() => void loadPaidHistory(historySearch)}
              className="h-8 px-3 rounded-lg text-[12.5px] font-medium bg-[var(--bg-elevated)] hover:bg-[var(--bg-hover)] text-[var(--text-primary)] border border-[var(--border)] cursor-pointer"
            >
              Tìm kiếm
            </button>
          </div>

          <div className="cosmic-panel flex-1 min-h-0 rounded-xl bg-[var(--bg-surface)] border border-[var(--border)] overflow-hidden flex flex-col">
            <div className="flex-1 overflow-auto">
              {paidHistory.length === 0 ? (
                <div className="py-16 px-4 text-center text-[13px] text-[var(--text-muted)]">
                  {loadingHistory
                    ? 'Đang tải lịch sử các đơn đã thanh toán...'
                    : 'Chưa ghi nhận hóa đơn nào đã thanh toán.'}
                </div>
              ) : (
                <table className="w-full border-collapse text-left text-[12.5px]">
                  <thead className="sticky top-0 bg-[var(--bg-elevated)] border-b border-[var(--border)] text-[11px] uppercase tracking-wider text-[var(--text-muted)]">
                    <tr>
                      <th className="py-2.5 px-3">Kỳ cước</th>
                      <th className="py-2.5 px-3">Số hóa đơn</th>
                      {userRole !== 'Customer' && <th className="py-2.5 px-3">Khách hàng</th>}
                      <th className="py-2.5 px-3">Công tơ / Sản lượng</th>
                      <th className="py-2.5 px-3 text-right">Đã thanh toán</th>
                      <th className="py-2.5 px-3">Hình thức &amp; Mã GD</th>
                      <th className="py-2.5 px-3">Thời gian thu</th>
                      <th className="py-2.5 px-3 text-right">Xác nhận PDF</th>
                    </tr>
                  </thead>
                  <tbody className="divide-y divide-[var(--border)]">
                    {paidHistory.map((row) => (
                      <tr key={row.invoiceId} className="hover:bg-[var(--bg-hover)]/60">
                        <td className="py-2.5 px-3 font-mono font-medium text-[var(--text-primary)]">
                          {formatPeriod(row.periodYear, row.periodMonth)}
                        </td>
                        <td className="py-2.5 px-3 font-mono font-semibold text-[var(--accent-text)]">
                          {row.invoiceNumber}
                        </td>
                        {userRole !== 'Customer' && (
                          <td className="py-2.5 px-3">
                            <span className="font-mono text-[11px] text-[var(--text-muted)] mr-1">
                              {row.customerCode}
                            </span>
                            {row.customerName}
                          </td>
                        )}
                        <td className="py-2.5 px-3 font-mono text-[12px]">
                          {row.meterSerialNumber} · {formatNumber(row.consumptionKwh)} kWh
                        </td>
                        <td className="py-2.5 px-3 text-right font-mono font-bold text-[var(--success-text)]">
                          {formatVnd(row.paidAmountVnd)}
                        </td>
                        <td className="py-2.5 px-3 text-[12px]">
                          <div className="font-medium text-[var(--text-primary)]">
                            {formatPaymentMethodText(row.paymentMethod)}
                          </div>
                          {row.bankReferenceCode && (
                            <div className="font-mono text-[11px] text-[var(--text-muted)]">
                              {row.bankReferenceCode}
                            </div>
                          )}
                        </td>
                        <td className="py-2.5 px-3 font-mono text-[11.5px] text-[var(--text-secondary)]">
                          {formatDateTime(row.paidAt)}
                        </td>
                        <td className="py-2.5 px-3 text-right">
                          <div className="inline-flex items-center justify-end gap-1.5">
                            <button
                              type="button"
                              disabled={exportingReceiptId !== null}
                              onClick={() =>
                                void handleExportPaymentReceiptPdf(row.invoiceId, row.invoiceNumber)
                              }
                              className="h-7 px-2.5 rounded-md text-[11.5px] font-semibold bg-rose-600 hover:bg-rose-500 text-white inline-flex items-center gap-1 cursor-pointer disabled:opacity-50"
                            >
                              {exportingReceiptId === row.invoiceId ? (
                                <Loader2 className="w-3 h-3 animate-spin" />
                              ) : (
                                <Download className="w-3 h-3" />
                              )}
                              Xuất xác nhận PDF
                            </button>
                            <button
                              type="button"
                              onClick={() => void invoke('invoices.printNative', { invoiceId: row.invoiceId })}
                              title="Xem phiếu hóa đơn A4"
                              className="h-7 px-2 rounded-md text-[11.5px] font-medium bg-[var(--bg-elevated)] hover:bg-[var(--bg-hover)] text-[var(--text-primary)] border border-[var(--border)] inline-flex items-center gap-1 cursor-pointer"
                            >
                              <Printer className="w-3 h-3" />
                            </button>
                          </div>
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              )}
            </div>
          </div>
        </div>
      ) : (
        <>

      {/* Filter & Search Bar */}
      <div className="flex flex-wrap items-center gap-2.5">
        <div className="inline-flex p-0.5 rounded-lg bg-[var(--bg-surface)] border border-[var(--border)]">
          {FILTERS.filter((f) => userRole !== 'Customer' || f.key !== 'DraftOnly').map((f) => (
            <button
              key={f.key}
              type="button"
              onClick={() => setFilter(f.key)}
              className={`px-3 h-7 rounded-md text-[12px] font-medium transition-colors cursor-pointer ${
                filter === f.key
                  ? 'bg-[var(--accent)] text-white'
                  : 'text-[var(--text-secondary)] hover:text-[var(--text-primary)]'
              }`}
            >
              {f.label}
            </button>
          ))}
        </div>

        <form
          onSubmit={(e) => {
            e.preventDefault();
            void loadList(year, month, filter, selectedReadingId);
          }}
          className="relative flex-1 min-w-[200px] max-w-[320px]"
        >
          <Search className="w-3.5 h-3.5 text-[var(--text-muted)] absolute left-3 top-1/2 -translate-y-1/2 pointer-events-none" />
          <input
            type="text"
            value={searchText}
            onChange={(e) => setSearchText(e.target.value)}
            placeholder="Tìm số phiếu, mã hộ, tên..."
            className="w-full h-8 pl-8.5 pr-3 rounded-lg bg-[var(--bg-surface)] border border-[var(--border)] focus:border-[var(--accent)] text-[12.5px] text-[var(--text-primary)] placeholder:text-[var(--text-muted)] outline-none"
          />
        </form>
      </div>

      {/* Split Workspace */}
      <div className="flex-1 min-h-0 grid grid-cols-1 lg:grid-cols-12 gap-3.5">
        {/* Left List */}
        <div className="cosmic-panel lg:col-span-5 flex flex-col min-h-0 rounded-xl bg-[var(--bg-surface)] border border-[var(--border)] overflow-hidden">
          <div className="overflow-y-auto flex-1 divide-y divide-[var(--border)]">
            {items.length === 0 ? (
              <div className="py-16 px-4 text-center text-[12.5px] text-[var(--text-muted)]">
                {loadingList
                  ? 'Đang tải danh sách...'
                  : userRole === 'Customer'
                    ? `Chưa có hóa đơn tiền điện nào thuộc hộ của bạn ở kỳ ${formatPeriod(year, month)}.`
                    : `Chưa có bản ghi chỉ số nào ở kỳ ${formatPeriod(year, month)}. Hãy ghi chỉ số ở mục 2 trước.`}
              </div>
            ) : (
              items.map((row) => {
                const selected = row.readingId === selectedReadingId;
                return (
                  <button
                    key={row.readingId}
                    type="button"
                    onClick={() => handleSelectRow(row)}
                    className={`w-full text-left p-3.5 transition-colors cursor-pointer ${
                      selected ? 'bg-[var(--accent-soft)]' : 'hover:bg-[var(--bg-hover)]'
                    }`}
                  >
                    <div className="flex items-center justify-between gap-2">
                      <div className="flex items-center gap-2 min-w-0">
                        <span className="font-mono text-[12px] font-bold text-[var(--accent-text)]">
                          {row.customerCode}
                        </span>
                        <span className="text-[13px] font-medium text-[var(--text-primary)] truncate">
                          {row.customerName}
                        </span>
                        {row.customerType === 'Business' && (
                          <span className="text-[10px] px-1.5 py-0.5 rounded bg-amber-500/15 text-amber-400 shrink-0">
                            KD
                          </span>
                        )}
                      </div>
                      {row.invoiceId === null ? (
                        <span className="shrink-0 px-2 py-0.5 rounded-full text-[11px] font-medium bg-[var(--warning-soft)] text-[var(--warning-text)]">
                          Chờ phát hành
                        </span>
                      ) : row.isPaid ? (
                        <span className="shrink-0 px-2 py-0.5 rounded-full text-[11px] font-medium bg-[var(--success-soft)] text-[var(--success-text)]">
                          Đã thu
                        </span>
                      ) : (
                        <span className="shrink-0 px-2 py-0.5 rounded-full text-[11px] font-medium bg-[var(--danger-soft)] text-[var(--danger-text)]">
                          Chưa thu
                        </span>
                      )}
                    </div>

                    <div className="mt-1.5 flex items-center justify-between text-[12px] text-[var(--text-muted)] tabular-nums">
                      <span className="font-mono">
                        {row.invoiceNumber ?? 'Bản nháp chỉ số'} · {formatNumber(row.consumptionKwh)} kWh
                      </span>
                      <span className="font-mono font-semibold text-[var(--text-primary)]">
                        {row.totalVnd !== null ? formatVnd(row.totalVnd) : 'Xem trước'}
                      </span>
                    </div>
                  </button>
                );
              })
            )}
          </div>
        </div>

        {/* Right Invoice Document Sheet */}
        <div className="cosmic-panel lg:col-span-7 flex flex-col min-h-0 rounded-xl bg-[var(--bg-surface)] border border-[var(--border)] overflow-hidden">
          {loadingDoc ? (
            <div className="flex-1 flex items-center justify-center gap-2 text-[var(--text-muted)]">
              <Loader2 className="w-4 h-4 animate-spin" /> Đang tải chi tiết hóa đơn...
            </div>
          ) : docError ? (
            <div className="flex-1 flex items-center justify-center p-6">
              <div className="max-w-md p-4 rounded-xl bg-[var(--danger-soft)] border border-[var(--danger)]/30 text-[13px] text-[var(--danger-text)]">
                {docError}
              </div>
            </div>
          ) : !issuedDoc && !previewDoc ? (
            <div className="flex-1 flex flex-col items-center justify-center p-8 text-center text-[var(--text-muted)] gap-2">
              <FileText className="w-8 h-8 opacity-40" />
              <span>Chọn một bản ghi ở danh sách bên trái để xem trước hoặc thao tác hóa đơn.</span>
            </div>
          ) : (
            <>
              <div className="flex-1 overflow-y-auto p-5 space-y-4 selectable">
                {/* Document Header */}
                <div className="flex flex-wrap items-start justify-between gap-3 pb-3.5 border-b border-[var(--border)]">
                  <div>
                    <div className="flex items-center gap-2">
                      <span className="text-[11px] font-semibold uppercase tracking-wider text-[var(--accent-text)]">
                        {issuedDoc
                          ? `HÓA ĐƠN TIỀN ĐIỆN · ${issuedDoc.invoiceNumber}`
                          : 'XEM TRƯỚC HÓA ĐƠN (CHƯA PHÁT HÀNH)'}
                      </span>
                      <span
                        className={`text-[10.5px] font-medium px-2 py-0.5 rounded ${
                          activeCustomerType === 'Business'
                            ? 'bg-amber-500/15 text-amber-400'
                            : 'bg-[var(--bg-elevated)] text-[var(--text-secondary)]'
                        }`}
                      >
                        {activeCustomerType === 'Business' ? 'Kinh doanh' : 'Sinh hoạt'}
                      </span>
                    </div>
                    <h2 className="mt-1 text-[16px] font-bold text-[var(--text-primary)]">
                      {issuedDoc
                        ? `${issuedDoc.customerCodeSnapshot} – ${issuedDoc.customerNameSnapshot}`
                        : `${previewDoc!.customerCode} – ${previewDoc!.customerName}`}
                    </h2>
                    <p className="text-[12px] text-[var(--text-secondary)]">
                      Địa chỉ:{' '}
                      {issuedDoc
                        ? issuedDoc.customerAddressSnapshot
                        : previewDoc!.customerAddress}
                    </p>
                  </div>

                  <div>
                    {issuedDoc ? (
                      issuedDoc.isPaid ? (
                        <span className="inline-flex items-center gap-1.5 px-3 py-1 rounded-full text-[12px] font-semibold bg-[var(--success-soft)] text-[var(--success-text)]">
                          <CheckCircle2 className="w-3.5 h-3.5" />
                          Đã thu đủ
                        </span>
                      ) : (
                        <span className="inline-flex items-center gap-1.5 px-3 py-1 rounded-full text-[12px] font-semibold bg-[var(--danger-soft)] text-[var(--danger-text)]">
                          <Clock className="w-3.5 h-3.5" />
                          Chưa thu tiền
                        </span>
                      )
                    ) : (
                      <span className="inline-flex items-center gap-1.5 px-3 py-1 rounded-full text-[12px] font-semibold bg-[var(--warning-soft)] text-[var(--warning-text)]">
                        Bản nháp
                      </span>
                    )}
                  </div>
                </div>

                {/* Metadata Grid */}
                <div className="grid grid-cols-2 sm:grid-cols-4 gap-2.5">
                  <div className="p-2.5 rounded-lg bg-[var(--bg-elevated)] border border-[var(--border)]">
                    <div className="text-[11px] text-[var(--text-muted)]">Công tơ / Kỳ</div>
                    <div className="mt-0.5 text-[12.5px] font-mono font-medium text-[var(--text-primary)]">
                      {issuedDoc ? issuedDoc.meterSerialSnapshot : previewDoc!.meterSerialNumber}
                    </div>
                    <div className="text-[11px] text-[var(--text-muted)]">
                      Kỳ {formatPeriod(year, month)}
                    </div>
                  </div>

                  <div className="p-2.5 rounded-lg bg-[var(--bg-elevated)] border border-[var(--border)]">
                    <div className="text-[11px] text-[var(--text-muted)]">Chỉ số cũ → mới</div>
                    <div className="mt-0.5 text-[13px] font-mono font-semibold tabular-nums text-[var(--text-primary)]">
                      {formatNumber(issuedDoc ? issuedDoc.oldIndex : previewDoc!.oldIndex)} →{' '}
                      {formatNumber(issuedDoc ? issuedDoc.newIndex : previewDoc!.newIndex)}
                    </div>
                    <div className="text-[11px] text-[var(--text-muted)]">
                      {activeCarryover > 0 ? `+${formatNumber(activeCarryover)} kWh cũ` : 'kWh'}
                    </div>
                  </div>

                  <div className="p-2.5 rounded-lg bg-[var(--bg-elevated)] border border-[var(--border)]">
                    <div className="text-[11px] text-[var(--text-muted)]">Sản lượng tiêu thụ</div>
                    <div className="mt-0.5 text-[14px] font-mono font-bold tabular-nums text-[var(--accent-text)]">
                      {formatNumber(
                        issuedDoc ? issuedDoc.consumptionKwh : previewDoc!.consumptionKwh,
                      )}{' '}
                      kWh
                    </div>
                  </div>

                  <div className="p-2.5 rounded-lg bg-[var(--bg-elevated)] border border-[var(--border)]">
                    <div className="text-[11px] text-[var(--text-muted)]">Biểu giá áp dụng</div>
                    <div className="mt-0.5 text-[12px] font-medium text-[var(--text-primary)] truncate">
                      {issuedDoc ? issuedDoc.tariffSourceSnapshot : previewDoc!.tariffSourceLabel}
                    </div>
                    <div className="text-[11px] text-[var(--text-muted)]">
                      {issuedDoc
                        ? `Chốt ${formatDateTime(issuedDoc.issuedAt)}`
                        : `Từ ${formatDateOnly(previewDoc!.tariffEffectiveFrom)}`}
                    </div>
                  </div>
                </div>

                {/* Tier Breakdown Table */}
                <div className="rounded-xl border border-[var(--border)] overflow-hidden">
                  <table className="w-full border-collapse text-left text-[12.5px]">
                    <thead className="bg-[var(--bg-elevated)] border-b border-[var(--border)] text-[11px] uppercase tracking-wider text-[var(--text-muted)]">
                      <tr>
                        <th className="py-2 px-3">Bậc giá</th>
                        <th className="py-2 px-3 text-right">Sản lượng (kWh)</th>
                        <th className="py-2 px-3 text-right">Đơn giá</th>
                        <th className="py-2 px-3 text-right">Thành tiền</th>
                      </tr>
                    </thead>
                    <tbody className="divide-y divide-[var(--border)] tabular-nums">
                      {(issuedDoc ? issuedDoc.lines : previewDoc!.calculation.lines).length ===
                      0 ? (
                        <tr>
                          <td
                            colSpan={4}
                            className="py-6 text-center text-[var(--text-muted)]"
                          >
                            Không phát sinh sản lượng tiêu thụ trong kỳ (0 kWh)
                          </td>
                        </tr>
                      ) : (
                        (issuedDoc ? issuedDoc.lines : previewDoc!.calculation.lines).map(
                          (line) => (
                            <tr key={line.tierOrder}>
                              <td className="py-2.5 px-3 text-[var(--text-primary)]">
                                {line.tierDescription}
                              </td>
                              <td className="py-2.5 px-3 text-right font-mono text-[var(--text-secondary)]">
                                {formatNumber(line.kwh)}
                              </td>
                              <td className="py-2.5 px-3 text-right font-mono text-[var(--text-secondary)]">
                                {formatVnd(line.unitPriceVnd)}
                              </td>
                              <td className="py-2.5 px-3 text-right font-mono font-semibold text-[var(--text-primary)]">
                                {formatVnd(line.lineAmountVnd)}
                              </td>
                            </tr>
                          ),
                        )
                      )}
                    </tbody>
                  </table>
                </div>

                {/* Totals */}
                <div className="p-4 rounded-xl bg-[var(--bg-elevated)] border border-[var(--border)] space-y-2">
                  <div className="flex items-center justify-between text-[12.5px] text-[var(--text-secondary)]">
                    <span>Tiền điện trước thuế:</span>
                    <span className="font-mono tabular-nums font-medium text-[var(--text-primary)]">
                      {formatVnd(
                        issuedDoc
                          ? issuedDoc.subtotalVnd
                          : previewDoc!.calculation.subtotalVnd,
                      )}
                    </span>
                  </div>
                  <div className="flex items-center justify-between text-[12.5px] text-[var(--text-secondary)]">
                    <span>
                      Thuế VAT (
                      {formatVatPercent(
                        issuedDoc
                          ? issuedDoc.vatBasisPoints
                          : previewDoc!.calculation.vatBasisPoints,
                      )}
                      ):
                    </span>
                    <span className="font-mono tabular-nums font-medium text-[var(--text-primary)]">
                      {formatVnd(
                        issuedDoc
                          ? issuedDoc.vatAmountVnd
                          : previewDoc!.calculation.vatAmountVnd,
                      )}
                    </span>
                  </div>
                  <div className="pt-2 border-t border-[var(--border)] flex items-center justify-between">
                    <span className="text-[13.5px] font-bold text-[var(--text-primary)]">
                      TỔNG TIỀN THANH TOÁN:
                    </span>
                    <span className="text-[19px] font-mono font-bold tabular-nums text-[var(--accent-text)]">
                      {activeTotalText}
                    </span>
                  </div>
                </div>

                {canPayOnlineVietQr && userRole === 'Customer' && (
                  <div className="p-3.5 rounded-xl bg-[var(--accent-soft)] border border-[var(--accent)]/35 flex flex-wrap items-center justify-between gap-3">
                    <div className="space-y-0.5">
                      <div className="text-[12.5px] font-semibold text-[var(--text-primary)] flex items-center gap-1.5">
                        <CreditCard className="w-4 h-4 text-[var(--accent-text)]" />
                        Thanh toán tiền điện trực tuyến qua VietQR
                      </div>
                      <div className="text-[11.5px] text-[var(--text-secondary)]">
                        Quét mã QR chuyển khoản đúng số tiền <span className="font-mono font-semibold text-[var(--text-primary)]">{activeTotalText}</span> tới <span className="font-semibold">TPBank · 10007032005</span>.
                      </div>
                    </div>
                    <button
                      type="button"
                      disabled={vietQrLoading}
                      onClick={() => void handleOpenVietQr()}
                      className="h-9 px-4 rounded-lg text-[12.5px] font-semibold bg-[var(--accent)] hover:bg-[var(--accent-hover)] text-white flex items-center gap-1.5 cursor-pointer disabled:opacity-50"
                    >
                      {vietQrLoading ? <Loader2 className="w-4 h-4 animate-spin" /> : <QrCode className="w-4 h-4" />}
                      Quét mã VietQR thanh toán ngay
                    </button>
                  </div>
                )}

                {issuedDoc?.isPaid && issuedDoc.paidAt && (
                  <div className="text-[12px] text-[var(--success-text)] space-y-0.5">
                    <div>
                      Đã thu đủ {formatVnd(issuedDoc.paidAmountVnd ?? issuedDoc.totalVnd)} ({formatPaymentMethodText(issuedDoc.paymentMethod)}) lúc{' '}
                      {formatDateTime(issuedDoc.paidAt)}.
                    </div>
                    {issuedDoc.paymentNote && (
                      <div className="text-[var(--text-muted)]">Ghi chú: {issuedDoc.paymentNote}</div>
                    )}
                  </div>
                )}
              </div>

              {/* Action Footer */}
              <div className="px-5 py-3 border-t border-[var(--border)] bg-[var(--bg-elevated)] flex flex-wrap items-center justify-end gap-2">
                {canIssueRole && previewDoc && (
                  <button
                    type="button"
                    disabled={actionBusy}
                    onClick={() => setConfirmMode('issue')}
                    className="h-9 px-4 rounded-lg text-[12.5px] font-semibold bg-[var(--accent)] hover:bg-[var(--accent-hover)] text-white flex items-center gap-1.5 cursor-pointer disabled:opacity-45"
                  >
                    <FileCheck2 className="w-4 h-4" />
                    Phát hành hóa đơn
                  </button>
                )}

                {canPayOnlineVietQr && (
                  <button
                    type="button"
                    disabled={actionBusy || vietQrLoading}
                    onClick={() => void handleOpenVietQr()}
                    className="h-9 px-4 rounded-lg text-[12.5px] font-semibold bg-[var(--accent)] hover:bg-[var(--accent-hover)] text-white flex items-center gap-1.5 cursor-pointer disabled:opacity-45"
                  >
                    {vietQrLoading ? <Loader2 className="w-4 h-4 animate-spin" /> : <QrCode className="w-4 h-4" />}
                    Thanh toán online (VietQR)
                  </button>
                )}

                {canCollectRole && issuedDoc && !issuedDoc.isPaid && (
                  <button
                    type="button"
                    disabled={actionBusy}
                    onClick={() => {
                      setPaymentMethod('Cash');
                      setPaymentNote('');
                      setConfirmMode('pay');
                    }}
                    className="h-9 px-4 rounded-lg text-[12.5px] font-semibold bg-emerald-600 hover:bg-emerald-500 text-white flex items-center gap-1.5 cursor-pointer disabled:opacity-45"
                  >
                    <Banknote className="w-4 h-4" />
                    Thu tiền đủ
                  </button>
                )}

                {issuedDoc && issuedDoc.isPaid && (
                  <button
                    type="button"
                    disabled={actionBusy || exportingReceiptId !== null}
                    onClick={() =>
                      void handleExportPaymentReceiptPdf(issuedDoc.invoiceId, issuedDoc.invoiceNumber)
                    }
                    className="h-9 px-3.5 rounded-lg text-[12.5px] font-semibold bg-rose-600 hover:bg-rose-500 text-white flex items-center gap-1.5 cursor-pointer disabled:opacity-45"
                  >
                    {exportingReceiptId === issuedDoc.invoiceId ? (
                      <Loader2 className="w-4 h-4 animate-spin" />
                    ) : (
                      <Download className="w-4 h-4" />
                    )}
                    Xuất xác nhận thanh toán (PDF)
                  </button>
                )}

                {issuedDoc && (
                  <button
                    type="button"
                    disabled={actionBusy}
                    onClick={() => void handlePrintNative()}
                    className="h-9 px-3.5 rounded-lg text-[12.5px] font-medium bg-[var(--bg-surface)] hover:bg-[var(--bg-hover)] text-[var(--text-primary)] border border-[var(--border-strong)] flex items-center gap-1.5 cursor-pointer disabled:opacity-45"
                  >
                    <Printer className="w-4 h-4" />
                    Xem &amp; In phiếu A4
                  </button>
                )}
              </div>
            </>
          )}
        </div>
      </div>
        </>
      )}

      <ConfirmModal
        open={confirmMode === 'issue'}
        title="Xác nhận phát hành hóa đơn"
        message={
          selectedItem
            ? `Phát hành hóa đơn cho hộ ${selectedItem.customerCode} (${selectedItem.customerName}) kỳ ${formatPeriod(year, month)} với tổng tiền ${activeTotalText}?\n\nSau khi phát hành, chỉ số kỳ này sẽ bị khóa.`
            : ''
        }
        confirmLabel="Phát hành hóa đơn"
        busy={actionBusy}
        onConfirm={() => void handleIssue()}
        onCancel={() => setConfirmMode(null)}
      />

      {/* Custom Payment Collection Modal */}
      {confirmMode === 'pay' && selectedItem && (
        <div
          className="fixed inset-0 z-50 flex items-center justify-center bg-black/60 backdrop-blur-[2px] p-4"
          onMouseDown={(e) => {
            if (e.target === e.currentTarget && !actionBusy) setConfirmMode(null);
          }}
        >
          <div className="animate-modal-in w-full max-w-[440px] rounded-xl bg-[var(--bg-surface)] border border-[var(--border-strong)] shadow-[var(--shadow-modal)] overflow-hidden">
            <div className="px-5 py-3.5 border-b border-[var(--border)] bg-[var(--bg-elevated)] flex items-center justify-between">
              <div className="flex items-center gap-2">
                <Banknote className="w-4.5 h-4.5 text-[var(--success-text)]" />
                <h3 className="text-[14px] font-semibold text-[var(--text-primary)]">
                  Xác nhận thu tiền hóa đơn
                </h3>
              </div>
              <button
                type="button"
                disabled={actionBusy}
                onClick={() => setConfirmMode(null)}
                className="w-7 h-7 rounded-md flex items-center justify-center text-[var(--text-muted)] hover:text-[var(--text-primary)] hover:bg-[var(--bg-hover)] cursor-pointer"
              >
                <X className="w-4 h-4" />
              </button>
            </div>

            <div className="p-5 space-y-3.5">
              <div className="p-3 rounded-lg bg-[var(--bg-elevated)] border border-[var(--border)] flex items-center justify-between">
                <div>
                  <div className="text-[12px] text-[var(--text-muted)]">
                    {selectedItem.invoiceNumber} · {selectedItem.customerCode}
                  </div>
                  <div className="text-[13px] font-semibold text-[var(--text-primary)]">
                    {selectedItem.customerName}
                  </div>
                </div>
                <div className="text-[18px] font-mono font-bold text-[var(--success-text)]">
                  {activeTotalText}
                </div>
              </div>

              <div>
                <label className="block text-[11.5px] font-medium text-[var(--text-secondary)] mb-1.5">
                  Hình thức thanh toán
                </label>
                <div className="grid grid-cols-1 gap-1.5">
                  {PAYMENT_METHODS.map((pm) => (
                    <button
                      key={pm.key}
                      type="button"
                      onClick={() => setPaymentMethod(pm.key)}
                      className={`h-9 px-3 rounded-lg text-[12.5px] font-medium text-left border transition-colors cursor-pointer ${
                        paymentMethod === pm.key
                          ? 'bg-[var(--accent-soft)] text-[var(--accent-text)] border-[var(--accent)]/50'
                          : 'bg-[var(--bg-elevated)] text-[var(--text-secondary)] border-[var(--border)] hover:text-[var(--text-primary)]'
                      }`}
                    >
                      {pm.label}
                    </button>
                  ))}
                </div>
              </div>

              <div>
                <label className="block text-[11.5px] font-medium text-[var(--text-secondary)] mb-1">
                  Ghi chú thu ngân (không bắt buộc)
                </label>
                <input
                  type="text"
                  value={paymentNote}
                  onChange={(e) => setPaymentNote(e.target.value)}
                  placeholder="VD: Thu tại quầy / Mã giao dịch CK..."
                  className="w-full h-8.5 px-2.5 rounded-lg bg-[var(--bg-input)] border border-[var(--border)] focus:border-[var(--accent)] text-[12.5px] text-[var(--text-primary)] outline-none"
                />
              </div>
            </div>

            <div className="px-5 py-3 bg-[var(--bg-elevated)] border-t border-[var(--border)] flex justify-end gap-2">
              <button
                type="button"
                disabled={actionBusy}
                onClick={() => setConfirmMode(null)}
                className="px-3.5 h-8 rounded-lg text-[12.5px] font-medium text-[var(--text-secondary)] bg-[var(--bg-surface)] hover:bg-[var(--bg-hover)] border border-[var(--border)] cursor-pointer"
              >
                Hủy
              </button>
              <button
                type="button"
                disabled={actionBusy}
                onClick={() => void handleCollectPayment()}
                className="px-4 h-8 rounded-lg text-[12.5px] font-semibold bg-emerald-600 hover:bg-emerald-500 text-white flex items-center gap-1.5 cursor-pointer disabled:opacity-50"
              >
                {actionBusy && <Loader2 className="w-3.5 h-3.5 animate-spin" />}
                Xác nhận thu đủ
              </button>
            </div>
          </div>
        </div>
      )}

      <ConfirmModal
        open={confirmMode === 'issueAll'}
        title="Xác nhận phát hành hàng loạt"
        message={`Phát hành hóa đơn cho toàn bộ ${draftCount} chỉ số nháp trong kỳ ${formatPeriod(year, month)}?\n\nMỗi hóa đơn sẽ được chốt số liệu và khóa chỉ số trong giao dịch riêng.`}
        confirmLabel={`Phát hành ${draftCount} hóa đơn`}
        busy={actionBusy}
        onConfirm={() => void handleIssueAllDrafts()}
        onCancel={() => setConfirmMode(null)}
      />

      {/* Online VietQR Payment Modal (TPBank 10007032005) */}
      {vietQrModalOpen && vietQrData && (
        <div
          className="fixed inset-0 z-50 flex items-center justify-center bg-black/65 backdrop-blur-[2px] p-4"
          onMouseDown={(e) => {
            if (e.target === e.currentTarget && !actionBusy) setVietQrModalOpen(false);
          }}
        >
          <div className="animate-modal-in w-full max-w-[480px] rounded-xl bg-[var(--bg-surface)] border border-[var(--border-strong)] shadow-[var(--shadow-modal)] overflow-hidden">
            <div className="px-5 py-3.5 border-b border-[var(--border)] bg-[var(--bg-elevated)] flex items-center justify-between">
              <div className="flex items-center gap-2">
                <QrCode className="w-4.5 h-4.5 text-[var(--accent-text)]" />
                <div>
                  <h3 className="text-[14px] font-semibold text-[var(--text-primary)]">
                    Thanh toán online qua VietQR
                  </h3>
                  <p className="text-[11px] text-[var(--text-muted)]">
                    Hóa đơn {vietQrData.invoiceNumber} · Hộ {vietQrData.customerCode}
                  </p>
                </div>
              </div>
              <button
                type="button"
                disabled={actionBusy}
                onClick={() => setVietQrModalOpen(false)}
                className="w-7 h-7 rounded-md flex items-center justify-center text-[var(--text-muted)] hover:text-[var(--text-primary)] hover:bg-[var(--bg-hover)] cursor-pointer"
              >
                <X className="w-4 h-4" />
              </button>
            </div>

            <div className="p-5 space-y-4">
              <div className="flex flex-col items-center justify-center p-4 rounded-xl bg-white border border-slate-200">
                {vietQrData.qrImageUrl && !vietQrImgError ? (
                  <img
                    src={vietQrData.qrImageUrl}
                    alt={`VietQR ${vietQrData.bankName || 'TPBank'} ${vietQrData.accountNumber || '10007032005'}`}
                    onError={() => setVietQrImgError(true)}
                    className="w-56 h-auto rounded-md object-contain"
                  />
                ) : (
                  <div className="py-8 px-4 text-center text-slate-600 text-[12px] space-y-1.5">
                    <QrCode className="w-10 h-10 mx-auto text-slate-400" />
                    <div className="font-semibold text-slate-800">Không tải được ảnh VietQR trực tuyến</div>
                    <div>Bạn có thể nhập thủ công thông tin chuyển khoản TPBank bên dưới.</div>
                  </div>
                )}
              </div>

              <div className="p-3.5 rounded-xl bg-[var(--bg-elevated)] border border-[var(--border)] space-y-2 text-[12.5px]">
                <div className="flex items-center justify-between gap-2">
                  <span className="text-[var(--text-muted)]">Ngân hàng nhận</span>
                  <span className="font-semibold text-[var(--text-primary)]">
                    {vietQrData.bankName || 'TPBank'} (Ngân hàng TMCP Tiên Phong)
                  </span>
                </div>

                <div className="flex items-center justify-between gap-2">
                  <span className="text-[var(--text-muted)]">Chủ tài khoản</span>
                  <span className="font-semibold text-[var(--text-primary)]">
                    {vietQrData.accountHolderName || 'PHAN VAN MY'}
                  </span>
                </div>

                <div className="flex items-center justify-between gap-2">
                  <span className="text-[var(--text-muted)]">Số tài khoản</span>
                  <div className="flex items-center gap-1.5">
                    <span className="font-mono font-bold text-[var(--text-primary)]">
                      {vietQrData.accountNumber || '10007032005'}
                    </span>
                    <button
                      type="button"
                      onClick={() => void handleCopyText('stk', vietQrData.accountNumber || '10007032005')}
                      className="h-6 px-2 rounded bg-[var(--bg-surface)] border border-[var(--border)] text-[11px] text-[var(--text-secondary)] hover:text-[var(--text-primary)] inline-flex items-center gap-1 cursor-pointer"
                    >
                      {copiedField === 'stk' ? <Check className="w-3 h-3 text-[var(--success-text)]" /> : <Copy className="w-3 h-3" />}
                      {copiedField === 'stk' ? 'Đã chép' : 'Chép'}
                    </button>
                  </div>
                </div>

                <div className="flex items-center justify-between gap-2">
                  <span className="text-[var(--text-muted)]">Số tiền cần thanh toán</span>
                  <div className="flex items-center gap-1.5">
                    <span className="font-mono font-bold text-[14px] text-[var(--accent-text)]">
                      {formatVnd(vietQrData.amountVnd)}
                    </span>
                    <button
                      type="button"
                      onClick={() => void handleCopyText('amount', String(vietQrData.amountVnd))}
                      className="h-6 px-2 rounded bg-[var(--bg-surface)] border border-[var(--border)] text-[11px] text-[var(--text-secondary)] hover:text-[var(--text-primary)] inline-flex items-center gap-1 cursor-pointer"
                    >
                      {copiedField === 'amount' ? <Check className="w-3 h-3 text-[var(--success-text)]" /> : <Copy className="w-3 h-3" />}
                      {copiedField === 'amount' ? 'Đã chép' : 'Chép'}
                    </button>
                  </div>
                </div>

                <div className="flex items-center justify-between gap-2">
                  <span className="text-[var(--text-muted)] shrink-0">Nội dung CK</span>
                  <div className="flex items-center gap-1.5 min-w-0">
                    <span className="font-mono text-[11.5px] font-semibold text-[var(--text-primary)] truncate">
                      {vietQrData.transferContent}
                    </span>
                    <button
                      type="button"
                      onClick={() => void handleCopyText('content', vietQrData.transferContent)}
                      className="h-6 px-2 rounded bg-[var(--bg-surface)] border border-[var(--border)] text-[11px] text-[var(--text-secondary)] hover:text-[var(--text-primary)] inline-flex items-center gap-1 shrink-0 cursor-pointer"
                    >
                      {copiedField === 'content' ? <Check className="w-3 h-3 text-[var(--success-text)]" /> : <Copy className="w-3 h-3" />}
                      {copiedField === 'content' ? 'Đã chép' : 'Chép'}
                    </button>
                  </div>
                </div>

                <div className="flex items-center justify-between gap-2 pt-1 border-t border-[var(--border)] text-[11px]">
                  <span className="text-[var(--text-muted)]">Mã tham chiếu giao dịch</span>
                  <span className="font-mono text-[var(--text-secondary)]">{vietQrData.bankReferenceCode}</span>
                </div>
              </div>

              <div
                className={`p-3 rounded-xl border text-[12px] flex items-start gap-2.5 ${
                  sePayStatus?.status === 'UNDERPAID' || sePayStatus?.status === 'SEPAY_ERROR' || sePayStatus?.status === 'NOT_CONFIGURED'
                    ? 'bg-[var(--warning-bg)] border-[var(--warning-border)] text-[var(--warning-text)]'
                    : 'bg-[var(--info-bg)] border-[var(--info-border)] text-[var(--info-text)]'
                }`}
              >
                {sePayChecking ? (
                  <Loader2 className="w-4 h-4 animate-spin shrink-0 mt-0.5" />
                ) : sePayStatus?.status === 'UNDERPAID' || sePayStatus?.status === 'SEPAY_ERROR' || sePayStatus?.status === 'NOT_CONFIGURED' ? (
                  <AlertTriangle className="w-4 h-4 shrink-0 mt-0.5" />
                ) : (
                  <ShieldCheck className="w-4 h-4 shrink-0 mt-0.5" />
                )}
                <div className="min-w-0 flex-1 space-y-0.5">
                  <div className="font-semibold">
                    {sePayChecking
                      ? 'Đang kiểm tra sao kê TPBank qua SePay...'
                      : 'Tự động xác thực giao dịch SePay (mỗi 5 giây)'}
                  </div>
                  <div className="text-[11.5px] opacity-90">
                    {sePayStatus?.message ||
                      'Sau khi chuyển khoản đúng số tiền và nội dung, hệ thống sẽ tự động gạch nợ hóa đơn ngay lập tức.'}
                  </div>
                  {lastCheckedAt && (
                    <div className="text-[10.5px] opacity-75">
                      Kiểm tra gần nhất lúc {lastCheckedAt}
                    </div>
                  )}
                </div>
              </div>
            </div>

            <div className="px-5 py-3 bg-[var(--bg-elevated)] border-t border-[var(--border)] flex items-center justify-between gap-2">
              <span className="text-[11px] text-[var(--text-muted)]">
                Quét QR chuyển khoản thật để SePay tự động xác thực.
              </span>
              <div className="flex items-center gap-2 shrink-0">
                <button
                  type="button"
                  disabled={sePayChecking}
                  onClick={() => setVietQrModalOpen(false)}
                  className="px-3.5 h-8 rounded-lg text-[12.5px] font-medium text-[var(--text-secondary)] bg-[var(--bg-surface)] hover:bg-[var(--bg-hover)] border border-[var(--border)] cursor-pointer"
                >
                  Đóng
                </button>
                <button
                  type="button"
                  disabled={sePayChecking}
                  onClick={() => void verifySePayOnce(true)}
                  className="px-4 h-8 rounded-lg text-[12.5px] font-semibold bg-emerald-600 hover:bg-emerald-500 text-white flex items-center gap-1.5 cursor-pointer disabled:opacity-50"
                >
                  {sePayChecking ? (
                    <Loader2 className="w-3.5 h-3.5 animate-spin" />
                  ) : (
                    <RefreshCw className="w-3.5 h-3.5" />
                  )}
                  Kiểm tra giao dịch ngay
                </button>
              </div>
            </div>
          </div>
        </div>
      )}

      {/* Persistent Payment Success Pop-up (ONLY closes when user clicks 'OK') */}
      {paymentSuccessModal && (
        <div className="fixed inset-0 z-[70] flex items-center justify-center bg-black/70 backdrop-blur-[2px] p-4">
          <div className="animate-modal-in w-full max-w-[490px] rounded-2xl bg-[var(--bg-surface)] border border-emerald-500/40 shadow-2xl overflow-hidden">
            <div className="px-6 py-5 bg-emerald-500/12 border-b border-emerald-500/25 flex items-center gap-3.5">
              <div className="w-12 h-12 rounded-2xl bg-emerald-600 text-white flex items-center justify-center shrink-0 shadow-md">
                <CheckCircle2 className="w-7 h-7" />
              </div>
              <div className="min-w-0">
                <h3 className="text-[17px] font-bold text-[var(--text-primary)]">
                  Thanh toán thành công!
                </h3>
                <p className="text-[12.5px] text-[var(--text-secondary)]">
                  Hệ thống đã gạch nợ hóa đơn {paymentSuccessModal.invoiceNumber} (Kỳ{' '}
                  {formatPeriod(paymentSuccessModal.periodYear, paymentSuccessModal.periodMonth)}).
                </p>
              </div>
            </div>

            <div className="p-6 space-y-4">
              <div className="p-4 rounded-xl bg-[var(--bg-elevated)] border border-[var(--border)] space-y-2 text-[12.5px]">
                <div className="flex items-center justify-between gap-2">
                  <span className="text-[var(--text-muted)]">Số tiền đã thanh toán</span>
                  <span className="text-[19px] font-mono font-bold text-emerald-500">
                    {formatVnd(paymentSuccessModal.amountVnd)}
                  </span>
                </div>
                <div className="flex items-center justify-between gap-2 pt-2 border-t border-[var(--border)]">
                  <span className="text-[var(--text-muted)]">Khách hàng</span>
                  <span className="font-semibold text-[var(--text-primary)] text-right">
                    {paymentSuccessModal.customerCode}
                    {paymentSuccessModal.customerName ? ` – ${paymentSuccessModal.customerName}` : ''}
                  </span>
                </div>
                <div className="flex items-center justify-between gap-2">
                  <span className="text-[var(--text-muted)]">Số hóa đơn / Kỳ cước</span>
                  <span className="font-mono font-semibold text-[var(--text-primary)]">
                    {paymentSuccessModal.invoiceNumber} ·{' '}
                    {formatPeriod(paymentSuccessModal.periodYear, paymentSuccessModal.periodMonth)}
                  </span>
                </div>
                <div className="flex items-center justify-between gap-2">
                  <span className="text-[var(--text-muted)]">Phương thức</span>
                  <span className="font-medium text-[var(--text-primary)]">
                    {formatPaymentMethodText(paymentSuccessModal.paymentMethod)}
                  </span>
                </div>
                {paymentSuccessModal.bankReferenceCode && (
                  <div className="flex items-center justify-between gap-2">
                    <span className="text-[var(--text-muted)]">Mã tham chiếu / GD</span>
                    <span className="font-mono text-[var(--text-primary)]">
                      {paymentSuccessModal.bankReferenceCode}
                    </span>
                  </div>
                )}
                <div className="flex items-center justify-between gap-2">
                  <span className="text-[var(--text-muted)]">Thời gian xác nhận</span>
                  <span className="font-mono text-[var(--text-primary)]">
                    {formatDateTime(paymentSuccessModal.paidAt)}
                  </span>
                </div>
              </div>

              {paymentSuccessModal.exportedPdfPath && (
                <div className="p-3 rounded-xl bg-emerald-500/10 border border-emerald-500/30 flex items-center justify-between gap-2 text-[12px]">
                  <div className="min-w-0">
                    <div className="font-semibold text-emerald-500">
                      Đã lưu Giấy xác nhận thanh toán (.pdf)
                    </div>
                    <div className="font-mono text-[11px] text-[var(--text-secondary)] truncate">
                      {paymentSuccessModal.exportedPdfPath}
                    </div>
                  </div>
                  <button
                    type="button"
                    onClick={() => void handleOpenExportedPdf(paymentSuccessModal.exportedPdfPath!)}
                    className="h-7 px-2.5 rounded-md bg-emerald-600 hover:bg-emerald-500 text-white font-medium inline-flex items-center gap-1 shrink-0 cursor-pointer"
                  >
                    <ExternalLink className="w-3 h-3" /> Mở PDF
                  </button>
                </div>
              )}

              <div className="text-[11.5px] text-[var(--text-muted)]">
                Bạn có thể xuất ngay Giấy xác nhận thanh toán bản PDF hoặc xem lại bất kỳ lúc nào trong tab{' '}
                <strong>Lịch sử đã thanh toán</strong>. Bấm <strong>OK</strong> để đóng thông báo này.
              </div>
            </div>

            <div className="px-6 py-3.5 bg-[var(--bg-elevated)] border-t border-[var(--border)] flex flex-wrap items-center justify-between gap-2">
              <button
                type="button"
                disabled={exportingReceiptId !== null}
                onClick={() =>
                  void handleExportPaymentReceiptPdf(
                    paymentSuccessModal.invoiceId,
                    paymentSuccessModal.invoiceNumber,
                  )
                }
                className="h-9 px-3.5 rounded-lg text-[12.5px] font-semibold bg-rose-600 hover:bg-rose-500 text-white inline-flex items-center gap-1.5 cursor-pointer disabled:opacity-50"
              >
                {exportingReceiptId === paymentSuccessModal.invoiceId ? (
                  <Loader2 className="w-4 h-4 animate-spin" />
                ) : (
                  <Download className="w-4 h-4" />
                )}
                Xuất xác nhận thanh toán (PDF)
              </button>

              <button
                type="button"
                onClick={() => setPaymentSuccessModal(null)}
                className="h-9 px-6 rounded-lg text-[13px] font-bold bg-emerald-600 hover:bg-emerald-500 text-white cursor-pointer"
              >
                OK
              </button>
            </div>
          </div>
        </div>
      )}

      {userRole === 'Customer' && currentUser?.customerId && (
        <ContractExportModal
          open={myContractOpen}
          customerId={currentUser.customerId}
          onClose={() => setMyContractOpen(false)}
          onToast={onToast}
        />
      )}
    </div>
  );
};
