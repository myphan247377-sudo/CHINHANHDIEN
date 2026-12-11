using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using DienChiNhanh.Core.Billing;
using DienChiNhanh.Core.Entities;
using DienChiNhanh.Data;
using DienChiNhanh.Data.Models;
using Microsoft.AspNetCore.SignalR.Client;

namespace DienChiNhanh.Desktop.ApiClient;

public sealed record BranchDataChangedEvent(
    string Topic,
    string Summary,
    string Actor,
    DateTime ChangedAtUtc);

public sealed record ApiHealthCheckResult(
    bool Ok,
    string Server,
    string Database,
    bool DbConnected,
    string? DbError,
    string Version);

/// <summary>
/// Client giao tiếp với DienChiNhanh.Api qua HTTP REST (JWT) và SignalR thời gian thực (/hubs/branch).
/// </summary>
public sealed class BranchApiClient : IDisposable, IAsyncDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(95) };
    private string _baseUrl = "http://localhost:5088";
    private string? _jwtToken;
    private HubConnection? _hubConnection;

    public event Action<BranchDataChangedEvent>? DataChanged;

    public bool IsSignalRConnected => _hubConnection?.State == HubConnectionState.Connected;

    public void ConfigureBaseUrl(string baseUrl)
    {
        _baseUrl = string.IsNullOrWhiteSpace(baseUrl)
            ? "http://localhost:5088"
            : baseUrl.Trim().TrimEnd('/');
    }

    public async Task<ApiHealthCheckResult> CheckHealthAsync(
        string? overrideBaseUrl = null,
        CancellationToken cancellationToken = default)
    {
        var baseUrl = string.IsNullOrWhiteSpace(overrideBaseUrl)
            ? _baseUrl
            : overrideBaseUrl.Trim().TrimEnd('/');

        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, $"{baseUrl}/api/health");
            using var res = await _http.SendAsync(req, cancellationToken);
            if (!res.IsSuccessStatusCode)
            {
                throw new DomainValidationException(
                    $"Máy chủ API trả về mã lỗi HTTP {(int)res.StatusCode}.",
                    "apiBaseUrl");
            }

            var data = await res.Content.ReadFromJsonAsync<ApiHealthCheckResult>(JsonOptions, cancellationToken)
                ?? throw new DomainValidationException("Phản hồi kiểm tra sức khỏe API không hợp lệ.", "apiBaseUrl");

            if (!data.DbConnected)
            {
                throw new DomainValidationException(
                    $"Máy chủ API đã chạy nhưng chưa kết nối được SQL Server: {data.DbError ?? "Không rõ nguyên nhân"}",
                    "apiBaseUrl");
            }

            return data;
        }
        catch (DomainValidationException)
        {
            throw;
        }
        catch (Exception ex)
        {
            throw new DomainValidationException($"Không thể kết nối tới API Server ({baseUrl}): {ex.Message}", "apiBaseUrl");
        }
    }

    public async Task<UserDto> LoginAsync(string username, string password, CancellationToken cancellationToken = default)
    {
        var loginRes = await SendJsonAsync<LoginResponsePayload>(
            HttpMethod.Post,
            "/api/auth/login",
            new { username, password },
            requireAuth: false,
            cancellationToken);

        _jwtToken = loginRes.Token;
        await ConnectSignalRAsync(cancellationToken);
        return loginRes.User;
    }

    public async Task LogoutAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            if (!string.IsNullOrEmpty(_jwtToken))
            {
                await SendJsonAsync<JsonElement>(HttpMethod.Post, "/api/auth/logout", new { }, requireAuth: true, cancellationToken);
            }
        }
        catch
        {
            // Bỏ qua lỗi mạng khi đăng xuất.
        }
        finally
        {
            await DisconnectSignalRAsync();
            _jwtToken = null;
        }
    }

    public async Task ClearSessionAsync()
    {
        await DisconnectSignalRAsync();
        _jwtToken = null;
    }

    public Task<List<UserDto>> GetUsersAsync() =>
        SendJsonAsync<List<UserDto>>(HttpMethod.Get, "/api/users");

    public Task<UserDto?> GetUserByCustomerAsync(int customerId) =>
        SendJsonAsync<UserDto?>(HttpMethod.Get, $"/api/users/by-customer/{customerId}");

    public Task<UserDto> SaveUserAsync(SaveUserRequest req) =>
        SendJsonAsync<UserDto>(HttpMethod.Post, "/api/users", req);

    public Task<UserDto> ChangeUserPasswordAsync(int userId, string newPassword) =>
        SendJsonAsync<UserDto>(HttpMethod.Post, $"/api/users/{userId}/password", new ChangeUserPasswordRequest(newPassword));

    public Task SetUserActiveAsync(int userId, bool isActive) =>
        SendJsonAsync<JsonElement>(HttpMethod.Patch, $"/api/users/{userId}/active", new { isActive });

    public Task DeleteUserAsync(int userId) =>
        SendJsonAsync<JsonElement>(HttpMethod.Delete, $"/api/users/{userId}");

    public Task<List<AuditLogDto>> GetAuditLogsAsync(string? searchText, string? action, int limit) =>
        SendJsonAsync<List<AuditLogDto>>(
            HttpMethod.Get,
            $"/api/audit?searchText={Uri.EscapeDataString(searchText ?? string.Empty)}&action={Uri.EscapeDataString(action ?? string.Empty)}&limit={limit}");

    public Task<DashboardOverviewDto> GetDashboardOverviewAsync(int year, int month) =>
        SendJsonAsync<DashboardOverviewDto>(HttpMethod.Get, $"/api/dashboard?year={year}&month={month}");

    public Task<List<CustomerMeterDto>> SearchCustomersAsync(string? searchText, bool activeOnly) =>
        SendJsonAsync<List<CustomerMeterDto>>(
            HttpMethod.Get,
            $"/api/customers?searchText={Uri.EscapeDataString(searchText ?? string.Empty)}&activeOnly={activeOnly}");

    public Task<CustomerMeterDto> SaveCustomerAsync(SaveCustomerMeterRequest req) =>
        SendJsonAsync<CustomerMeterDto>(HttpMethod.Post, "/api/customers", req);

    public Task SetMeterActiveAsync(int meterId, bool isActive) =>
        SendJsonAsync<JsonElement>(HttpMethod.Patch, $"/api/meters/{meterId}/active", new { isActive });

    public Task<DeleteMeterResultDto> DeleteMeterAsync(int meterId, bool force = false) =>
        SendJsonAsync<DeleteMeterResultDto>(HttpMethod.Delete, $"/api/meters/{meterId}{(force ? "?force=true" : string.Empty)}");

    public Task<MeterReplacementDto> ReplaceMeterAsync(ReplaceMeterRequest req) =>
        SendJsonAsync<MeterReplacementDto>(HttpMethod.Post, "/api/meters/replace", req);

    public Task<List<MeterReplacementDto>> GetReplacementsAsync(int? customerId) =>
        SendJsonAsync<List<MeterReplacementDto>>(
            HttpMethod.Get,
            customerId.HasValue ? $"/api/meters/replacements?customerId={customerId.Value}" : "/api/meters/replacements");

    public Task<List<ReadingEntryDto>> GetReadingsAsync(int year, int month, string? searchText) =>
        SendJsonAsync<List<ReadingEntryDto>>(
            HttpMethod.Get,
            $"/api/readings?year={year}&month={month}&searchText={Uri.EscapeDataString(searchText ?? string.Empty)}");

    public Task<JsonElement> SaveDraftReadingAsync(int meterId, int year, int month, int newIndex, string? expectedRowVersion) =>
        SendJsonAsync<JsonElement>(
            HttpMethod.Post,
            "/api/readings/draft",
            new { meterId, year, month, newIndex, expectedRowVersion });

    public Task<ReadingImportResultDto> ImportDraftReadingsAsync(int year, int month, IReadOnlyList<ReadingImportRowInput> rows) =>
        SendJsonAsync<ReadingImportResultDto>(
            HttpMethod.Post,
            "/api/readings/import",
            new { year, month, rows });

    public Task<List<TariffVersionDto>> GetTariffsAsync() =>
        SendJsonAsync<List<TariffVersionDto>>(HttpMethod.Get, "/api/tariffs");

    public Task<TariffVersionDto> SaveTariffAsync(object req) =>
        SendJsonAsync<TariffVersionDto>(HttpMethod.Post, "/api/tariffs", req);

    public Task<List<InvoiceListItemDto>> GetInvoicesAsync(int year, int month, string? searchText, InvoiceListFilter filter) =>
        SendJsonAsync<List<InvoiceListItemDto>>(
            HttpMethod.Get,
            $"/api/invoices?year={year}&month={month}&searchText={Uri.EscapeDataString(searchText ?? string.Empty)}&filter={filter}");

    public Task<InvoicePreviewDto> PreviewInvoiceAsync(int readingId) =>
        SendJsonAsync<InvoicePreviewDto>(HttpMethod.Get, $"/api/invoices/preview/{readingId}");

    public Task<InvoiceDetailDto?> GetInvoiceDetailAsync(int invoiceId) =>
        SendJsonAsync<InvoiceDetailDto?>(HttpMethod.Get, $"/api/invoices/{invoiceId}");

    public Task<List<PaidInvoiceHistoryItemDto>> GetPaidHistoryAsync(string? searchText = null) =>
        SendJsonAsync<List<PaidInvoiceHistoryItemDto>>(
            HttpMethod.Get,
            $"/api/invoices/paid-history?searchText={Uri.EscapeDataString(searchText ?? string.Empty)}");

    public Task<string> GetPaymentReceiptHtmlAsync(int invoiceId) =>
        SendTextAsync(HttpMethod.Get, $"/api/v1/payments/{invoiceId}/receipt-html");

    public Task<InvoiceDetailDto> IssueInvoiceAsync(int readingId) =>
        SendJsonAsync<InvoiceDetailDto>(HttpMethod.Post, "/api/invoices/issue", new { readingId });

    public Task<BatchIssueResultDto> IssueAllDraftsAsync(int year, int month) =>
        SendJsonAsync<BatchIssueResultDto>(HttpMethod.Post, "/api/invoices/issue-all", new { year, month });

    public Task<PaymentResultDto> RecordFullPaymentAsync(int invoiceId, string? note, PaymentMethod paymentMethod) =>
        SendJsonAsync<PaymentResultDto>(HttpMethod.Post, "/api/payments/record-full", new { invoiceId, note, paymentMethod });

    public Task<PeriodReportDto> GetPeriodReportAsync(int year, int month, PeriodReportFilter filter) =>
        SendJsonAsync<PeriodReportDto>(
            HttpMethod.Get,
            $"/api/reports/period?year={year}&month={month}&filter={filter}");

    public Task<MeterOcrResult> OcrMeterAsync(MeterOcrRequest req) =>
        SendJsonAsync<MeterOcrResult>(HttpMethod.Post, "/api/ai/ocr-meter", req);

    // === Stage 5: Electricity bill ProMax /api/v1/... ===
    public Task<CatalogOverviewDto> GetCatalogAsync() =>
        SendJsonAsync<CatalogOverviewDto>(HttpMethod.Get, "/api/v1/catalog");

    public Task<IReadOnlyList<ContractDto>> GetContractsAsync(string? searchText = null)
    {
        var query = string.IsNullOrWhiteSpace(searchText) ? "" : $"?searchText={Uri.EscapeDataString(searchText)}";
        return SendJsonAsync<IReadOnlyList<ContractDto>>(HttpMethod.Get, $"/api/v1/contracts{query}");
    }

    public Task<ContractDto> SaveContractAsync(SaveContractRequest req) =>
        SendJsonAsync<ContractDto>(HttpMethod.Post, "/api/v1/contracts", req);

    public Task<IReadOnlyList<ExpiringMeterDto>> GetExpiringMetersAsync(int withinDays = 30) =>
        SendJsonAsync<IReadOnlyList<ExpiringMeterDto>>(HttpMethod.Get, $"/api/v1/meters/expiring?withinDays={withinDays}");

    public Task<JsonElement> SaveAdvancedReadingAsync(SaveAdvancedReadingRequest req) =>
        SendJsonAsync<JsonElement>(HttpMethod.Post, "/api/v1/readings/advanced", req);

    public Task<BatchReadingSyncResult> SyncAmrReadingsAsync(int year, int month, int? readingRouteId = null) =>
        SendJsonAsync<BatchReadingSyncResult>(HttpMethod.Post, "/api/v1/readings/sync-amr", new { year, month, readingRouteId });

    public Task<IReadOnlyList<AnomalyReadingDto>> GetAnomaliesAsync(int year, int month) =>
        SendJsonAsync<IReadOnlyList<AnomalyReadingDto>>(HttpMethod.Get, $"/api/v1/readings/anomalies?year={year}&month={month}");

    public Task<InspectionTicketDto> CreateInspectionTicketAsync(CreateInspectionTicketRequest req) =>
        SendJsonAsync<InspectionTicketDto>(HttpMethod.Post, "/api/v1/readings/inspections", req);

    public Task<JsonElement> ApproveReadingAsync(ApproveReadingRequest req) =>
        SendJsonAsync<JsonElement>(HttpMethod.Post, $"/api/v1/readings/{req.ReadingId}/approve", new
        {
            confirmedNewIndex = req.ConfirmedNewIndex,
            fieldFindings = req.FieldFindings,
            evidencePhotoUrl = req.EvidencePhotoUrl,
            isRollover = req.IsRollover
        });

    public Task<DraftBillingResultDto> RunDraftBillingAsync(RunDraftBillingRequest req) =>
        SendJsonAsync<DraftBillingResultDto>(HttpMethod.Post, "/api/v1/billing/run-draft", req);

    public Task<PublishEInvoicesResultDto> PublishEInvoicesAsync(PublishEInvoicesRequest req) =>
        SendJsonAsync<PublishEInvoicesResultDto>(HttpMethod.Post, "/api/v1/billing/publish", req);

    public Task<PublishEInvoicesResultDto> RetryPendingTaxCodesAsync(int year, int month) =>
        SendJsonAsync<PublishEInvoicesResultDto>(HttpMethod.Post, "/api/v1/billing/retry-tax", new { year, month });

    public Task<InvoiceDetailDto> AdjustInvoiceAsync(CreateAdjustmentInvoiceRequest req) =>
        SendJsonAsync<InvoiceDetailDto>(HttpMethod.Post, $"/api/v1/invoices/{req.OriginalInvoiceId}/adjust", new
        {
            kind = req.Kind,
            surchargeVnd = req.SurchargeVnd,
            refundVnd = req.RefundVnd,
            reason = req.Reason
        });

    public Task<string> GetInvoiceXmlAsync(int invoiceId) =>
        SendTextAsync(HttpMethod.Get, $"/api/v1/invoices/{invoiceId}/xml");

    public Task<CreateVietQrResponse> CreateDynamicQrAsync(int invoiceId) =>
        SendJsonAsync<CreateVietQrResponse>(HttpMethod.Post, "/api/v1/payments/create-qr", new { invoiceId });

    public Task<SePayVerifyResultDto> VerifySePayPaymentAsync(int invoiceId) =>
        SendJsonAsync<SePayVerifyResultDto>(HttpMethod.Post, "/api/v1/payments/verify-sepay", new { invoiceId });

    public Task<SePaySettingsViewDto> GetSePaySettingsAsync() =>
        SendJsonAsync<SePaySettingsViewDto>(HttpMethod.Get, "/api/v1/sepay/settings");

    public Task<SePaySettingsViewDto> SaveSePaySettingsAsync(SaveSePaySettingsRequest req) =>
        SendJsonAsync<SePaySettingsViewDto>(HttpMethod.Post, "/api/v1/sepay/settings", req);

    public Task<SePayTestConnectionResultDto> TestSePayConnectionAsync(string? apiToken = null) =>
        SendJsonAsync<SePayTestConnectionResultDto>(HttpMethod.Post, "/api/v1/sepay/test", new { apiToken });

    public Task<WebhookProcessResult> SimulateVietQrPayAsync(int invoiceId) =>
        SendJsonAsync<WebhookProcessResult>(HttpMethod.Post, "/api/v1/portal/simulate-vietqr-pay", new { invoiceId }, requireAuth: false);

    public Task<ReconciliationResultDto> ReconcileBankStatementAsync(IReadOnlyList<BankStatementRow> rows) =>
        SendJsonAsync<ReconciliationResultDto>(HttpMethod.Post, "/api/v1/payments/reconcile", new { rows });

    public Task<IReadOnlyList<CutoffOrderDto>> GetCutoffOrdersAsync(CutoffOrderStatus? status = null)
    {
        var query = status.HasValue ? $"?status={status.Value}" : "";
        return SendJsonAsync<IReadOnlyList<CutoffOrderDto>>(HttpMethod.Get, $"/api/v1/cutoffs{query}");
    }

    public Task<OverdueScanResultDto> ScanOverdueAsync(DateOnly? asOfDate = null) =>
        SendJsonAsync<OverdueScanResultDto>(HttpMethod.Post, "/api/v1/cutoffs/scan-overdue", new { asOfDate });

    public Task<CutoffOrderDto> ProposeCutoffAsync(int invoiceId, string? note = null) =>
        SendJsonAsync<CutoffOrderDto>(HttpMethod.Post, "/api/v1/cutoffs/issue", new { invoiceId, note });

    public Task<CutoffOrderDto> ApproveCutoffAsync(int orderId) =>
        SendJsonAsync<CutoffOrderDto>(HttpMethod.Post, $"/api/v1/cutoffs/{orderId}/approve", new { });

    public Task<ExecuteCutoffResultDto> ExecuteCutoffAsync(int orderId, string? sealCode = null) =>
        SendJsonAsync<ExecuteCutoffResultDto>(HttpMethod.Post, $"/api/v1/cutoffs/{orderId}/execute", new { sealCode });

    public Task<CutoffOrderDto> ReconnectCutoffAsync(int orderId) =>
        SendJsonAsync<CutoffOrderDto>(HttpMethod.Post, $"/api/v1/cutoffs/{orderId}/reconnect", new { });

    public Task<VatAndDebtAgingReportDto> GetVatAndDebtAgingReportAsync(int year, int month) =>
        SendJsonAsync<VatAndDebtAgingReportDto>(HttpMethod.Get, $"/api/v1/reports/vat-aging?year={year}&month={month}");

    public Task<IReadOnlyList<NotificationLogDto>> GetNotificationsAsync(int? customerId = null, int limit = 100)
    {
        var query = customerId.HasValue ? $"?customerId={customerId.Value}&limit={limit}" : $"?limit={limit}";
        return SendJsonAsync<IReadOnlyList<NotificationLogDto>>(HttpMethod.Get, $"/api/v1/notifications{query}");
    }

    public Task<IReadOnlyList<CustomerRequestDto>> GetPortalRequestsAsync(CustomerRequestStatus? status = null)
    {
        var query = status.HasValue ? $"?status={status.Value}" : "";
        return SendJsonAsync<IReadOnlyList<CustomerRequestDto>>(HttpMethod.Get, $"/api/v1/portal/requests{query}");
    }

    public Task<CustomerRequestDto> ResolvePortalRequestAsync(int requestId, string responseNote) =>
        SendJsonAsync<CustomerRequestDto>(HttpMethod.Post, $"/api/v1/portal/requests/{requestId}/resolve", new { responseNote });

    public Task<ContractDocumentBundleDto> GetContractDocumentAsync(int customerId, int? contractId = null)
    {
        var query = contractId.HasValue ? $"?contractId={contractId.Value}" : string.Empty;
        return SendJsonAsync<ContractDocumentBundleDto>(HttpMethod.Get, $"/api/v1/contracts/{customerId}/document{query}");
    }

    private async Task<string> SendTextAsync(
        HttpMethod method,
        string relativeUrl,
        CancellationToken cancellationToken = default)
    {
        using var req = new HttpRequestMessage(method, $"{_baseUrl}{relativeUrl}");
        if (!string.IsNullOrEmpty(_jwtToken))
        {
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _jwtToken);
        }

        using var res = await _http.SendAsync(req, cancellationToken);
        if (!res.IsSuccessStatusCode)
        {
            var (err, field) = await TryReadErrorWithFieldAsync(res);
            throw new DomainValidationException(err ?? $"Yêu cầu API thất bại (HTTP {(int)res.StatusCode}).", field);
        }

        return await res.Content.ReadAsStringAsync(cancellationToken);
    }

    private async Task ConnectSignalRAsync(CancellationToken cancellationToken)
    {
        await DisconnectSignalRAsync();
        if (string.IsNullOrEmpty(_jwtToken))
        {
            return;
        }

        try
        {
            var hub = new HubConnectionBuilder()
                .WithUrl($"{_baseUrl}/hubs/branch", options =>
                {
                    options.AccessTokenProvider = () => Task.FromResult<string?>(_jwtToken);
                })
                .WithAutomaticReconnect()
                .Build();

            hub.On<BranchDataChangedEvent>("BranchDataChanged", evt =>
            {
                DataChanged?.Invoke(evt);
            });

            await hub.StartAsync(cancellationToken);
            _hubConnection = hub;
        }
        catch
        {
            // Không làm gián đoạn đăng nhập nếu SignalR không thể kết nối tức thì.
        }
    }

    private async Task DisconnectSignalRAsync()
    {
        if (_hubConnection is not null)
        {
            var old = _hubConnection;
            _hubConnection = null;
            try
            {
                await old.StopAsync();
                await old.DisposeAsync();
            }
            catch
            {
                // Bỏ qua lỗi khi đóng kết nối SignalR cũ.
            }
        }
    }

    private async Task<TResponse> SendJsonAsync<TResponse>(
        HttpMethod method,
        string relativeUrl,
        object? body = null,
        bool requireAuth = true,
        CancellationToken cancellationToken = default)
    {
        if (requireAuth && string.IsNullOrEmpty(_jwtToken))
        {
            throw new DomainValidationException("Phiên làm việc đã hết hạn hoặc chưa đăng nhập.");
        }

        using var req = new HttpRequestMessage(method, $"{_baseUrl}{relativeUrl}");
        if (!string.IsNullOrEmpty(_jwtToken))
        {
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _jwtToken);
        }

        if (body is not null)
        {
            var json = JsonSerializer.Serialize(body, JsonOptions);
            req.Content = new StringContent(json, Encoding.UTF8, "application/json");
        }

        HttpResponseMessage res;
        try
        {
            res = await _http.SendAsync(req, cancellationToken);
        }
        catch (Exception ex)
        {
            throw new DomainValidationException($"Không thể kết nối tới máy chủ API ({_baseUrl}): {ex.Message}");
        }

        using (res)
        {
            if (res.StatusCode == HttpStatusCode.Unauthorized)
            {
                _jwtToken = null;
                await DisconnectSignalRAsync();
                var errMsg = await TryReadErrorAsync(res);
                throw new DomainValidationException(errMsg ?? "Phiên làm việc API đã hết hạn hoặc chưa đăng nhập.");
            }

            if (!res.IsSuccessStatusCode)
            {
                var (err, field) = await TryReadErrorWithFieldAsync(res);
                throw new DomainValidationException(
                    err ?? $"Yêu cầu API thất bại (HTTP {(int)res.StatusCode}).",
                    field);
            }

            var result = await res.Content.ReadFromJsonAsync<TResponse>(JsonOptions, cancellationToken);
            return result!;
        }
    }

    private static async Task<string?> TryReadErrorAsync(HttpResponseMessage res)
    {
        var (err, _) = await TryReadErrorWithFieldAsync(res);
        return err;
    }

    private static async Task<(string? Error, string? Field)> TryReadErrorWithFieldAsync(HttpResponseMessage res)
    {
        try
        {
            var raw = await res.Content.ReadAsStringAsync();
            if (string.IsNullOrWhiteSpace(raw))
            {
                return (null, null);
            }

            using var doc = JsonDocument.Parse(raw);
            var root = doc.RootElement;
            var err = root.TryGetProperty("error", out var errProp) && errProp.ValueKind == JsonValueKind.String
                ? errProp.GetString()
                : null;
            var field = root.TryGetProperty("field", out var fieldProp) && fieldProp.ValueKind == JsonValueKind.String
                ? fieldProp.GetString()
                : null;
            return (err, field);
        }
        catch
        {
            return (null, null);
        }
    }

    public void Dispose()
    {
        try
        {
            DisconnectSignalRAsync().GetAwaiter().GetResult();
        }
        catch
        {
            // Bỏ qua lỗi giải phóng đồng bộ.
        }

        _http.Dispose();
    }

    public async ValueTask DisposeAsync()
    {
        await DisconnectSignalRAsync();
        _http.Dispose();
    }

    private sealed record LoginResponsePayload(UserDto User, string Token, DateTime ExpiresAtUtc);
}
