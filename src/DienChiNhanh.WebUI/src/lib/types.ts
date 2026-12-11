export type TabKey =
  | 'dashboard'
  | 'customers'
  | 'readings'
  | 'tariffs'
  | 'invoices'
  | 'operations'
  | 'reports'
  | 'admin';

export type ThemeMode = 'cosmic' | 'dark' | 'light';

export type WallpaperPosition = 'center' | 'top' | 'bottom';

export interface ThemeConfig {
  mode: ThemeMode;
  presetId: string;
  customWallpaperUrl: string;
  hasCustomImage: boolean;
  wallpaperPosition: WallpaperPosition;
  overlayOpacity: number;
  glassOpacity: number;
  glassBlur: number;
  goldCyanBorder: boolean;
}

export type UserRole =
  | 'Admin'
  | 'MeterReader'
  | 'BillingClerk'
  | 'Cashier'
  | 'BranchDirector'
  | 'Customer';

export type CustomerType = 'Household' | 'Business';

export type PaymentMethod = 'Cash' | 'BankTransfer' | 'EWallet' | 'AutoDebit';

export interface UserDto {
  id: number;
  username: string;
  fullName: string;
  role: UserRole;
  isActive: boolean;
  createdAt: string;
  customerId?: number | null;
  customerCode?: string | null;
  customerName?: string | null;
  currentPassword?: string | null;
}

export interface AuditLogDto {
  id: number;
  timestamp: string;
  username: string;
  actorFullName: string;
  actorRole: string;
  action: string;
  entityType: string;
  entityKey: string;
  summary: string;
}

export interface MeterReplacementDto {
  id: number;
  customerId: number;
  customerCode: string;
  customerName: string;
  oldMeterId: number;
  oldMeterSerial: string;
  newMeterId: number;
  newMeterSerial: string;
  periodYear: number;
  periodMonth: number;
  oldMeterStartIndex: number;
  oldMeterFinalIndex: number;
  oldMeterKwh: number;
  newMeterInitialIndex: number;
  reason: string;
  replacedAt: string;
}

export interface ReadingImportErrorDto {
  lineNumber: number;
  identifier: string;
  message: string;
}

export interface ReadingImportResultDto {
  cancelled?: boolean;
  filePath?: string;
  importedCount: number;
  skippedCount: number;
  errors: ReadingImportErrorDto[];
}

export interface CustomerMeterDto {
  customerId: number;
  customerCode: string;
  fullName: string;
  address: string;
  customerIsActive: boolean;
  meterId: number;
  meterSerialNumber: string;
  startYear: number;
  startMonth: number;
  initialIndex: number;
  meterIsActive: boolean;
  hasReadingHistory: boolean;
  customerType: CustomerType;
  customerRowVersion?: string | null;
  linkedUsername?: string | null;
  cccdMst?: string;
  phone?: string;
  email?: string;
  contractId?: number | null;
  contractNumber?: string | null;
  householdCount?: number;
}

export interface SaveCustomerMeterRequest {
  customerId: number | null;
  meterId: number | null;
  customerCode: string;
  fullName: string;
  address: string;
  meterSerialNumber: string;
  startYear: number;
  startMonth: number;
  initialIndex: number;
  customerType: CustomerType;
  customerRowVersion?: string | null;
  accountUsername?: string | null;
  accountPassword?: string | null;
  requireCustomerAccount?: boolean;
  cccdMst?: string | null;
  phone?: string | null;
  email?: string | null;
  householdCount?: number | null;
  contractNumber?: string | null;
}

export type ReadingStatus = 'Draft' | 'Issued';

export interface ReadingEntryDto {
  meterId: number;
  customerId: number;
  customerCode: string;
  customerName: string;
  customerAddress: string;
  meterSerialNumber: string;
  startYear: number;
  startMonth: number;
  readingId: number | null;
  oldIndex: number | null;
  newIndex: number | null;
  consumptionKwh: number | null;
  status: ReadingStatus | null;
  invoiceId: number | null;
  blockingReason: string | null;
  carryoverKwh: number;
  customerType: CustomerType;
  rowVersion?: string | null;
}

export interface SaveDraftReadingResult {
  readingId: number;
  meterId: number;
  oldIndex: number;
  newIndex: number;
  carryoverKwh: number;
  consumptionKwh: number;
  status: ReadingStatus;
  rowVersion?: string | null;
}

export interface TariffTierSpec {
  tierOrder: number;
  upperBoundKwh: number | null;
  unitPriceVnd: number;
}

export interface TariffVersionDto {
  id: number;
  effectiveFrom: string; // YYYY-MM-DD
  sourceLabel: string;
  vatBasisPoints: number;
  isLocked: boolean;
  tiers: TariffTierSpec[];
  customerType: CustomerType;
  rowVersion?: string | null;
}

export interface SaveTariffVersionRequest {
  id: number | null;
  effectiveYear: number;
  effectiveMonth: number;
  sourceLabel: string;
  vatBasisPoints: number;
  tiers: TariffTierSpec[];
  customerType: CustomerType;
  rowVersion?: string | null;
}

export type InvoiceListFilter = 'All' | 'DraftOnly' | 'UnpaidOnly' | 'PaidOnly';

export interface InvoiceListItemDto {
  invoiceId: number | null;
  readingId: number;
  meterId: number;
  invoiceNumber: string | null;
  periodYear: number;
  periodMonth: number;
  customerCode: string;
  customerName: string;
  meterSerialNumber: string;
  oldIndex: number;
  newIndex: number;
  consumptionKwh: number;
  totalVnd: number | null;
  readingStatus: ReadingStatus;
  isPaid: boolean;
  issuedAt: string | null;
  paidAt: string | null;
  customerType: CustomerType;
}

export interface InvoiceLineCalculation {
  tierOrder: number;
  tierDescription: string;
  fromKwh: number;
  toKwh: number | null;
  kwh: number;
  unitPriceVnd: number;
  lineAmountVnd: number;
}

export interface BillingCalculationResult {
  consumptionKwh: number;
  subtotalVnd: number;
  vatBasisPoints: number;
  vatAmountVnd: number;
  totalVnd: number;
  lines: InvoiceLineCalculation[];
}

export interface InvoicePreviewDto {
  readingId: number;
  meterId: number;
  periodYear: number;
  periodMonth: number;
  customerCode: string;
  customerName: string;
  customerAddress: string;
  meterSerialNumber: string;
  oldIndex: number;
  newIndex: number;
  consumptionKwh: number;
  tariffVersionId: number;
  tariffEffectiveFrom: string;
  tariffSourceLabel: string;
  calculation: BillingCalculationResult;
  carryoverKwh: number;
  customerType: CustomerType;
}

export interface InvoiceLineDetailDto {
  tierOrder: number;
  tierDescription: string;
  fromKwh: number;
  toKwh: number | null;
  kwh: number;
  unitPriceVnd: number;
  lineAmountVnd: number;
}

export interface InvoiceDetailDto {
  invoiceId: number;
  invoiceNumber: string;
  meterReadingId: number;
  meterId: number;
  periodYear: number;
  periodMonth: number;
  customerCodeSnapshot: string;
  customerNameSnapshot: string;
  customerAddressSnapshot: string;
  meterSerialSnapshot: string;
  tariffSourceSnapshot: string;
  oldIndex: number;
  newIndex: number;
  consumptionKwh: number;
  subtotalVnd: number;
  vatBasisPoints: number;
  vatAmountVnd: number;
  totalVnd: number;
  issuedAt: string;
  isPaid: boolean;
  paidAt: string | null;
  paidAmountVnd: number | null;
  lines: InvoiceLineDetailDto[];
  carryoverKwh: number;
  customerTypeSnapshot: CustomerType;
  paymentMethod: PaymentMethod | null;
  paymentNote: string | null;
  invoiceSeries?: string;
  taxAuthorityCode?: string | null;
  dueDate?: string | null;
  invoiceStatus?: string | null;
  signedAt?: string | null;
  bankReferenceCode?: string | null;
}

export interface PaidInvoiceHistoryItemDto {
  invoiceId: number;
  invoiceNumber: string;
  periodYear: number;
  periodMonth: number;
  customerCode: string;
  customerName: string;
  customerAddress: string;
  meterSerialNumber: string;
  oldIndex: number;
  newIndex: number;
  consumptionKwh: number;
  subtotalVnd: number;
  vatAmountVnd: number;
  totalVnd: number;
  paidAmountVnd: number;
  issuedAt: string;
  paidAt: string;
  paymentMethod: PaymentMethod;
  bankReferenceCode?: string | null;
  paymentNote?: string | null;
}

export interface PaymentResultDto {
  paymentId: number;
  invoiceId: number;
  invoiceNumber: string;
  amountVnd: number;
  paidAt: string;
  paymentMethod: PaymentMethod;
}

export type PeriodReportFilter = 'All' | 'Paid' | 'Unpaid';

export interface PeriodReportRowDto {
  invoiceId: number;
  invoiceNumber: string;
  customerCode: string;
  customerName: string;
  meterSerialNumber: string;
  oldIndex: number;
  newIndex: number;
  consumptionKwh: number;
  totalVnd: number;
  isPaid: boolean;
  paidAmountVnd: number;
  paidAt: string | null;
  issuedAt: string;
}

export interface PeriodReportDto {
  year: number;
  month: number;
  totalKwh: number;
  totalReceivableVnd: number;
  totalCollectedVnd: number;
  totalRemainingVnd: number;
  invoiceCount: number;
  paidCount: number;
  unpaidCount: number;
  rows: PeriodReportRowDto[];
}

export type ConnectionMode = 'DirectSql' | 'ApiServer';

export interface AppInfoDto {
  version: string;
  connectionMode: ConnectionMode;
  apiBaseUrl: string;
  signalRConnected: boolean;
  server: string;
  database: string;
  useWindowsAuth: boolean;
  initializing: boolean;
  connected: boolean;
  connectionError: string | null;
  configPath: string;
}

export interface DataChangedPayload {
  topic: string;
  summary: string;
  actor: string;
  changedAtUtc: string;
}

export interface MonthlyTrendPointDto {
  year: number;
  month: number;
  label: string;
  totalKwh: number;
  receivableVnd: number;
  collectedVnd: number;
  invoiceCount: number;
}

export interface DashboardAlertDto {
  kind: string;
  severity: 'info' | 'warning' | 'danger';
  title: string;
  description: string;
  customerCode: string | null;
  targetTab: TabKey;
  readingId: number | null;
  invoiceId: number | null;
}

export interface TopConsumerDto {
  customerCode: string;
  customerName: string;
  consumptionKwh: number;
  totalVnd: number | null;
  isIssued: boolean;
  isPaid: boolean;
}

export interface DashboardOverviewDto {
  year: number;
  month: number;
  activeCustomerCount: number;
  activeMeterCount: number;
  recordedReadingCount: number;
  draftReadingCount: number;
  issuedInvoiceCount: number;
  paidInvoiceCount: number;
  unpaidInvoiceCount: number;
  totalKwh: number;
  totalReceivableVnd: number;
  totalCollectedVnd: number;
  totalRemainingVnd: number;
  monthlyTrend: MonthlyTrendPointDto[];
  alerts: DashboardAlertDto[];
  topConsumers: TopConsumerDto[];
}

export interface BatchIssueResultDto {
  issuedCount: number;
  failedCount: number;
  totalIssuedVnd: number;
  errors: string[];
}

export interface ExportCsvResult {
  saved: boolean;
  filePath?: string | null;
}

export interface DbConnectionSettings {
  connectionMode: ConnectionMode;
  apiBaseUrl: string;
  server: string;
  database: string;
  useWindowsAuth: boolean;
  username: string;
  password: string;
  trustServerCertificate: boolean;
}

export interface DbTestResult {
  serverVersion: string;
  databaseExists: boolean;
}

export interface ToastItem {
  id: string;
  kind: 'success' | 'error' | 'info';
  title?: string;
  message: string;
}

export interface InvoiceFocusNav {
  year: number;
  month: number;
  readingId: number;
}

export interface MeterOcrResult {
  detectedIndex: number | null;
  confidence: number;
  engineMode: string;
  rawText: string;
  anomalyWarning?: string | null;
  isSuspicious: boolean;
  explanation: string;
}

export interface PickAndOcrResponse {
  cancelled: boolean;
  fileName?: string;
  previewDataUrl?: string;
  result?: MeterOcrResult;
}

export interface DeleteMeterResultDto {
  meterId: number;
  customerId: number;
  customerCode: string;
  meterSerialNumber: string;
  customerAlsoDeleted: boolean;
  message: string;
}

export interface AppVersionCheckResult {
  currentVersion: string;
  latestVersion: string;
  hasUpdate: boolean;
  releaseUrl: string;
  releaseName?: string | null;
  releaseNotes?: string | null;
  downloadUrl?: string | null;
  downloadAssetName?: string | null;
  checksumUrl?: string | null;
  publishedAt?: string | null;
  downloadSizeBytes?: number | null;
}

export interface AppUpdateProgressDto {
  stage: 'downloading' | 'verifying' | 'applying' | 'completed' | string;
  percent: number;
  downloadedBytes: number;
  totalBytes: number;
  message: string;
}

export interface AppDownloadUpdateResult {
  filePath: string;
  fileName: string;
  sha256: string;
  checksumVerified: boolean;
  launched: boolean;
  willRestart?: boolean;
  selfReplaceScheduled?: boolean;
  message?: string;
}

// === Stage 5: Electricity bill ProMax ===

export type VoltageLevel = 'Low' | 'Medium' | 'High' | 'ExtraHigh';
export type ContractStatus = 'Active' | 'SuspendedForDebt' | 'Terminated';
export type TariffPricingMode = 'Tiered' | 'ThreeTimeSlot' | 'Flat';
export type ReadingApprovalStatus = 'New' | 'AnomalyWarning' | 'Approved';
export type InvoiceKind = 'Original' | 'Adjustment' | 'Replacement';
export type CutoffOrderStatus =
  | 'Proposed'
  | 'Approved'
  | 'Notified24h'
  | 'Executed'
  | 'CancelledPaid'
  | 'Reconnected';
export type CustomerRequestStatus = 'Open' | 'InProgress' | 'Resolved';

export interface SubstationDto {
  id: number;
  code: string;
  name: string;
  area: string;
  capacityKva: number;
  isActive: boolean;
}

export interface ReadingRouteDto {
  id: number;
  code: string;
  name: string;
  substationId: number;
  substationCode: string;
  assignedReaderUsername: string;
  standardReadingDay: number;
  isActive: boolean;
}

export interface TariffGroupDto {
  id: number;
  code: string;
  name: string;
  pricingMode: TariffPricingMode;
  legacyCustomerType: CustomerType;
}

export interface CatalogOverviewDto {
  substations: SubstationDto[];
  routes: ReadingRouteDto[];
  tariffGroups: TariffGroupDto[];
}

export interface ContractPurposeDto {
  tariffGroupId: number;
  tariffGroupCode: string;
  tariffGroupName: string;
  pricingMode: TariffPricingMode;
  percentage: number;
}

export interface ContractDto {
  id: number;
  customerId: number;
  customerCode: string;
  customerName: string;
  contractNumber: string;
  readingRouteId?: number | null;
  readingRouteCode?: string | null;
  householdCount: number;
  voltageLevel: VoltageLevel;
  status: ContractStatus;
  signedDate: string;
  serviceAddress: string;
  purposes: ContractPurposeDto[];
  activeMeterCount: number;
}

export interface ExpiringMeterDto {
  meterId: number;
  serialNumber: string;
  customerCode: string;
  customerName: string;
  calibrationDueDate: string;
  daysRemaining: number;
}

export interface AnomalyReadingDto {
  readingId: number;
  meterId: number;
  customerCode: string;
  customerName: string;
  meterSerialNumber: string;
  year: number;
  month: number;
  oldIndex: number;
  newIndex: number;
  consumptionKwh: number;
  deviationPercent?: number | null;
  anomalyReason: string;
  photoUrl: string;
  approvalStatus: ReadingApprovalStatus;
  openTicketId?: number | null;
}

export interface BatchReadingSyncResult {
  savedCount: number;
  anomalyCount: number;
  skippedCount: number;
  readingIds: number[];
  errors: string[];
}

export interface InspectionTicketDto {
  id: number;
  meterReadingId: number;
  ticketCode: string;
  customerCode: string;
  customerName: string;
  reason: string;
  assignedTo: string;
  fieldFindings: string;
  confirmedIndex?: number | null;
  evidencePhotoUrl: string;
  status: string;
  createdAt: string;
  resolvedAt?: string | null;
  resolvedBy: string;
}

export interface DraftBillingResultDto {
  createdCount: number;
  skippedCount: number;
  totalDraftVnd: number;
  invoiceIds: number[];
  warnings: string[];
}

export interface PublishEInvoicesResultDto {
  publishedCount: number;
  pendingTaxCodeCount: number;
  totalPublishedVnd: number;
  taxCodes: string[];
  errors: string[];
}

export interface CreateVietQrResponse {
  invoiceId: number;
  invoiceNumber: string;
  customerCode: string;
  amountVnd: number;
  bankReferenceCode: string;
  transferContent: string;
  qrPayload: string;
  bankId?: string;
  bankName?: string;
  accountNumber?: string;
  qrImageUrl?: string;
  accountHolderName?: string;
}

export interface SePayVerifyResultDto {
  paid: boolean;
  alreadyPaid: boolean;
  status: string;
  message: string;
  invoiceId: number;
  invoiceNumber: string;
  paymentId?: number | null;
  bankReferenceCode?: string | null;
  matchedAmountVnd?: number | null;
  matchedContent?: string | null;
  transactionDate?: string | null;
  autoReconnectTriggered: boolean;
  checkedTransactionCount: number;
}

export interface SePaySettingsViewDto {
  hasApiToken: boolean;
  maskedApiToken: string;
  bankId: string;
  bankName: string;
  accountNumber: string;
  accountHolderName: string;
  hasWebhookApiKey: boolean;
  maskedWebhookApiKey: string;
  configPath: string;
}

export interface SePayTestConnectionResultDto {
  success: boolean;
  message: string;
  bankAccountCount: number;
  matchedAccountNumber?: string | null;
  matchedAccountHolder?: string | null;
  matchedBankName?: string | null;
}

export interface WebhookProcessResult {
  statusCode: number;
  status: string;
  message: string;
  invoiceId: number;
  paymentId?: number | null;
  autoReconnectTriggered: boolean;
}

export interface ReconciliationItemDto {
  bankReferenceCode: string;
  invoiceNumber: string;
  statementAmountVnd: number;
  systemAmountVnd?: number | null;
  matchStatus: string;
}

export interface ReconciliationResultDto {
  matchedCount: number;
  mismatchCount: number;
  unmatchedCount: number;
  items: ReconciliationItemDto[];
}

export interface OverdueScanResultDto {
  markedOverdueCount: number;
  reminder1SentCount: number;
  reminder2SentCount: number;
}

export interface CutoffOrderDto {
  id: number;
  invoiceId: number;
  invoiceNumber: string;
  contractId?: number | null;
  customerCode: string;
  customerName: string;
  orderCode: string;
  orderType: string;
  status: CutoffOrderStatus;
  proposedBy: string;
  approvedBy: string;
  approvedAt?: string | null;
  executedBy: string;
  executedAt?: string | null;
  sealCode: string;
  note: string;
  createdAt: string;
}

export interface ExecuteCutoffResultDto {
  cutoffOrderId: number;
  finalStatus: CutoffOrderStatus;
  cancelledDueToPayment: boolean;
  message: string;
}

export interface DebtAgingBucketDto {
  bucketLabel: string;
  invoiceCount: number;
  totalVnd: number;
}

export interface VatAndDebtAgingReportDto {
  year: number;
  month: number;
  totalKwh: number;
  totalSubtotalVnd: number;
  totalVatVnd: number;
  totalReceivableVnd: number;
  totalCollectedVnd: number;
  totalRemainingVnd: number;
  agingBuckets: DebtAgingBucketDto[];
}

export interface NotificationLogDto {
  id: number;
  customerId: number;
  invoiceId?: number | null;
  channel: string;
  notificationType: string;
  recipient: string;
  title: string;
  content: string;
  status: string;
  sentAt: string;
}

export interface CustomerRequestDto {
  id: number;
  customerId?: number | null;
  requestCode: string;
  requestType: string;
  applicantName: string;
  phone: string;
  address: string;
  description: string;
  status: CustomerRequestStatus;
  responseNote: string;
  createdAt: string;
  resolvedAt?: string | null;
}

export interface ContractPurposeItem {
  code: string;
  name: string;
  percentage: number;
}

export interface ContractDocumentData {
  contractId?: number | null;
  contractNumber: string;
  signedDate: string;
  statusLabel: string;
  customerId: number;
  customerCode: string;
  customerFullName: string;
  cccdMst: string;
  phone: string;
  email: string;
  serviceAddress: string;
  customerType: CustomerType;
  householdCount: number;
  voltageLevel: VoltageLevel;
  meterSerialNumber: string;
  startYear: number;
  startMonth: number;
  initialIndex: number;
  dialDigits: number;
  multiplier: number;
  sealCode: string;
  readingRouteCode?: string | null;
  readingRouteName?: string | null;
  substationName?: string | null;
  linkedUsername?: string | null;
  purposes: ContractPurposeItem[];
  electronicContractCode: string;
  digitalSignatureHash: string;
  signedAtUtc: string;
  providerName: string;
  providerRepresentative: string;
  providerTaxCode: string;
  providerAddress: string;
  bankAccountInfo: string;
  hotline: string;
}

export interface ContractDocumentBundleDto {
  document: ContractDocumentData;
  electronicHtml: string;
  electronicXml: string;
}

export interface ContractExportResultDto {
  saved?: boolean;
  cancelled?: boolean;
  fallbackPreviewOpened?: boolean;
  filePath?: string | null;
  format?: string;
  message?: string;
}
