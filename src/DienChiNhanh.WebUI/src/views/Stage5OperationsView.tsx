import React, { useCallback, useEffect, useState } from 'react';
import {
  FileText,
  Activity,
  QrCode,
  PowerOff,
  RefreshCw,
  CheckCircle2,
  AlertTriangle,
  Plus,
  Send,
  FileCode2,
  ShieldAlert,
  Wrench,
  Eye,
  Download,
  ShieldCheck,
  Loader2,
} from 'lucide-react';
import { invoke } from '../lib/bridge';
import { formatDateOnly, formatDateTime, formatNumber, formatPeriod, formatVnd } from '../lib/format';
import {
  AnomalyReadingDto,
  BatchReadingSyncResult,
  CatalogOverviewDto,
  ContractDto,
  ContractExportResultDto,
  ContractStatus,
  CreateVietQrResponse,
  CustomerMeterDto,
  CustomerRequestDto,
  CutoffOrderDto,
  DraftBillingResultDto,
  ExecuteCutoffResultDto,
  ExpiringMeterDto,
  InvoiceListItemDto,
  NotificationLogDto,
  OverdueScanResultDto,
  PublishEInvoicesResultDto,
  ReconciliationResultDto,
  ToastItem,
  UserRole,
  VoltageLevel,
  SePayVerifyResultDto,
} from '../lib/types';
import { PeriodPicker } from '../components/PeriodPicker';
import { ContractExportModal } from '../components/ContractExportModal';

interface Stage5OperationsViewProps {
  userRole: UserRole;
  onToast: (toast: Omit<ToastItem, 'id'>) => void;
}

type OpsSubTab = 'contracts' | 'amr' | 'einvoice' | 'cutoffs';

export const Stage5OperationsView: React.FC<Stage5OperationsViewProps> = ({ userRole, onToast }) => {
  const [subTab, setSubTab] = useState<OpsSubTab>('contracts');
  const [year, setYear] = useState(2026);
  const [month, setMonth] = useState(11);
  const [busy, setBusy] = useState(false);

  // Contracts & Calibration state
  const [catalog, setCatalog] = useState<CatalogOverviewDto | null>(null);
  const [customers, setCustomers] = useState<CustomerMeterDto[]>([]);
  const [contracts, setContracts] = useState<ContractDto[]>([]);
  const [expiringMeters, setExpiringMeters] = useState<ExpiringMeterDto[]>([]);
  const [contractCustomerId, setContractCustomerId] = useState<number>(0);
  const [contractNumber, setContractNumber] = useState('2026/HD-NEW-01');
  const [routeId, setRouteId] = useState<number | ''>('');
  const [householdCount, setHouseholdCount] = useState(1);
  const [voltageLevel, setVoltageLevel] = useState<VoltageLevel>('Low');
  const [serviceAddress, setServiceAddress] = useState('');
  const [purposes, setPurposes] = useState<{ tariffGroupId: number; percentage: number }[]>([]);
  const [contractExportTarget, setContractExportTarget] = useState<{
    customerId: number;
    contractId?: number | null;
    isNewlyRegistered: boolean;
  } | null>(null);
  const [selectedContractId, setSelectedContractId] = useState<number | null>(null);
  const [quickExportKey, setQuickExportKey] = useState<string | null>(null);

  // AMR & Anomalies state
  const [anomalies, setAnomalies] = useState<AnomalyReadingDto[]>([]);
  const [amrSummary, setAmrSummary] = useState<BatchReadingSyncResult | null>(null);

  // E-Invoice & VietQR state
  const [invoices, setInvoices] = useState<InvoiceListItemDto[]>([]);
  const [simulateTaxFail, setSimulateTaxFail] = useState(false);
  const [xmlPreview, setXmlPreview] = useState<string | null>(null);
  const [activeQr, setActiveQr] = useState<CreateVietQrResponse | null>(null);
  const [reconcileResult, setReconcileResult] = useState<ReconciliationResultDto | null>(null);

  // Cutoffs, Notifications & Requests state
  const [cutoffs, setCutoffs] = useState<CutoffOrderDto[]>([]);
  const [notifications, setNotifications] = useState<NotificationLogDto[]>([]);
  const [portalRequests, setPortalRequests] = useState<CustomerRequestDto[]>([]);
  const [sealInputs, setSealInputs] = useState<Record<number, string>>({});
  const [replyInputs, setReplyInputs] = useState<Record<number, string>>({});

  const canManageContracts =
    userRole === 'Admin' || userRole === 'BillingClerk' || userRole === 'BranchDirector';
  const canMeterOps = userRole === 'Admin' || userRole === 'MeterReader';
  const canBillingOps = userRole === 'Admin' || userRole === 'BillingClerk';
  const canApproveDirector = userRole === 'Admin' || userRole === 'BranchDirector';
  const canCashierOps = userRole === 'Admin' || userRole === 'Cashier';

  const loadContractsData = useCallback(async () => {
    setBusy(true);
    try {
      const [cat, custs, ctrs, exp] = await Promise.all([
        invoke<CatalogOverviewDto>('stage5.getCatalog'),
        invoke<CustomerMeterDto[]>('customers.search', { searchText: '', activeOnly: true }),
        invoke<ContractDto[]>('contracts.list', { searchText: '' }),
        invoke<ExpiringMeterDto[]>('meters.expiring', { withinDays: 60 }),
      ]);
      setCatalog(cat);
      setCustomers(custs);
      setContracts(ctrs);
      setExpiringMeters(exp);
      setSelectedContractId((prev) =>
        prev && ctrs.some((x) => x.id === prev) ? prev : (ctrs[0]?.id ?? null),
      );

      if (custs.length > 0 && contractCustomerId === 0) {
        setContractCustomerId(custs[0].customerId);
        setServiceAddress(custs[0].address);
      }
      if (cat.routes.length > 0 && routeId === '') {
        setRouteId(cat.routes[0].id);
      }
      if (cat.tariffGroups.length > 0 && purposes.length === 0) {
        setPurposes([{ tariffGroupId: cat.tariffGroups[0].id, percentage: 100 }]);
      }
    } catch (err) {
      onToast({ kind: 'error', title: 'Lỗi tải hợp đồng', message: err instanceof Error ? err.message : String(err) });
    } finally {
      setBusy(false);
    }
  }, [contractCustomerId, routeId, purposes.length, onToast]);

  const loadAnomalies = useCallback(async () => {
    setBusy(true);
    try {
      const list = await invoke<AnomalyReadingDto[]>('readings.anomalies', { year, month });
      setAnomalies(list);
    } catch (err) {
      onToast({ kind: 'error', title: 'Lỗi tải danh sách bất thường', message: err instanceof Error ? err.message : String(err) });
    } finally {
      setBusy(false);
    }
  }, [year, month, onToast]);

  const loadInvoicesData = useCallback(async () => {
    setBusy(true);
    try {
      const list = await invoke<InvoiceListItemDto[]>('invoices.list', { year, month, filter: 'All' });
      setInvoices(list);
    } catch (err) {
      onToast({ kind: 'error', title: 'Lỗi tải danh sách hóa đơn', message: err instanceof Error ? err.message : String(err) });
    } finally {
      setBusy(false);
    }
  }, [year, month, onToast]);

  const loadCutoffsAndPortal = useCallback(async () => {
    setBusy(true);
    try {
      const [orders, notifs, reqs] = await Promise.all([
        invoke<CutoffOrderDto[]>('cutoffs.list'),
        invoke<NotificationLogDto[]>('notifications.list', { limit: 40 }),
        canManageContracts
          ? invoke<CustomerRequestDto[]>('portalRequests.list').catch(() => [])
          : Promise.resolve([]),
      ]);
      setCutoffs(orders);
      setNotifications(notifs);
      setPortalRequests(reqs);
    } catch (err) {
      onToast({ kind: 'error', title: 'Lỗi tải lệnh cắt điện & CSKH', message: err instanceof Error ? err.message : String(err) });
    } finally {
      setBusy(false);
    }
  }, [canManageContracts, onToast]);

  useEffect(() => {
    if (subTab === 'contracts') void loadContractsData();
    else if (subTab === 'amr') void loadAnomalies();
    else if (subTab === 'einvoice') void loadInvoicesData();
    else void loadCutoffsAndPortal();
  }, [subTab, loadContractsData, loadAnomalies, loadInvoicesData, loadCutoffsAndPortal]);

  const handleQuickExportContract = async (
    contract: ContractDto,
    format: 'docx' | 'doc' | 'pdf',
  ) => {
    if (quickExportKey) return;
    const key = `${contract.id}-${format}`;
    setQuickExportKey(key);
    try {
      const res =
        format === 'pdf'
          ? await invoke<ContractExportResultDto>('contracts.exportPdf', {
              customerId: contract.customerId,
              contractId: contract.id,
            })
          : await invoke<ContractExportResultDto>('contracts.exportDocx', {
              customerId: contract.customerId,
              contractId: contract.id,
              format,
            });
      if (res.cancelled) return;
      if (res.saved && res.filePath) {
        onToast({
          kind: 'success',
          title: `Đã xuất hợp đồng đã ký (.${res.format ?? format})`,
          message: res.filePath,
        });
      }
    } catch (err) {
      onToast({
        kind: 'error',
        title: 'Lỗi xuất hợp đồng đã ký',
        message: err instanceof Error ? err.message : String(err),
      });
    } finally {
      setQuickExportKey(null);
    }
  };

  const selectedContract =
    contracts.find((c) => c.id === selectedContractId) ?? contracts[0] ?? null;

  const handleSaveContract = async () => {
    if (!contractCustomerId) return;
    try {
      const saved = await invoke<ContractDto>('contracts.save', {
        id: null,
        customerId: contractCustomerId,
        contractNumber: contractNumber.trim(),
        readingRouteId: routeId === '' ? null : Number(routeId),
        householdCount: Number(householdCount),
        voltageLevel,
        status: 'Active' as ContractStatus,
        signedDate: new Date().toISOString().slice(0, 10),
        serviceAddress: serviceAddress.trim(),
        purposes,
      });
      onToast({ kind: 'success', message: `Đã lưu hợp đồng ${saved.contractNumber} (${saved.householdCount} hộ).` });
      await loadContractsData();
      setContractExportTarget({
        customerId: saved.customerId,
        contractId: saved.id,
        isNewlyRegistered: true,
      });
    } catch (err) {
      onToast({ kind: 'error', title: 'Không thể lưu hợp đồng', message: err instanceof Error ? err.message : String(err) });
    }
  };

  const handleSyncAmr = async () => {
    try {
      const res = await invoke<BatchReadingSyncResult>('readings.syncAmr', { year, month });
      setAmrSummary(res);
      onToast({
        kind: 'success',
        message: `AMR ${formatPeriod(year, month)}: lưu ${res.savedCount}, bất thường ${res.anomalyCount}, bỏ qua ${res.skippedCount}.`,
      });
      await loadAnomalies();
    } catch (err) {
      onToast({ kind: 'error', title: 'Lỗi đồng bộ AMR', message: err instanceof Error ? err.message : String(err) });
    }
  };

  const handleCreateInspection = async (readingId: number) => {
    try {
      const t = await invoke('readings.createInspection', {
        meterReadingId: readingId,
        reason: 'Biến động sản lượng vượt ngưỡng ±30% cần kiểm tra công tơ thực địa',
        assignedTo: 'ghidien',
      });
      onToast({ kind: 'success', message: `Đã tạo phiếu phúc tra ${(t as { ticketCode?: string })?.ticketCode ?? ''}.` });
      await loadAnomalies();
    } catch (err) {
      onToast({ kind: 'error', title: 'Lỗi tạo phiếu phúc tra', message: err instanceof Error ? err.message : String(err) });
    }
  };

  const handleApproveAnomaly = async (row: AnomalyReadingDto) => {
    try {
      await invoke('readings.approve', {
        readingId: row.readingId,
        confirmedNewIndex: row.newIndex,
        fieldFindings: 'Đã đối chiếu ảnh hiện trường, xác nhận chỉ số hợp lệ',
      });
      onToast({ kind: 'success', message: `Đã phê duyệt chỉ số bất thường của ${row.customerCode}.` });
      await loadAnomalies();
    } catch (err) {
      onToast({ kind: 'error', title: 'Không thể phê duyệt', message: err instanceof Error ? err.message : String(err) });
    }
  };

  const handleRunDraft = async () => {
    try {
      const res = await invoke<DraftBillingResultDto>('einvoice.runDraft', { year, month });
      onToast({
        kind: res.warnings.length > 0 ? 'info' : 'success',
        title: `Tính nháp ${formatPeriod(year, month)}`,
        message: `Tạo ${res.createdCount} nháp (${formatVnd(res.totalDraftVnd)}), bỏ qua ${res.skippedCount}.`,
      });
      await loadInvoicesData();
    } catch (err) {
      onToast({ kind: 'error', title: 'Lỗi tính hóa đơn nháp', message: err instanceof Error ? err.message : String(err) });
    }
  };

  const handlePublishCqt = async () => {
    try {
      const res = await invoke<PublishEInvoicesResultDto>('einvoice.publish', {
        year,
        month,
        simulateFailureAtIndex: simulateTaxFail ? 1 : null,
      });
      onToast({
        kind: res.pendingTaxCodeCount > 0 ? 'info' : 'success',
        title: 'Phát hành HĐĐT CQT',
        message: `Thành công: ${res.publishedCount}, Chờ mã CQT: ${res.pendingTaxCodeCount}.`,
      });
      await loadInvoicesData();
    } catch (err) {
      onToast({ kind: 'error', title: 'Lỗi phát hành CQT', message: err instanceof Error ? err.message : String(err) });
    }
  };

  const handleRetryTax = async () => {
    try {
      const res = await invoke<PublishEInvoicesResultDto>('einvoice.retryTax', { year, month });
      onToast({ kind: 'success', message: `Retry CQT thành công ${res.publishedCount} hóa đơn.` });
      await loadInvoicesData();
    } catch (err) {
      onToast({ kind: 'error', title: 'Lỗi Retry CQT', message: err instanceof Error ? err.message : String(err) });
    }
  };

  const handleViewXml = async (invoiceId: number) => {
    try {
      const res = await invoke<{ xml: string }>('einvoice.getXml', { invoiceId });
      setXmlPreview(res.xml);
    } catch (err) {
      onToast({ kind: 'error', title: 'Lỗi xuất XML NĐ 123', message: err instanceof Error ? err.message : String(err) });
    }
  };

  const handleCreateQr = async (invoiceId: number) => {
    try {
      const qr = await invoke<CreateVietQrResponse>('payments.createQr', { invoiceId });
      setActiveQr(qr);
    } catch (err) {
      onToast({ kind: 'error', title: 'Không tạo được mã VietQR', message: err instanceof Error ? err.message : String(err) });
    }
  };

  const handleVerifyVietQr = async (invoiceId: number) => {
    try {
      const res = await invoke<SePayVerifyResultDto>('payments.verifySePay', { invoiceId });
      onToast({ kind: res.paid ? 'success' : 'info', message: res.message });
      setActiveQr(null);
      await loadInvoicesData();
    } catch (err) {
      onToast({ kind: 'error', title: 'Lỗi thanh toán VietQR', message: err instanceof Error ? err.message : String(err) });
    }
  };

  const handleReconcileSample = async () => {
    try {
      const paidRows = invoices.filter((i) => i.invoiceId && i.isPaid && i.invoiceNumber);
      if (paidRows.length === 0) {
        onToast({ kind: 'info', message: 'Chưa có hóa đơn đã thanh toán trong kỳ để đối soát mẫu.' });
        return;
      }
      const rows = paidRows.map((i) => ({
        bankReferenceCode: `VQR-${i.invoiceId}`,
        invoiceNumber: i.invoiceNumber,
        amountVnd: i.totalVnd ?? 0,
        transactionTime: new Date().toISOString(),
      }));
      const res = await invoke<ReconciliationResultDto>('payments.reconcile', { rows });
      setReconcileResult(res);
      onToast({ kind: 'success', message: `Đối soát: khớp ${res.matchedCount}, lệch ${res.mismatchCount}, chưa khớp ${res.unmatchedCount}.` });
    } catch (err) {
      onToast({ kind: 'error', title: 'Lỗi đối soát sao kê', message: err instanceof Error ? err.message : String(err) });
    }
  };

  const handleScanOverdue = async () => {
    try {
      const res = await invoke<OverdueScanResultDto>('cutoffs.scanOverdue');
      onToast({
        kind: 'info',
        message: `Quá hạn: ${res.markedOverdueCount}, Nhắc lần 1: ${res.reminder1SentCount}, Nhắc lần 2: ${res.reminder2SentCount}.`,
      });
      await loadCutoffsAndPortal();
    } catch (err) {
      onToast({ kind: 'error', title: 'Lỗi quét nợ quá hạn', message: err instanceof Error ? err.message : String(err) });
    }
  };

  const handleCutoffAction = async (
    action: 'cutoffs.approve' | 'cutoffs.execute' | 'cutoffs.reconnect',
    orderId: number,
  ) => {
    try {
      const params: Record<string, unknown> = { orderId };
      if (action === 'cutoffs.execute') {
        params.sealCode = sealInputs[orderId] || `NIEM-${orderId}`;
      }
      const res = await invoke<ExecuteCutoffResultDto | CutoffOrderDto>(action, params);
      const msg =
        'message' in res ? res.message : `Cập nhật lệnh cắt/đóng điện #${orderId} thành công.`;
      onToast({ kind: 'success', message: msg });
      await loadCutoffsAndPortal();
    } catch (err) {
      onToast({ kind: 'error', title: 'Lỗi thao tác lệnh cắt điện', message: err instanceof Error ? err.message : String(err) });
    }
  };

  const handleResolveRequest = async (requestId: number) => {
    try {
      const note = (replyInputs[requestId] || 'Đã tiếp nhận và phân công bộ phận kỹ thuật xử lý.').trim();
      await invoke('portalRequests.resolve', { requestId, responseNote: note });
      onToast({ kind: 'success', message: `Đã phản hồi yêu cầu #${requestId}.` });
      await loadCutoffsAndPortal();
    } catch (err) {
      onToast({ kind: 'error', title: 'Không thể xử lý yêu cầu', message: err instanceof Error ? err.message : String(err) });
    }
  };

  const totalPercent = purposes.reduce((acc, p) => acc + Number(p.percentage || 0), 0);

  return (
    <div className="h-full flex flex-col gap-3.5 animate-fade-in overflow-hidden">
      {/* Header + Sub-tabs */}
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div>
          <h1 className="text-[17px] font-semibold tracking-tight text-[var(--text-primary)]">
            5. Nghiệp vụ Electricity bill ProMax
          </h1>
          <p className="text-[12px] text-[var(--text-muted)]">
            Quản lý hợp đồng đa mục đích, AMR &amp; bất thường ±30%, HĐĐT CQT + VietQR và quy trình cắt/đóng điện.
          </p>
        </div>

        <div className="flex flex-wrap items-center gap-2">
          <PeriodPicker year={year} month={month} onChange={(y, m) => { setYear(y); setMonth(m); }} />
          <div className="inline-flex p-0.5 rounded-lg bg-[var(--bg-surface)] border border-[var(--border)]">
            {[
              { id: 'contracts', label: 'Hợp đồng & Công tơ', icon: FileText },
              { id: 'amr', label: 'AMR & Phúc tra (±30%)', icon: Activity },
              { id: 'einvoice', label: 'HĐĐT CQT & VietQR', icon: QrCode },
              { id: 'cutoffs', label: 'Cắt điện & CSKH', icon: PowerOff },
            ].map((t) => {
              const Icon = t.icon;
              return (
                <button
                  key={t.id}
                  type="button"
                  onClick={() => setSubTab(t.id as OpsSubTab)}
                  className={`px-2.5 h-7 rounded-md text-[12px] font-medium inline-flex items-center gap-1.5 cursor-pointer transition-colors ${
                    subTab === t.id
                      ? 'bg-[var(--accent)] text-white'
                      : 'text-[var(--text-secondary)] hover:text-[var(--text-primary)]'
                  }`}
                >
                  <Icon className="w-3.5 h-3.5" />
                  {t.label}
                </button>
              );
            })}
          </div>
        </div>
      </div>

      {/* Sub-tab 1: Contracts & Calibration */}
      {subTab === 'contracts' && (
        <div className="flex-1 min-h-0 grid grid-cols-1 lg:grid-cols-12 gap-3.5 overflow-auto">
          <div className="lg:col-span-7 cosmic-panel rounded-xl bg-[var(--bg-surface)] border border-[var(--border)] p-3.5 flex flex-col gap-3">
            <div className="flex items-center justify-between">
              <h2 className="text-[13.5px] font-semibold text-[var(--text-primary)]">
                Danh sách hợp đồng mua bán điện ({contracts.length})
              </h2>
              <button
                type="button"
                onClick={() => void loadContractsData()}
                className="h-7 px-2.5 rounded-md border border-[var(--border)] text-[11.5px] inline-flex items-center gap-1 cursor-pointer"
              >
                <RefreshCw className={`w-3 h-3 ${busy ? 'animate-spin' : ''}`} /> Làm mới
              </button>
            </div>
            <div className="overflow-auto max-h-[260px]">
              <table className="w-full text-left border-collapse text-[12px]">
                <thead className="bg-[var(--bg-elevated)] text-[11px] uppercase text-[var(--text-muted)]">
                  <tr>
                    <th className="py-2 px-2.5">Số HĐ</th>
                    <th className="py-2 px-2.5">Khách hàng</th>
                    <th className="py-2 px-2.5">Số hộ / Cấp áp</th>
                    <th className="py-2 px-2.5">Mục đích sử dụng (%)</th>
                    <th className="py-2 px-2.5 text-right">Xem / Xuất đã ký</th>
                  </tr>
                </thead>
                <tbody className="divide-y divide-[var(--border)]">
                  {contracts.map((c) => {
                    const isSelected = selectedContract?.id === c.id;
                    return (
                      <tr
                        key={c.id}
                        onClick={() => setSelectedContractId(c.id)}
                        className={`cursor-pointer transition-colors ${
                          isSelected
                            ? 'bg-[var(--accent-soft)]/50'
                            : 'hover:bg-[var(--bg-hover)]/60'
                        }`}
                      >
                        <td className="py-2 px-2.5">
                          <div className="font-mono font-semibold text-[var(--accent-text)]">
                            {c.contractNumber}
                          </div>
                          <div className="text-[10.5px] text-emerald-500 font-medium">
                            Đã ký · {formatDateOnly(c.signedDate)}
                          </div>
                        </td>
                        <td className="py-2 px-2.5">
                          <span className="font-mono text-[11px] text-[var(--text-muted)] mr-1">
                            {c.customerCode}
                          </span>
                          {c.customerName}
                        </td>
                        <td className="py-2 px-2.5 font-mono">
                          {c.householdCount} hộ · {c.voltageLevel}
                        </td>
                        <td className="py-2 px-2.5">
                          {c.purposes.map((p) => `${p.tariffGroupCode} ${p.percentage}%`).join(' + ')}
                        </td>
                        <td
                          className="py-2 px-2.5 text-right"
                          onClick={(e) => e.stopPropagation()}
                        >
                          <div className="inline-flex items-center justify-end gap-1">
                            <button
                              type="button"
                              onClick={() => {
                                setSelectedContractId(c.id);
                                setContractExportTarget({
                                  customerId: c.customerId,
                                  contractId: c.id,
                                  isNewlyRegistered: false,
                                });
                              }}
                              title="Xem hợp đồng đã ký"
                              className="h-6.5 px-2 rounded-md text-[11px] font-medium bg-[var(--accent-soft)] text-[var(--accent-text)] hover:opacity-85 inline-flex items-center gap-1 cursor-pointer"
                            >
                              <Eye className="w-3 h-3" /> Xem
                            </button>
                            <button
                              type="button"
                              disabled={quickExportKey !== null}
                              onClick={() => void handleQuickExportContract(c, 'docx')}
                              title="Xuất file Word (.docx) đã ký"
                              className="h-6.5 px-2 rounded-md text-[11px] font-medium bg-blue-600/15 text-blue-500 border border-blue-500/30 hover:bg-blue-600/25 inline-flex items-center gap-1 cursor-pointer disabled:opacity-50"
                            >
                              {quickExportKey === `${c.id}-docx` ? (
                                <Loader2 className="w-3 h-3 animate-spin" />
                              ) : (
                                <FileText className="w-3 h-3" />
                              )}
                              DOC
                            </button>
                            <button
                              type="button"
                              disabled={quickExportKey !== null}
                              onClick={() => void handleQuickExportContract(c, 'pdf')}
                              title="Xuất file PDF đã ký"
                              className="h-6.5 px-2 rounded-md text-[11px] font-medium bg-rose-600/15 text-rose-500 border border-rose-500/30 hover:bg-rose-600/25 inline-flex items-center gap-1 cursor-pointer disabled:opacity-50"
                            >
                              {quickExportKey === `${c.id}-pdf` ? (
                                <Loader2 className="w-3 h-3 animate-spin" />
                              ) : (
                                <Download className="w-3 h-3" />
                              )}
                              PDF
                            </button>
                          </div>
                        </td>
                      </tr>
                    );
                  })}
                </tbody>
              </table>
            </div>

            {selectedContract && (
              <div className="p-3 rounded-xl bg-[var(--bg-elevated)] border border-[var(--border)] space-y-2.5">
                <div className="flex flex-wrap items-center justify-between gap-2">
                  <div className="flex flex-wrap items-center gap-2">
                    <span className="text-[12.5px] font-semibold text-[var(--text-primary)]">
                      Hợp đồng đã ký:{' '}
                      <span className="font-mono text-[var(--accent-text)]">
                        {selectedContract.contractNumber}
                      </span>
                    </span>
                    <span className="inline-flex items-center gap-1 px-2 py-0.5 rounded-full text-[10.5px] font-semibold bg-emerald-500/15 text-emerald-500 border border-emerald-500/30">
                      <ShieldCheck className="w-3 h-3" />
                      ĐÃ KÝ XÁC THỰC · {formatDateOnly(selectedContract.signedDate)}
                    </span>
                  </div>
                  <span className="text-[11.5px] text-[var(--text-muted)]">
                    Trạng thái: <strong className="text-[var(--text-primary)]">{selectedContract.status}</strong>
                  </span>
                </div>

                <div className="grid grid-cols-1 sm:grid-cols-2 gap-1.5 text-[11.5px] text-[var(--text-secondary)]">
                  <div>
                    Khách hàng:{' '}
                    <strong className="text-[var(--text-primary)]">
                      {selectedContract.customerCode} – {selectedContract.customerName}
                    </strong>
                  </div>
                  <div>
                    Số hộ / Cấp áp:{' '}
                    <strong className="text-[var(--text-primary)]">
                      {selectedContract.householdCount} hộ · {selectedContract.voltageLevel}
                    </strong>
                  </div>
                  <div className="sm:col-span-2 truncate">
                    Địa chỉ dùng điện:{' '}
                    <strong className="text-[var(--text-primary)]">
                      {selectedContract.serviceAddress}
                    </strong>
                  </div>
                </div>

                <div className="flex flex-wrap items-center gap-2 pt-1">
                  <button
                    type="button"
                    onClick={() =>
                      setContractExportTarget({
                        customerId: selectedContract.customerId,
                        contractId: selectedContract.id,
                        isNewlyRegistered: false,
                      })
                    }
                    className="h-7.5 px-3 rounded-lg text-[11.5px] font-semibold bg-[var(--accent)] hover:bg-[var(--accent-hover)] text-white inline-flex items-center gap-1.5 cursor-pointer"
                  >
                    <Eye className="w-3.5 h-3.5" />
                    Xem hợp đồng đã ký
                  </button>
                  <button
                    type="button"
                    disabled={quickExportKey !== null}
                    onClick={() => void handleQuickExportContract(selectedContract, 'docx')}
                    className="h-7.5 px-3 rounded-lg text-[11.5px] font-semibold bg-blue-600 hover:bg-blue-500 text-white inline-flex items-center gap-1.5 cursor-pointer disabled:opacity-50"
                  >
                    {quickExportKey === `${selectedContract.id}-docx` ? (
                      <Loader2 className="w-3.5 h-3.5 animate-spin" />
                    ) : (
                      <FileText className="w-3.5 h-3.5" />
                    )}
                    Xuất Word (.docx)
                  </button>
                  <button
                    type="button"
                    disabled={quickExportKey !== null}
                    onClick={() => void handleQuickExportContract(selectedContract, 'doc')}
                    className="h-7.5 px-2.5 rounded-lg text-[11.5px] font-medium bg-[var(--bg-surface)] hover:bg-[var(--bg-hover)] text-[var(--text-primary)] border border-[var(--border)] inline-flex items-center gap-1.5 cursor-pointer disabled:opacity-50"
                  >
                    {quickExportKey === `${selectedContract.id}-doc` ? (
                      <Loader2 className="w-3.5 h-3.5 animate-spin" />
                    ) : (
                      <Download className="w-3.5 h-3.5" />
                    )}
                    Xuất .doc
                  </button>
                  <button
                    type="button"
                    disabled={quickExportKey !== null}
                    onClick={() => void handleQuickExportContract(selectedContract, 'pdf')}
                    className="h-7.5 px-3 rounded-lg text-[11.5px] font-semibold bg-rose-600 hover:bg-rose-500 text-white inline-flex items-center gap-1.5 cursor-pointer disabled:opacity-50"
                  >
                    {quickExportKey === `${selectedContract.id}-pdf` ? (
                      <Loader2 className="w-3.5 h-3.5 animate-spin" />
                    ) : (
                      <Download className="w-3.5 h-3.5" />
                    )}
                    Xuất PDF đã ký (.pdf)
                  </button>
                </div>
              </div>
            )}

            {expiringMeters.length > 0 && (
              <div className="p-2.5 rounded-lg bg-[var(--warning-soft)] border border-[var(--warning)]/30 text-[12px]">
                <div className="font-semibold text-[var(--warning-text)] flex items-center gap-1.5 mb-1">
                  <AlertTriangle className="w-3.5 h-3.5" /> Công tơ sắp đến hạn kiểm định (≤ 60 ngày)
                </div>
                <div className="space-y-0.5 text-[var(--text-secondary)]">
                  {expiringMeters.map((m) => (
                    <div key={m.meterId}>
                      • {m.serialNumber} ({m.customerCode} – {m.customerName}): hạn {formatDateOnly(m.calibrationDueDate)} (còn {m.daysRemaining} ngày)
                    </div>
                  ))}
                </div>
              </div>
            )}
          </div>

          <div className="lg:col-span-5 cosmic-panel rounded-xl bg-[var(--bg-surface)] border border-[var(--border)] p-3.5 space-y-2.5">
            <h2 className="text-[13.5px] font-semibold text-[var(--text-primary)]">
              Tạo mới hợp đồng &amp; chia tỷ lệ mục đích (= 100%)
            </h2>
            <div className="grid grid-cols-2 gap-2 text-[12px]">
              <div>
                <label className="block text-[11px] text-[var(--text-muted)] mb-1">Khách hàng</label>
                <select
                  value={contractCustomerId}
                  onChange={(e) => {
                    const cid = Number(e.target.value);
                    setContractCustomerId(cid);
                    const found = customers.find((x) => x.customerId === cid);
                    if (found) setServiceAddress(found.address);
                  }}
                  className="w-full h-8 px-2 rounded-md bg-[var(--bg-input)] border border-[var(--border)]"
                >
                  {customers.map((c) => (
                    <option key={c.customerId} value={c.customerId}>
                      {c.customerCode} – {c.fullName}
                    </option>
                  ))}
                </select>
              </div>
              <div>
                <label className="block text-[11px] text-[var(--text-muted)] mb-1">Số hợp đồng</label>
                <input
                  value={contractNumber}
                  onChange={(e) => setContractNumber(e.target.value)}
                  className="w-full h-8 px-2 rounded-md bg-[var(--bg-input)] border border-[var(--border)]"
                />
              </div>
              <div>
                <label className="block text-[11px] text-[var(--text-muted)] mb-1">Tuyến ghi chỉ số</label>
                <select
                  value={routeId}
                  onChange={(e) => setRouteId(e.target.value === '' ? '' : Number(e.target.value))}
                  className="w-full h-8 px-2 rounded-md bg-[var(--bg-input)] border border-[var(--border)]"
                >
                  {(catalog?.routes ?? []).map((r) => (
                    <option key={r.id} value={r.id}>
                      {r.code} – {r.name}
                    </option>
                  ))}
                </select>
              </div>
              <div>
                <label className="block text-[11px] text-[var(--text-muted)] mb-1">Số hộ / Cấp điện áp</label>
                <div className="flex gap-1.5">
                  <input
                    type="number"
                    min={1}
                    max={50}
                    value={householdCount}
                    onChange={(e) => setHouseholdCount(Number(e.target.value))}
                    className="w-20 h-8 px-2 rounded-md bg-[var(--bg-input)] border border-[var(--border)]"
                  />
                  <select
                    value={voltageLevel}
                    onChange={(e) => setVoltageLevel(e.target.value as VoltageLevel)}
                    className="flex-1 h-8 px-2 rounded-md bg-[var(--bg-input)] border border-[var(--border)]"
                  >
                    <option value="Low">Hạ áp (&lt;1kV)</option>
                    <option value="Medium">Trung áp (6-35kV)</option>
                    <option value="High">Cao áp (&ge;35kV)</option>
                  </select>
                </div>
              </div>
            </div>

            <div className="text-[12px]">
              <label className="block text-[11px] text-[var(--text-muted)] mb-1">Địa chỉ dùng điện</label>
              <input
                value={serviceAddress}
                onChange={(e) => setServiceAddress(e.target.value)}
                className="w-full h-8 px-2 rounded-md bg-[var(--bg-input)] border border-[var(--border)]"
              />
            </div>

            <div className="space-y-1.5 text-[12px]">
              <div className="flex items-center justify-between">
                <span className="text-[11px] text-[var(--text-muted)]">
                  Tỷ lệ mục đích (Tổng hiện tại: <strong className={totalPercent === 100 ? 'text-[var(--success-text)]' : 'text-[var(--danger-text)]'}>{totalPercent}%</strong>)
                </span>
                <button
                  type="button"
                  onClick={() => {
                    const groups = catalog?.tariffGroups ?? [];
                    const nextGrp = groups[purposes.length % Math.max(groups.length, 1)]?.id ?? 1;
                    setPurposes([...purposes, { tariffGroupId: nextGrp, percentage: 0 }]);
                  }}
                  className="text-[11px] text-[var(--accent-text)] inline-flex items-center gap-0.5 cursor-pointer"
                >
                  <Plus className="w-3 h-3" /> Thêm mục đích
                </button>
              </div>
              {purposes.map((p, idx) => (
                <div key={idx} className="flex items-center gap-1.5">
                  <select
                    value={p.tariffGroupId}
                    onChange={(e) => {
                      const next = [...purposes];
                      next[idx].tariffGroupId = Number(e.target.value);
                      setPurposes(next);
                    }}
                    className="flex-1 h-8 px-2 rounded-md bg-[var(--bg-input)] border border-[var(--border)]"
                  >
                    {(catalog?.tariffGroups ?? []).map((g) => (
                      <option key={g.id} value={g.id}>
                        {g.code} – {g.name}
                      </option>
                    ))}
                  </select>
                  <input
                    type="number"
                    min={0}
                    max={100}
                    value={p.percentage}
                    onChange={(e) => {
                      const next = [...purposes];
                      next[idx].percentage = Number(e.target.value);
                      setPurposes(next);
                    }}
                    className="w-20 h-8 px-2 rounded-md bg-[var(--bg-input)] border border-[var(--border)] text-right"
                  />
                  {purposes.length > 1 && (
                    <button
                      type="button"
                      onClick={() => setPurposes(purposes.filter((_, i) => i !== idx))}
                      className="px-2 h-8 rounded-md border border-[var(--border)] text-[var(--danger-text)] cursor-pointer"
                    >
                      ×
                    </button>
                  )}
                </div>
              ))}
            </div>

            {canManageContracts && (
              <button
                type="button"
                onClick={() => void handleSaveContract()}
                className="w-full h-8.5 rounded-lg bg-[var(--accent)] hover:bg-[var(--accent-hover)] text-white text-[12.5px] font-semibold cursor-pointer"
              >
                Lưu hợp đồng đa mục đích
              </button>
            )}
          </div>
        </div>
      )}

      {/* Sub-tab 2: AMR & Anomalies */}
      {subTab === 'amr' && (
        <div className="flex-1 min-h-0 flex flex-col gap-3 cosmic-panel rounded-xl bg-[var(--bg-surface)] border border-[var(--border)] p-3.5">
          <div className="flex flex-wrap items-center justify-between gap-2">
            <div className="text-[12.5px] text-[var(--text-secondary)]">
              Cảnh báo bất thường khi sản lượng biến động <strong>≥ 30%</strong> hoặc bằng <strong>0 kWh</strong>. Hóa đơn bị chặn cho đến khi lập phiếu phúc tra &amp; phê duyệt.
            </div>
            <div className="flex items-center gap-2">
              {(canMeterOps || canBillingOps) && (
                <button
                  type="button"
                  onClick={() => void handleSyncAmr()}
                  className="h-8 px-3 rounded-lg bg-[var(--accent)] text-white text-[12px] font-semibold inline-flex items-center gap-1.5 cursor-pointer"
                >
                  <Activity className="w-3.5 h-3.5" /> Đồng bộ công tơ AMR/AMI
                </button>
              )}
              <button
                type="button"
                onClick={() => void loadAnomalies()}
                className="h-8 px-3 rounded-lg border border-[var(--border)] text-[12px] inline-flex items-center gap-1 cursor-pointer"
              >
                <RefreshCw className={`w-3.5 h-3.5 ${busy ? 'animate-spin' : ''}`} /> Tải lại
              </button>
            </div>
          </div>

          {amrSummary && (
            <div className="p-2.5 rounded-lg bg-[var(--bg-elevated)] border border-[var(--border)] text-[12px]">
              Kết quả đồng bộ AMR: Lưu mới <strong>{amrSummary.savedCount}</strong> · Bất thường <strong>{amrSummary.anomalyCount}</strong> · Bỏ qua idempotent <strong>{amrSummary.skippedCount}</strong>.
            </div>
          )}

          <div className="flex-1 overflow-auto">
            <table className="w-full text-left border-collapse text-[12px]">
              <thead className="bg-[var(--bg-elevated)] text-[11px] uppercase text-[var(--text-muted)]">
                <tr>
                  <th className="py-2 px-3">Khách hàng</th>
                  <th className="py-2 px-3">Công tơ</th>
                  <th className="py-2 px-3 text-right">Chỉ số &amp; SL</th>
                  <th className="py-2 px-3">Lý do cảnh báo</th>
                  <th className="py-2 px-3 text-right">Thao tác phúc tra</th>
                </tr>
              </thead>
              <tbody className="divide-y divide-[var(--border)]">
                {anomalies.length === 0 ? (
                  <tr>
                    <td colSpan={5} className="py-12 text-center text-[var(--text-muted)]">
                      Không có chỉ số bất thường nào chờ duyệt trong kỳ {formatPeriod(year, month)}.
                    </td>
                  </tr>
                ) : (
                  anomalies.map((a) => (
                    <tr key={a.readingId}>
                      <td className="py-2 px-3">
                        <span className="font-mono text-[var(--text-muted)] mr-1">{a.customerCode}</span>
                        <strong>{a.customerName}</strong>
                      </td>
                      <td className="py-2 px-3 font-mono">{a.meterSerialNumber}</td>
                      <td className="py-2 px-3 text-right font-mono">
                        {formatNumber(a.oldIndex)} → {formatNumber(a.newIndex)} ({formatNumber(a.consumptionKwh)} kWh)
                      </td>
                      <td className="py-2 px-3 text-[var(--warning-text)]">{a.anomalyReason}</td>
                      <td className="py-2 px-3 text-right space-x-1.5">
                        {(canMeterOps || canBillingOps) && !a.openTicketId && (
                          <button
                            type="button"
                            onClick={() => void handleCreateInspection(a.readingId)}
                            className="h-7 px-2.5 rounded-md border border-[var(--border)] text-[11.5px] inline-flex items-center gap-1 cursor-pointer"
                          >
                            <Wrench className="w-3 h-3" /> Lập phiếu
                          </button>
                        )}
                        {canManageContracts && (
                          <button
                            type="button"
                            onClick={() => void handleApproveAnomaly(a)}
                            className="h-7 px-2.5 rounded-md bg-[var(--success)] text-white text-[11.5px] inline-flex items-center gap-1 cursor-pointer"
                          >
                            <CheckCircle2 className="w-3 h-3" /> Phê duyệt
                          </button>
                        )}
                      </td>
                    </tr>
                  ))
                )}
              </tbody>
            </table>
          </div>
        </div>
      )}

      {/* Sub-tab 3: E-Invoice CQT & VietQR */}
      {subTab === 'einvoice' && (
        <div className="flex-1 min-h-0 flex flex-col gap-3 overflow-auto">
          <div className="cosmic-panel rounded-xl bg-[var(--bg-surface)] border border-[var(--border)] p-3 flex flex-wrap items-center justify-between gap-2">
            <div className="flex flex-wrap items-center gap-2">
              {canBillingOps && (
                <>
                  <button
                    type="button"
                    onClick={() => void handleRunDraft()}
                    className="h-8 px-3 rounded-lg bg-[var(--bg-elevated)] border border-[var(--border)] text-[12px] font-medium cursor-pointer"
                  >
                    1. Chạy tính nháp kỳ
                  </button>
                  <label className="inline-flex items-center gap-1.5 text-[11.5px] text-[var(--text-secondary)] px-2">
                    <input
                      type="checkbox"
                      checked={simulateTaxFail}
                      onChange={(e) => setSimulateTaxFail(e.target.checked)}
                    />
                    Giả lập CQT timeout (#1)
                  </label>
                  <button
                    type="button"
                    onClick={() => void handlePublishCqt()}
                    className="h-8 px-3 rounded-lg bg-[var(--accent)] text-white text-[12px] font-semibold inline-flex items-center gap-1 cursor-pointer"
                  >
                    <Send className="w-3.5 h-3.5" /> 2. Phát hành CQT
                  </button>
                  <button
                    type="button"
                    onClick={() => void handleRetryTax()}
                    className="h-8 px-3 rounded-lg border border-[var(--border)] text-[12px] cursor-pointer"
                  >
                    3. Retry cấp mã CQT
                  </button>
                </>
              )}
              {canCashierOps && (
                <button
                  type="button"
                  onClick={() => void handleReconcileSample()}
                  className="h-8 px-3 rounded-lg border border-[var(--border)] text-[12px] cursor-pointer"
                >
                  Đối soát sao kê NH
                </button>
              )}
            </div>
            <button
              type="button"
              onClick={() => void loadInvoicesData()}
              className="h-8 px-2.5 rounded-lg border border-[var(--border)] text-[12px] inline-flex items-center gap-1 cursor-pointer"
            >
              <RefreshCw className={`w-3.5 h-3.5 ${busy ? 'animate-spin' : ''}`} />
            </button>
          </div>

          {activeQr && (
            <div className="p-3 rounded-xl bg-[var(--accent-soft)] border border-[var(--accent)]/40 flex flex-wrap items-center justify-between gap-3 text-[12.5px]">
              <div className="flex items-center gap-3">
                {activeQr.qrImageUrl && (
                  <img
                    src={activeQr.qrImageUrl}
                    alt="VietQR TPBank"
                    className="w-20 h-20 rounded-lg bg-white p-1 border border-[var(--border)] object-contain shrink-0"
                  />
                )}
                <div className="space-y-0.5">
                  <div>
                    <strong>VietQR động – {activeQr.invoiceNumber}</strong>: Số tiền <strong className="font-mono">{formatVnd(activeQr.amountVnd)}</strong> · Mã tham chiếu <code>{activeQr.bankReferenceCode}</code>
                  </div>
                  <div className="text-[11.5px] text-[var(--text-secondary)]">
                    Ngân hàng: <strong>{activeQr.bankName || 'TPBank'}</strong> · STK: <code className="font-semibold">{activeQr.accountNumber || '10007032005'}</code> · Nội dung: <code>{activeQr.transferContent}</code>
                  </div>
                </div>
              </div>
              <div className="flex gap-2">
                <button
                  type="button"
                  onClick={() => void handleVerifyVietQr(activeQr.invoiceId)}
                  className="h-8 px-3 rounded-lg bg-[var(--success)] text-white text-[12px] font-semibold cursor-pointer"
                >
                  Kiểm tra giao dịch SePay
                </button>
                <button
                  type="button"
                  onClick={() => setActiveQr(null)}
                  className="h-8 px-2.5 rounded-lg border border-[var(--border)] text-[12px] cursor-pointer"
                >
                  Đóng
                </button>
              </div>
            </div>
          )}

          {reconcileResult && (
            <div className="p-2.5 rounded-lg bg-[var(--bg-elevated)] border border-[var(--border)] text-[12px]">
              Kết quả đối soát sao kê: Khớp <strong>{reconcileResult.matchedCount}</strong> · Lệch tiền <strong>{reconcileResult.mismatchCount}</strong> · Chưa khớp <strong>{reconcileResult.unmatchedCount}</strong>.
            </div>
          )}

          <div className="flex-1 min-h-[220px] cosmic-panel rounded-xl bg-[var(--bg-surface)] border border-[var(--border)] overflow-auto">
            <table className="w-full text-left border-collapse text-[12px]">
              <thead className="bg-[var(--bg-elevated)] text-[11px] uppercase text-[var(--text-muted)]">
                <tr>
                  <th className="py-2 px-3">Số HĐ</th>
                  <th className="py-2 px-3">Khách hàng</th>
                  <th className="py-2 px-3 text-right">kWh</th>
                  <th className="py-2 px-3 text-right">Tổng tiền</th>
                  <th className="py-2 px-3">Trạng thái</th>
                  <th className="py-2 px-3 text-right">Thao tác NĐ 123 &amp; QR</th>
                </tr>
              </thead>
              <tbody className="divide-y divide-[var(--border)]">
                {invoices.map((inv) => (
                  <tr key={inv.readingId}>
                    <td className="py-2 px-3 font-mono font-semibold">{inv.invoiceNumber || 'Chưa lập HĐ'}</td>
                    <td className="py-2 px-3">
                      <span className="font-mono text-[var(--text-muted)] mr-1">{inv.customerCode}</span>
                      {inv.customerName}
                    </td>
                    <td className="py-2 px-3 text-right font-mono">{formatNumber(inv.consumptionKwh)}</td>
                    <td className="py-2 px-3 text-right font-mono font-semibold">{formatVnd(inv.totalVnd ?? 0)}</td>
                    <td className="py-2 px-3">{inv.isPaid ? 'Đã thu' : inv.invoiceId ? 'Chưa thu' : 'Chưa phát hành'}</td>
                    <td className="py-2 px-3 text-right space-x-1.5">
                      {inv.invoiceId && (
                        <>
                          <button
                            type="button"
                            onClick={() => void handleViewXml(inv.invoiceId!)}
                            className="h-7 px-2 rounded-md border border-[var(--border)] text-[11px] inline-flex items-center gap-1 cursor-pointer"
                          >
                            <FileCode2 className="w-3 h-3" /> XML
                          </button>
                          {!inv.isPaid && canBillingOps && (
                            <button type="button" className="h-7 px-2 border rounded-md text-[11px]"
                              onClick={async () => {
                                try {
                                  await invoke('cutoffs.propose', { invoiceId: inv.invoiceId });
                                  onToast({ kind: 'success', message: 'Đã gửi đề xuất ngừng cấp điện để duyệt.' });
                                } catch (err) {
                                  onToast({ kind: 'error', message: err instanceof Error ? err.message : String(err) });
                                }
                              }}>Đề xuất ngừng cấp</button>
                          )}
                          {!inv.isPaid && (
                            <button
                              type="button"
                              onClick={() => void handleCreateQr(inv.invoiceId!)}
                              className="h-7 px-2 rounded-md bg-[var(--accent)] text-white text-[11px] inline-flex items-center gap-1 cursor-pointer"
                            >
                              <QrCode className="w-3 h-3" /> VietQR
                            </button>
                          )}
                        </>
                      )}
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>

          {xmlPreview && (
            <div className="cosmic-panel rounded-xl bg-[var(--bg-surface)] border border-[var(--border)] p-3">
              <div className="flex justify-between items-center mb-1.5">
                <strong className="text-[12px]">Nội dung XML NĐ 123/TT78</strong>
                <button type="button" onClick={() => setXmlPreview(null)} className="text-[11px] underline cursor-pointer">
                  Đóng
                </button>
              </div>
              <pre className="text-[11px] font-mono max-h-40 overflow-auto p-2 rounded bg-[var(--bg-elevated)]">{xmlPreview}</pre>
            </div>
          )}
        </div>
      )}

      {/* Sub-tab 4: Cutoffs, Notifications & Portal Requests */}
      {subTab === 'cutoffs' && (
        <div className="flex-1 min-h-0 grid grid-cols-1 lg:grid-cols-12 gap-3.5 overflow-auto">
          <div className="lg:col-span-7 cosmic-panel rounded-xl bg-[var(--bg-surface)] border border-[var(--border)] p-3.5 flex flex-col gap-2.5">
            <div className="flex flex-wrap items-center justify-between gap-2">
              <h2 className="text-[13.5px] font-semibold">Lệnh ngừng / đóng điện trở lại ({cutoffs.length})</h2>
              <div className="flex gap-1.5">
                {(canCashierOps || canBillingOps) && (
                  <button
                    type="button"
                    onClick={() => void handleScanOverdue()}
                    className="h-7 px-2.5 rounded-md bg-[var(--warning)] text-white text-[11.5px] font-medium inline-flex items-center gap-1 cursor-pointer"
                  >
                    <ShieldAlert className="w-3 h-3" /> Quét quá hạn &amp; Nhắc nợ
                  </button>
                )}
                <button
                  type="button"
                  onClick={() => void loadCutoffsAndPortal()}
                  className="h-7 px-2.5 rounded-md border border-[var(--border)] text-[11.5px] cursor-pointer"
                >
                  Làm mới
                </button>
              </div>
            </div>

            <div className="overflow-auto max-h-[300px]">
              <table className="w-full text-left border-collapse text-[12px]">
                <thead className="bg-[var(--bg-elevated)] text-[11px] uppercase text-[var(--text-muted)]">
                  <tr>
                    <th className="py-2 px-2">Mã lệnh</th>
                    <th className="py-2 px-2">Khách hàng / HĐ</th>
                    <th className="py-2 px-2">Trạng thái</th>
                    <th className="py-2 px-2 text-right">Xử lý</th>
                  </tr>
                </thead>
                <tbody className="divide-y divide-[var(--border)]">
                  {cutoffs.map((o) => (
                    <tr key={o.id}>
                      <td className="py-2 px-2 font-mono font-semibold">{o.orderCode}</td>
                      <td className="py-2 px-2">
                        {o.customerCode} – {o.customerName} ({o.invoiceNumber})
                      </td>
                      <td className="py-2 px-2 font-mono">{o.status}</td>
                      <td className="py-2 px-2 text-right space-x-1">
                        {o.orderType === 'Cutoff' && o.status === 'Proposed' && canApproveDirector && (
                          <button
                            type="button"
                            onClick={() => void handleCutoffAction('cutoffs.approve', o.id)}
                            className="h-6 px-2 rounded bg-[var(--accent)] text-white text-[11px] cursor-pointer"
                          >
                            GĐ Duyệt
                          </button>
                        )}
                        {o.orderType === 'Cutoff' && o.status === 'Notified24h' && canMeterOps && (
                          <>
                            <input
                              placeholder="Mã niêm"
                              value={sealInputs[o.id] ?? ''}
                              onChange={(e) => setSealInputs({ ...sealInputs, [o.id]: e.target.value })}
                              className="w-20 h-6 px-1.5 rounded border border-[var(--border)] bg-[var(--bg-input)] text-[11px]"
                            />
                            <button
                              type="button"
                              disabled={!o.approvedAt || Date.now() - Date.parse(o.approvedAt) < 86400000 || !sealInputs[o.id]?.trim()}
                              title="Chỉ cắt sau 24 giờ thông báo và có mã niêm"
                              onClick={() => void handleCutoffAction('cutoffs.execute', o.id)}
                              className="h-6 px-2 rounded bg-[var(--danger)] text-white text-[11px] cursor-pointer"
                            >
                              Cắt điện
                            </button>
                          </>
                        )}
                        {o.orderType === 'Reconnect' && o.status === 'Approved' && canMeterOps && (
                          <button
                            type="button"
                            onClick={() => void handleCutoffAction('cutoffs.reconnect', o.id)}
                            className="h-6 px-2 rounded bg-[var(--success)] text-white text-[11px] cursor-pointer"
                          >
                            Đóng điện
                          </button>
                        )}
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>

            <h3 className="text-[12.5px] font-semibold mt-1">Nhật ký thông báo Zalo OA / SMS ({notifications.length})</h3>
            <div className="overflow-auto max-h-[170px] space-y-1 text-[11.5px]">
              {notifications.map((n) => (
                <div key={n.id} className="p-2 rounded bg-[var(--bg-elevated)] border border-[var(--border)]">
                  <strong>[{n.channel}]</strong> {n.title} → <code>{n.recipient}</code> · <span className="text-[var(--text-muted)]">{formatDateTime(n.sentAt)}</span>
                  <div className="text-[var(--text-secondary)]">{n.content}</div>
                </div>
              ))}
            </div>
          </div>

          <div className="lg:col-span-5 cosmic-panel rounded-xl bg-[var(--bg-surface)] border border-[var(--border)] p-3.5 flex flex-col gap-2">
            <h2 className="text-[13.5px] font-semibold">Yêu cầu từ Cổng Khách Hàng ({portalRequests.length})</h2>
            <div className="overflow-auto flex-1 space-y-2 text-[12px]">
              {portalRequests.length === 0 ? (
                <div className="py-10 text-center text-[var(--text-muted)]">
                  Chưa có yêu cầu cấp điện / khiếu nại mới từ khách hàng.
                </div>
              ) : (
                portalRequests.map((r) => (
                  <div key={r.id} className="p-2.5 rounded-lg bg-[var(--bg-elevated)] border border-[var(--border)] space-y-1.5">
                    <div className="flex justify-between font-semibold">
                      <span>{r.requestCode} · {r.applicantName} ({r.phone})</span>
                      <span className="font-mono text-[11px]">{r.status}</span>
                    </div>
                    <div className="text-[var(--text-secondary)]">{r.description}</div>
                    {r.status !== 'Resolved' && canManageContracts ? (
                      <div className="flex gap-1.5">
                        <input
                          placeholder="Nội dung phản hồi khách hàng..."
                          value={replyInputs[r.id] ?? ''}
                          onChange={(e) => setReplyInputs({ ...replyInputs, [r.id]: e.target.value })}
                          className="flex-1 h-7 px-2 rounded border border-[var(--border)] bg-[var(--bg-input)] text-[11.5px]"
                        />
                        <button
                          type="button"
                          onClick={() => void handleResolveRequest(r.id)}
                          className="h-7 px-2.5 rounded bg-[var(--accent)] text-white text-[11.5px] cursor-pointer"
                        >
                          Xử lý xong
                        </button>
                      </div>
                    ) : (
                      r.responseNote && <div className="text-[var(--success-text)] text-[11.5px]">Phản hồi: {r.responseNote}</div>
                    )}
                  </div>
                ))
              )}
            </div>
          </div>
        </div>
      )}

      <ContractExportModal
        open={contractExportTarget !== null}
        customerId={contractExportTarget?.customerId ?? null}
        contractId={contractExportTarget?.contractId ?? null}
        isNewlyRegistered={contractExportTarget?.isNewlyRegistered ?? false}
        onClose={() => setContractExportTarget(null)}
        onToast={onToast}
      />
    </div>
  );
};
