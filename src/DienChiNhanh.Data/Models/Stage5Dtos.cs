using System.Text.Json.Serialization;
using DienChiNhanh.Core.Contracts;
using DienChiNhanh.Core.Entities;

namespace DienChiNhanh.Data.Models;

public sealed record SubstationDto(
    int Id,
    string Code,
    string Name,
    string Area,
    int CapacityKva,
    bool IsActive);

public sealed record ReadingRouteDto(
    int Id,
    string Code,
    string Name,
    int SubstationId,
    string SubstationCode,
    string AssignedReaderUsername,
    int StandardReadingDay,
    bool IsActive);

public sealed record TariffGroupDto(
    int Id,
    string Code,
    string Name,
    TariffPricingMode PricingMode,
    CustomerType LegacyCustomerType);

public sealed record CatalogOverviewDto(
    IReadOnlyList<SubstationDto> Substations,
    IReadOnlyList<ReadingRouteDto> Routes,
    IReadOnlyList<TariffGroupDto> TariffGroups);

public sealed record ContractPurposeInput(
    int TariffGroupId,
    decimal Percentage);

public sealed record ContractPurposeDto(
    int TariffGroupId,
    string TariffGroupCode,
    string TariffGroupName,
    TariffPricingMode PricingMode,
    decimal Percentage);

public sealed record SaveContractRequest(
    int? Id,
    int CustomerId,
    string ContractNumber,
    int? ReadingRouteId,
    int HouseholdCount,
    VoltageLevel VoltageLevel,
    ContractStatus Status,
    DateOnly SignedDate,
    string ServiceAddress,
    IReadOnlyList<ContractPurposeInput> Purposes);

public sealed record ContractDto(
    int Id,
    int CustomerId,
    string CustomerCode,
    string CustomerName,
    string ContractNumber,
    int? ReadingRouteId,
    string? ReadingRouteCode,
    int HouseholdCount,
    VoltageLevel VoltageLevel,
    ContractStatus Status,
    DateOnly SignedDate,
    string ServiceAddress,
    IReadOnlyList<ContractPurposeDto> Purposes,
    int ActiveMeterCount);

public sealed record ExpiringMeterDto(
    int MeterId,
    string SerialNumber,
    string CustomerCode,
    string CustomerName,
    DateOnly CalibrationDueDate,
    int DaysRemaining);

public sealed record SaveAdvancedReadingRequest(
    int MeterId,
    int Year,
    int Month,
    int NewIndex,
    int? NewIndexCd = null,
    int? NewIndexTd = null,
    bool IsRollover = false,
    string? PhotoUrl = null,
    string? ExpectedRowVersion = null);

public sealed record BatchReadingItem(
    int MeterId,
    int NewIndex,
    int? NewIndexCd = null,
    int? NewIndexTd = null,
    bool IsRollover = false,
    string? PhotoUrl = null);

public sealed record BatchReadingSyncRequest(
    int Year,
    int Month,
    IReadOnlyList<BatchReadingItem> Items);

public sealed record BatchReadingSyncResult(
    int SavedCount,
    int AnomalyCount,
    int SkippedCount,
    IReadOnlyList<int> ReadingIds,
    IReadOnlyList<string> Errors);

public sealed record AnomalyReadingDto(
    int ReadingId,
    int MeterId,
    string CustomerCode,
    string CustomerName,
    string MeterSerialNumber,
    int Year,
    int Month,
    int OldIndex,
    int NewIndex,
    int ConsumptionKwh,
    decimal? DeviationPercent,
    string AnomalyReason,
    string PhotoUrl,
    ReadingApprovalStatus ApprovalStatus,
    int? OpenTicketId);

public sealed record CreateInspectionTicketRequest(
    int MeterReadingId,
    string Reason,
    string AssignedTo);

public sealed record InspectionTicketDto(
    int Id,
    int MeterReadingId,
    string TicketCode,
    string CustomerCode,
    string CustomerName,
    string Reason,
    string AssignedTo,
    string FieldFindings,
    int? ConfirmedIndex,
    string EvidencePhotoUrl,
    InspectionTicketStatus Status,
    DateTime CreatedAt,
    DateTime? ResolvedAt,
    string ResolvedBy);

public sealed record ApproveReadingRequest(
    int ReadingId,
    string ApprovedBy,
    int? ConfirmedNewIndex = null,
    string? FieldFindings = null,
    string? EvidencePhotoUrl = null,
    bool? IsRollover = null);

public sealed record RunDraftBillingRequest(
    int Year,
    int Month,
    int? ReadingRouteId = null,
    decimal SurchargeVnd = 0m,
    decimal RefundVnd = 0m);

public sealed record DraftBillingResultDto(
    int CreatedCount,
    int SkippedCount,
    long TotalDraftVnd,
    IReadOnlyList<int> InvoiceIds,
    IReadOnlyList<string> Warnings);

public sealed record PublishEInvoicesRequest(
    int Year,
    int Month,
    IReadOnlyList<int>? InvoiceIds = null,
    int? SimulateFailureAtIndex = null);

public sealed record PublishEInvoicesResultDto(
    int PublishedCount,
    int PendingTaxCodeCount,
    long TotalPublishedVnd,
    IReadOnlyList<string> TaxCodes,
    IReadOnlyList<string> Errors);

public sealed record CreateAdjustmentInvoiceRequest(
    int OriginalInvoiceId,
    InvoiceKind Kind,
    long SurchargeVnd,
    long RefundVnd,
    string Reason);

public sealed record CreateVietQrResponse(
    int InvoiceId,
    string InvoiceNumber,
    string CustomerCode,
    long AmountVnd,
    string BankReferenceCode,
    string TransferContent,
    string QrPayload,
    string BankId = "TPB",
    string BankName = "TPBank",
    string AccountNumber = "10007032005",
    string QrImageUrl = "",
    string AccountHolderName = "PHAN VAN MY");

public sealed record SePayTransactionDto(
    string Id,
    string Gateway,
    string TransactionDate,
    string AccountNumber,
    decimal AmountIn,
    decimal AmountOut,
    string TransactionContent,
    string ReferenceNumber,
    string Code);

public sealed record SePayVerifyResultDto(
    bool Paid,
    bool AlreadyPaid,
    string Status,
    string Message,
    int InvoiceId,
    string InvoiceNumber,
    int? PaymentId = null,
    string? BankReferenceCode = null,
    long? MatchedAmountVnd = null,
    string? MatchedContent = null,
    string? TransactionDate = null,
    bool AutoReconnectTriggered = false,
    int CheckedTransactionCount = 0);

public sealed record SePayTestConnectionResultDto(
    bool Success,
    string Message,
    int BankAccountCount = 0,
    string? MatchedAccountNumber = null,
    string? MatchedAccountHolder = null,
    string? MatchedBankName = null);

public sealed record SePayWebhookPayload(
    [property: JsonPropertyName("id")] long Id,
    [property: JsonPropertyName("gateway")] string? Gateway,
    [property: JsonPropertyName("transactionDate")] string? TransactionDate,
    [property: JsonPropertyName("accountNumber")] string? AccountNumber,
    [property: JsonPropertyName("code")] string? Code,
    [property: JsonPropertyName("content")] string? Content,
    [property: JsonPropertyName("transferType")] string? TransferType,
    [property: JsonPropertyName("transferAmount")] decimal TransferAmount,
    [property: JsonPropertyName("accumulated")] decimal? Accumulated,
    [property: JsonPropertyName("subAccount")] string? SubAccount,
    [property: JsonPropertyName("referenceCode")] string? ReferenceCode,
    [property: JsonPropertyName("description")] string? Description);

public sealed record SaveSePaySettingsRequest(
    string? ApiToken = null,
    string? BankId = null,
    string? BankName = null,
    string? AccountNumber = null,
    string? AccountHolderName = null,
    string? WebhookApiKey = null,
    bool ClearApiToken = false,
    bool ClearWebhookApiKey = false);

public sealed record BankWebhookRequest(
    string BankReferenceCode,
    int InvoiceId,
    long AmountVnd,
    string? Note = null);

public sealed record WebhookProcessResult(
    int StatusCode,
    string Status,
    string Message,
    int InvoiceId,
    int? PaymentId = null,
    bool AutoReconnectTriggered = false);

public sealed record BankStatementRow(
    string BankReferenceCode,
    string? InvoiceNumber,
    long AmountVnd,
    DateTime TransactionTime);

public sealed record ReconciliationItemDto(
    string BankReferenceCode,
    string InvoiceNumber,
    long StatementAmountVnd,
    long? SystemAmountVnd,
    string MatchStatus);

public sealed record ReconciliationResultDto(
    int MatchedCount,
    int MismatchCount,
    int UnmatchedCount,
    IReadOnlyList<ReconciliationItemDto> Items);

public sealed record OverdueScanResultDto(
    int MarkedOverdueCount,
    int Reminder1SentCount,
    int Reminder2SentCount);

public sealed record ProposeCutoffRequest(
    int InvoiceId,
    string ProposedBy,
    string? Note = null);

public sealed record CutoffOrderDto(
    int Id,
    int InvoiceId,
    string InvoiceNumber,
    int? ContractId,
    string CustomerCode,
    string CustomerName,
    string OrderCode,
    CutoffOrderType OrderType,
    CutoffOrderStatus Status,
    string ProposedBy,
    string ApprovedBy,
    DateTime? ApprovedAt,
    string ExecutedBy,
    DateTime? ExecutedAt,
    string SealCode,
    string Note,
    DateTime CreatedAt);

public sealed record ExecuteCutoffRequest(
    int CutoffOrderId,
    string ExecutedBy,
    string? SealCode = null);

public sealed record ExecuteCutoffResultDto(
    int CutoffOrderId,
    CutoffOrderStatus FinalStatus,
    bool CancelledDueToPayment,
    string Message);

public sealed record PortalMonthlyConsumptionDto(
    int Year,
    int Month,
    string Label,
    int ConsumptionKwh,
    long TotalVnd,
    bool IsPaid);

public sealed record SubmitCustomerRequestDto(
    string? CustomerCode,
    CustomerRequestType RequestType,
    string ApplicantName,
    string Phone,
    string Address,
    string Description);

public sealed record CustomerRequestDto(
    int Id,
    int? CustomerId,
    string RequestCode,
    CustomerRequestType RequestType,
    string ApplicantName,
    string Phone,
    string Address,
    string Description,
    CustomerRequestStatus Status,
    string ResponseNote,
    DateTime CreatedAt,
    DateTime? ResolvedAt);

public sealed record CustomerPortalOverviewDto(
    string CustomerCode,
    string CustomerName,
    string Address,
    string Phone,
    string Email,
    int HouseholdCount,
    InvoiceDetailDto? LatestInvoice,
    IReadOnlyList<PortalMonthlyConsumptionDto> History,
    IReadOnlyList<CustomerRequestDto> Requests);

public sealed record NotificationLogDto(
    int Id,
    int CustomerId,
    int? InvoiceId,
    NotificationChannel Channel,
    string NotificationType,
    string Recipient,
    string Title,
    string Content,
    string Status,
    DateTime SentAt);

public sealed record DebtAgingBucketDto(
    string BucketLabel,
    int InvoiceCount,
    long TotalVnd);

public sealed record VatAndDebtAgingReportDto(
    int Year,
    int Month,
    long TotalKwh,
    long TotalSubtotalVnd,
    long TotalVatVnd,
    long TotalReceivableVnd,
    long TotalCollectedVnd,
    long TotalRemainingVnd,
    IReadOnlyList<DebtAgingBucketDto> AgingBuckets);

public sealed record ContractDocumentBundleDto(
    ContractDocumentData Document,
    string ElectronicHtml,
    string ElectronicXml);
