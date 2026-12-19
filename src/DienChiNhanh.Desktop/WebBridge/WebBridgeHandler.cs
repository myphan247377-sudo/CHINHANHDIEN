using Microsoft.EntityFrameworkCore;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows;
using DienChiNhanh.Core.Billing;
using DienChiNhanh.Core.Contracts;
using DienChiNhanh.Core.Entities;
using DienChiNhanh.Core.Security;
using DienChiNhanh.Data;
using DienChiNhanh.Data.Models;
using DienChiNhanh.Data.Services;
using DienChiNhanh.Desktop.ApiClient;
using DienChiNhanh.Desktop.Printing;
using DienChiNhanh.Desktop.Services;
using Microsoft.Web.WebView2.Core;
using Microsoft.Win32;

namespace DienChiNhanh.Desktop.WebBridge;

/// <summary>
/// Cầu nối JSON-RPC hai chiều giữa giao diện React/WebView2 và các nghiệp vụ C# trong DienChiNhanh.Data (SQL Server + RBAC + Audit).
/// </summary>
public sealed class WebBridgeHandler
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly DynamicAppDbContextFactory _dbFactory;
    private readonly DatabaseConnectionState _dbState;
    private readonly CustomerMeterService _customerService;
    private readonly ReadingService _readingService;
    private readonly TariffService _tariffService;
    private readonly InvoiceService _invoiceService;
    private readonly PaymentService _paymentService;
    private readonly ReportService _reportService;
    private readonly DashboardService _dashboardService;
    private readonly AuthService _authService;
    private readonly AuditService _auditService;
    private readonly MeterOcrService _meterOcrService;
    private readonly ContractService _contractService;
    private readonly InspectionService _inspectionService;
    private readonly EInvoiceService _eInvoiceService;
    private readonly VietQrPaymentService _vietQrPaymentService;
    private readonly SePayVerificationService _sePayService;
    private readonly DebtCutoffService _debtCutoffService;
    private readonly CustomerPortalService _customerPortalService;
    private readonly AppUpdateService _appUpdateService;
    private readonly IUserDialogService _dialogService;
    private readonly BranchApiClient _apiClient;

    private Window? _window;
    private CoreWebView2? _webView;
    private string? _localSession;
    private UserDto? _currentUser;

    private bool IsApiMode =>
        string.Equals(_dbFactory.CurrentSettings.ConnectionMode, "ApiServer", StringComparison.OrdinalIgnoreCase);

    public WebBridgeHandler(
        DynamicAppDbContextFactory dbFactory,
        DatabaseConnectionState dbState,
        CustomerMeterService customerService,
        ReadingService readingService,
        TariffService tariffService,
        InvoiceService invoiceService,
        PaymentService paymentService,
        ReportService reportService,
        DashboardService dashboardService,
        AuthService authService,
        AuditService auditService,
        MeterOcrService meterOcrService,
        ContractService contractService,
        InspectionService inspectionService,
        EInvoiceService eInvoiceService,
        VietQrPaymentService vietQrPaymentService,
        SePayVerificationService sePayService,
        DebtCutoffService debtCutoffService,
        CustomerPortalService customerPortalService,
        AppUpdateService appUpdateService,
        IUserDialogService dialogService,
        BranchApiClient apiClient)
    {
        _dbFactory = dbFactory;
        _dbState = dbState;
        _customerService = customerService;
        _readingService = readingService;
        _tariffService = tariffService;
        _invoiceService = invoiceService;
        _paymentService = paymentService;
        _reportService = reportService;
        _dashboardService = dashboardService;
        _authService = authService;
        _auditService = auditService;
        _meterOcrService = meterOcrService;
        _contractService = contractService;
        _inspectionService = inspectionService;
        _eInvoiceService = eInvoiceService;
        _vietQrPaymentService = vietQrPaymentService;
        _sePayService = sePayService;
        _debtCutoffService = debtCutoffService;
        _customerPortalService = customerPortalService;
        _appUpdateService = appUpdateService;
        _dialogService = dialogService;
        _apiClient = apiClient;
    }

    public void Attach(Window window, CoreWebView2 coreWebView2)
    {
        _window = window;
        _webView = coreWebView2;

        coreWebView2.WebMessageReceived += OnWebMessageReceived;
        window.StateChanged += OnWindowStateChanged;
        _apiClient.DataChanged += OnApiDataChanged;
    }

    public void Detach()
    {
        _apiClient.DataChanged -= OnApiDataChanged;

        if (_webView is not null)
        {
            _webView.WebMessageReceived -= OnWebMessageReceived;
        }

        if (_window is not null)
        {
            _window.StateChanged -= OnWindowStateChanged;
        }
    }

    private void OnApiDataChanged(BranchDataChangedEvent evt)
    {
        if (_window is null || _webView is null)
        {
            return;
        }

        var payload = JsonSerializer.Serialize(new
        {
            @event = "data.changed",
            payload = evt
        }, JsonOptions);

        _ = _window.Dispatcher.InvokeAsync(() =>
        {
            if (_webView is not null)
            {
                _webView.PostWebMessageAsJson(payload);
            }
        });
    }

    private void EmitUpdateProgress(AppUpdateProgressDto progress)
    {
        if (_window is null || _webView is null)
        {
            return;
        }

        var payload = JsonSerializer.Serialize(new
        {
            @event = "update.progress",
            payload = progress
        }, JsonOptions);

        _ = _window.Dispatcher.InvokeAsync(() =>
        {
            if (_webView is not null)
            {
                _webView.PostWebMessageAsJson(payload);
            }
        });
    }

    public void NotifyDatabaseStateChanged()
    {
        if (_window is null || _webView is null)
        {
            return;
        }

        var payload = JsonSerializer.Serialize(new
        {
            @event = "db.statusChanged",
            info = BuildAppInfo()
        }, JsonOptions);

        _ = _window.Dispatcher.InvokeAsync(() =>
        {
            if (_webView is not null)
            {
                _webView.PostWebMessageAsJson(payload);
            }
        });
    }

    private void OnWindowStateChanged(object? sender, EventArgs e)
    {
        if (_window is null || _webView is null)
        {
            return;
        }

        var payload = JsonSerializer.Serialize(new
        {
            @event = "window.stateChanged",
            maximized = _window.WindowState == WindowState.Maximized
        }, JsonOptions);

        _webView.PostWebMessageAsJson(payload);
    }

    private async void OnWebMessageReceived(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        string? requestId = null;
        try
        {
            using var doc = JsonDocument.Parse(e.WebMessageAsJson);
            var root = doc.RootElement;

            requestId = root.TryGetProperty("id", out var idProp) ? idProp.GetString() : null;
            var method = root.TryGetProperty("method", out var methodProp) ? methodProp.GetString() : null;
            var hasParams = root.TryGetProperty("params", out var paramsEl);
            var parameters = hasParams ? paramsEl.Clone() : default;

            if (string.IsNullOrWhiteSpace(method))
            {
                await SendErrorAsync(requestId, "Thiếu tên phương thức RPC.", null);
                return;
            }

            var result = await DispatchAsync(method, parameters);
            await SendSuccessAsync(requestId, result);
        }
        catch (DomainValidationException ex)
        {
            await SendErrorAsync(requestId, ex.Message, ex.FieldName);
        }
        catch (Exception ex)
        {
            await SendErrorAsync(requestId, ex.Message, null);
        }
    }

    private async Task<object?> DispatchAsync(string method, JsonElement p)
    {
        if (!IsApiMode && _currentUser is { } session && method != "auth.logout" && method != "auth.login" &&
            !method.StartsWith("window.") && !method.StartsWith("app."))
        {
            await using var db = _dbFactory.CreateDbContext();
            if (!await db.AppUsers.AnyAsync(u => u.Id == session.Id && u.IsActive && u.Username == session.Username &&
                u.RefreshToken != null && u.RefreshToken == _localSession && u.RefreshTokenExpiryUtc > DateTime.UtcNow &&
                u.Role == session.Role && u.CustomerId == session.CustomerId &&
                (u.LockoutEndUtc == null || u.LockoutEndUtc <= DateTime.UtcNow) &&
                (u.Role != UserRole.Customer || (u.Customer != null && u.Customer.IsActive))))
            {
                _currentUser = null;
                throw new DomainValidationException("Phiên làm việc không còn hiệu lực.");
            }
        }
        switch (method)
        {
            case "window.drag":
                RunOnUiThread(() =>
                {
                    if (_window is not null)
                    {
                        NativeWindowHelper.BeginDragMove(_window);
                    }
                });
                return new { ok = true };

            case "window.minimize":
                RunOnUiThread(() =>
                {
                    if (_window is not null)
                    {
                        _window.WindowState = WindowState.Minimized;
                    }
                });
                return new { ok = true };

            case "window.toggleMaximize":
                RunOnUiThread(() =>
                {
                    if (_window is not null)
                    {
                        _window.WindowState = _window.WindowState == WindowState.Maximized
                            ? WindowState.Normal
                            : WindowState.Maximized;
                    }
                });
                return new { ok = true };

            case "window.close":
                RunOnUiThread(() => _window?.Close());
                return new { ok = true };

            case "window.getState":
                return new
                {
                    maximized = _window?.Dispatcher.Invoke(() => _window.WindowState == WindowState.Maximized) ?? false
                };

            case "window.setTheme":
            {
                var isDark = GetBool(p, "isDark", true);
                RunOnUiThread(() =>
                {
                    if (_window is not null)
                    {
                        NativeWindowHelper.ApplyWindowTheme(_window, isDark);
                        _window.Background = new System.Windows.Media.SolidColorBrush(
                            isDark
                                ? System.Windows.Media.Color.FromRgb(5, 10, 22)
                                : System.Windows.Media.Color.FromRgb(248, 250, 252));
                    }
                });
                return new { ok = true };
            }

            case "app.getInfo":
                return BuildAppInfo();

            case "app.openDbFolder":
            {
                RequireRoles(UserRole.Admin);
                var dir = DatabaseConfig.GetConfigDirectory();
                Directory.CreateDirectory(dir);
                Process.Start(new ProcessStartInfo
                {
                    FileName = dir,
                    UseShellExecute = true
                });
                return new { ok = true };
            }

            case "db.getSettings":
            {
                RequireRoles(UserRole.Admin);
                return _dbFactory.CurrentSettings;
            }

            case "db.testConnection":
            {
                RequireRoles(UserRole.Admin);
                var settings = ParseDbSettings(p);
                if (string.Equals(settings.ConnectionMode, "ApiServer", StringComparison.OrdinalIgnoreCase))
                {
                    var health = await _apiClient.CheckHealthAsync(settings.ApiBaseUrl);
                    return new SqlServerTestResult(
                        $"DienChiNhanh.Api v{health.Version} ({health.Server} / {health.Database})",
                        health.DbConnected);
                }

                return await DatabaseInitializer.TestServerConnectionAsync(settings);
            }

            case "db.parseConnectionString":
            {
                RequireRoles(UserRole.Admin);
                var raw = GetString(p, "connectionString");
                if (string.IsNullOrWhiteSpace(raw))
                {
                    throw new DomainValidationException("Vui lòng dán chuỗi kết nối SQL Server.", "connectionString");
                }

                try
                {
                    return DatabaseConfig.ParseConnectionString(raw.Trim());
                }
                catch (ArgumentException ex)
                {
                    throw new DomainValidationException($"Chuỗi kết nối không đúng định dạng: {ex.Message}", "connectionString");
                }
            }

            case "db.saveSettings":
            {
                RequireRoles(UserRole.Admin);
                var settings = ParseDbSettings(p);
                await _apiClient.LogoutAsync();

                if (string.Equals(settings.ConnectionMode, "ApiServer", StringComparison.OrdinalIgnoreCase))
                {
                    await _apiClient.CheckHealthAsync(settings.ApiBaseUrl);
                    _apiClient.ConfigureBaseUrl(settings.ApiBaseUrl);
                }
                else
                {
                    var tempFactory = new DynamicAppDbContextFactory(settings);
                    await DatabaseInitializer.InitializeAsync(tempFactory);
                }

                DatabaseConfig.SaveSettings(settings);
                _dbFactory.UpdateSettings(DatabaseConfig.NormalizeSettings(settings));
                _dbState.IsInitializing = false;
                _dbState.IsConnected = true;
                _dbState.ConnectionError = null;
                _currentUser = null;

                return BuildAppInfo();
            }

            case "auth.getSession":
                return _currentUser;

            case "auth.login":
            {
                var username = GetString(p, "username") ?? string.Empty;
                var password = GetString(p, "password") ?? string.Empty;
                if (IsApiMode)
                {
                    var apiUser = await _apiClient.LoginAsync(username, password);
                    _currentUser = apiUser;
                    NotifyDatabaseStateChanged();
                    return apiUser;
                }

                var (user, sessionId, _) = await _authService.AuthenticateWithRefreshAsync(username, password);
                _localSession = sessionId;
                _currentUser = user;
                await _auditService.LogAsync(
                    user.Username,
                    user.FullName,
                    FormatRoleLabel(user.Role),
                    "Auth.Login",
                    "AppUser",
                    user.Username,
                    $"Đăng nhập hệ thống với vai trò {FormatRoleLabel(user.Role)}.");
                NotifyDatabaseStateChanged();
                return user;
            }

            case "auth.logout":
            {
                if (IsApiMode)
                {
                    _currentUser = null;
                    await _apiClient.LogoutAsync();
                    NotifyDatabaseStateChanged();
                    return new { ok = true };
                }

                if (_currentUser is not null)
                {
                    var actor = _currentUser;
                    var localSession = _localSession;
                    _currentUser = null;
                    _localSession = null;
                    try
                    {
                        await using var db = _dbFactory.CreateDbContext();
                        await db.AppUsers.Where(u => u.Id == actor.Id && u.RefreshToken == localSession)
                            .ExecuteUpdateAsync(s => s.SetProperty(u => u.RefreshToken, (string?)null)
                                .SetProperty(u => u.RefreshTokenExpiryUtc, (DateTime?)null));
                        await _auditService.LogAsync(
                            actor.Username,
                            actor.FullName,
                            FormatRoleLabel(actor.Role),
                            "Auth.Logout",
                            "AppUser",
                            actor.Username,
                            "Đăng xuất khỏi phiên làm việc.");
                    }
                    catch
                    {
                        // Không chặn đăng xuất nếu ghi log gặp lỗi mạng tạm thời.
                    }
                    NotifyDatabaseStateChanged();
                }
                return new { ok = true };
            }

            case "users.list":
                RequireRoles(UserRole.Admin);
                return IsApiMode
                    ? await _apiClient.GetUsersAsync()
                    : await _authService.GetAllUsersAsync();

            case "users.getByCustomer":
            {
                RequireRoles(UserRole.Admin);
                var customerId = GetInt(p, "customerId");
                return IsApiMode
                    ? await _apiClient.GetUserByCustomerAsync(customerId)
                    : await _authService.GetUserByCustomerIdAsync(customerId);
            }

            case "users.save":
            {
                var actor = RequireRoles(UserRole.Admin);
                var req = DeserializeParams<SaveUserRequest>(p);
                if (IsApiMode)
                {
                    return await _apiClient.SaveUserAsync(req);
                }

                var saved = await _authService.SaveUserAsync(req);
                await LogActorAsync(
                    actor,
                    "User.Save",
                    "AppUser",
                    saved.Username,
                    $"{(req.Id.HasValue ? "Cập nhật" : "Tạo mới")} tài khoản '{saved.Username}' ({saved.FullName}) – vai trò {FormatRoleLabel(saved.Role)}.");
                return saved;
            }

            case "users.changePassword":
            {
                var actor = RequireRoles(UserRole.Admin);
                var userId = GetInt(p, "userId");
                var newPassword = GetString(p, "newPassword") ?? string.Empty;
                if (IsApiMode)
                {
                    return await _apiClient.ChangeUserPasswordAsync(userId, newPassword);
                }

                var updated = await _authService.ChangeUserPasswordAsync(userId, newPassword);
                await LogActorAsync(
                    actor,
                    "User.ChangePassword",
                    "AppUser",
                    updated.Username,
                    $"Quản trị viên đổi mật khẩu cho tài khoản '{updated.Username}' ({updated.FullName}).");
                return updated;
            }

            case "users.setActive":
            {
                var actor = RequireRoles(UserRole.Admin);
                var userId = GetInt(p, "userId");
                var isActive = GetBool(p, "isActive", true);
                if (IsApiMode)
                {
                    await _apiClient.SetUserActiveAsync(userId, isActive);
                    return new { ok = true };
                }

                await _authService.SetUserActiveAsync(userId, isActive);
                await LogActorAsync(
                    actor,
                    "User.SetActive",
                    "AppUser",
                    userId.ToString(),
                    $"{(isActive ? "Kích hoạt lại" : "Khóa")} tài khoản ID={userId}.");
                return new { ok = true };
            }

            case "users.delete":
            {
                var actor = RequireRoles(UserRole.Admin);
                var userId = GetInt(p, "userId");
                if (IsApiMode)
                {
                    await _apiClient.DeleteUserAsync(userId);
                    return new { ok = true };
                }

                await _authService.DeleteUserAsync(userId, actor.Id);
                await LogActorAsync(
                    actor,
                    "User.Delete",
                    "AppUser",
                    userId.ToString(),
                    $"Xóa vĩnh viễn tài khoản ID={userId}.");
                return new { ok = true };
            }

            case "audit.list":
            {
                RequireRoles(UserRole.Admin);
                var searchText = GetString(p, "searchText");
                var action = GetString(p, "action");
                var limit = GetNullableInt(p, "limit") ?? 200;
                return IsApiMode
                    ? await _apiClient.GetAuditLogsAsync(searchText, action, limit)
                    : await _auditService.QueryAsync(searchText, action, limit);
            }

            case "dashboard.overview":
            {
                RequireRoles(UserRole.Admin, UserRole.BillingClerk, UserRole.BranchDirector, UserRole.Cashier, UserRole.MeterReader);
                var year = GetInt(p, "year");
                var month = GetInt(p, "month");
                return IsApiMode
                    ? await _apiClient.GetDashboardOverviewAsync(year, month)
                    : await _dashboardService.GetOverviewAsync(year, month);
            }

            case "customers.search":
            {
                RequireRoles(UserRole.Admin, UserRole.BillingClerk, UserRole.BranchDirector, UserRole.Cashier, UserRole.MeterReader);
                var searchText = GetString(p, "searchText");
                var activeOnly = GetBool(p, "activeOnly", false);
                return IsApiMode
                    ? await _apiClient.SearchCustomersAsync(searchText, activeOnly)
                    : await _customerService.SearchAsync(searchText, activeOnly);
            }

            case "customers.save":
            {
                var actor = RequireRoles(UserRole.Admin, UserRole.MeterReader, UserRole.BillingClerk);
                var req = DeserializeParams<SaveCustomerMeterRequest>(p);
                if (IsApiMode)
                {
                    return await _apiClient.SaveCustomerAsync(req);
                }

                var saved = await _customerService.SaveAsync(req);
                var typeText = saved.CustomerType == CustomerType.Business ? "Kinh doanh" : "Sinh hoạt";
                var accountSuffix = !string.IsNullOrWhiteSpace(req.AccountUsername) && !string.IsNullOrWhiteSpace(saved.LinkedUsername)
                    ? $" – Tài khoản KH: {saved.LinkedUsername}"
                    : string.Empty;
                await LogActorAsync(
                    actor,
                    "Customer.Save",
                    "Customer",
                    saved.CustomerCode,
                    $"{(req.CustomerId.HasValue ? "Cập nhật" : "Tạo mới")} hộ {saved.CustomerCode} ({saved.FullName}, {typeText}) – Công tơ {saved.MeterSerialNumber}{accountSuffix}.");
                return saved;
            }

            case "customers.setActive":
            {
                var actor = RequireRoles(UserRole.Admin, UserRole.MeterReader, UserRole.BillingClerk);
                var meterId = GetInt(p, "meterId");
                var isActive = GetBool(p, "isActive", true);
                if (IsApiMode)
                {
                    await _apiClient.SetMeterActiveAsync(meterId, isActive);
                    return new { ok = true };
                }

                await _customerService.SetActiveAsync(meterId, isActive);
                await LogActorAsync(
                    actor,
                    "Customer.SetActive",
                    "Meter",
                    meterId.ToString(),
                    $"Chuyển công tơ ID={meterId} sang trạng thái {(isActive ? "Đang hoạt động" : "Ngừng sử dụng")}.");
                return new { ok = true };
            }

            case "customers.deleteMeter":
            {
                var actor = RequireRoles(UserRole.Admin, UserRole.MeterReader, UserRole.BillingClerk);
                var meterId = GetInt(p, "meterId");
                var force = GetBool(p, "force", false);
                if (IsApiMode)
                {
                    return await _apiClient.DeleteMeterAsync(meterId, force);
                }

                var deleted = await _customerService.DeleteMeterAsync(meterId, force);
                await LogActorAsync(
                    actor,
                    "Meter.Delete",
                    "Meter",
                    deleted.MeterSerialNumber,
                    deleted.Message);
                return deleted;
            }

            case "customers.replaceMeter":
            {
                var actor = RequireRoles(UserRole.Admin, UserRole.MeterReader, UserRole.BillingClerk);
                var req = DeserializeParams<ReplaceMeterRequest>(p);
                if (IsApiMode)
                {
                    return await _apiClient.ReplaceMeterAsync(req);
                }

                var replaced = await _customerService.ReplaceMeterAsync(req);
                await LogActorAsync(
                    actor,
                    "Meter.Replace",
                    "MeterReplacement",
                    $"{replaced.CustomerCode}:{replaced.NewMeterSerial}",
                    $"Đổi công tơ cho {replaced.CustomerCode} kỳ {PeriodHelper.FormatPeriod(replaced.PeriodYear, replaced.PeriodMonth)}: {replaced.OldMeterSerial} (chốt {replaced.OldMeterFinalIndex}, +{replaced.OldMeterKwh} kWh) → {replaced.NewMeterSerial} (đầu {replaced.NewMeterInitialIndex}).");
                return replaced;
            }

            case "customers.replacements":
            {
                RequireRoles(UserRole.Admin, UserRole.BillingClerk, UserRole.BranchDirector, UserRole.Cashier, UserRole.MeterReader);
                var customerId = GetNullableInt(p, "customerId");
                return IsApiMode
                    ? await _apiClient.GetReplacementsAsync(customerId)
                    : await _customerService.GetReplacementsAsync(customerId);
            }

            case "readings.list":
            {
                RequireRoles(UserRole.Admin, UserRole.BillingClerk, UserRole.BranchDirector, UserRole.Cashier, UserRole.MeterReader);
                var year = GetInt(p, "year");
                var month = GetInt(p, "month");
                var searchText = GetString(p, "searchText");
                return IsApiMode
                    ? await _apiClient.GetReadingsAsync(year, month, searchText)
                    : await _readingService.GetEntriesForPeriodAsync(year, month, searchText);
            }

            case "readings.saveDraft":
            {
                var actor = RequireRoles(UserRole.Admin, UserRole.MeterReader);
                var meterId = GetInt(p, "meterId");
                var year = GetInt(p, "year");
                var month = GetInt(p, "month");
                var newIndex = GetInt(p, "newIndex");
                var expectedRowVersion = GetString(p, "expectedRowVersion");
                if (IsApiMode)
                {
                    return await _apiClient.SaveDraftReadingAsync(meterId, year, month, newIndex, expectedRowVersion);
                }

                var saved = await _readingService.SaveDraftReadingAsync(meterId, year, month, newIndex, expectedRowVersion);
                await LogActorAsync(
                    actor,
                    "Reading.SaveDraft",
                    "MeterReading",
                    $"{meterId}:{PeriodHelper.FormatPeriod(year, month)}",
                    $"Lưu nháp chỉ số công tơ ID={meterId} kỳ {PeriodHelper.FormatPeriod(year, month)}: {saved.OldIndex} → {saved.NewIndex} ({saved.ConsumptionKwh} kWh).");
                return new
                {
                    readingId = saved.Id,
                    meterId = saved.MeterId,
                    oldIndex = saved.OldIndex,
                    newIndex = saved.NewIndex,
                    carryoverKwh = saved.CarryoverKwh,
                    consumptionKwh = saved.ConsumptionKwh,
                    status = saved.Status,
                    rowVersion = saved.RowVersion.Length > 0 ? Convert.ToBase64String(saved.RowVersion) : null
                };
            }

            case "readings.exportTemplateCsv":
            {
                RequireRoles(UserRole.Admin, UserRole.BillingClerk, UserRole.BranchDirector, UserRole.Cashier, UserRole.MeterReader);
                var year = GetInt(p, "year");
                var month = GetInt(p, "month");
                IReadOnlyList<ReadingEntryDto> entries = IsApiMode
                    ? await _apiClient.GetReadingsAsync(year, month, null)
                    : await _readingService.GetEntriesForPeriodAsync(year, month);
                var csv = BuildReadingTemplateCsv(entries);

                string? savedPath = null;
                RunOnUiThread(() =>
                {
                    var dialog = new SaveFileDialog
                    {
                        Title = "Lưu tệp mẫu nhập chỉ số điện (CSV)",
                        Filter = "Tệp CSV (Excel) (*.csv)|*.csv",
                        FileName = $"Mau-GhiDien-{year:0000}{month:00}.csv",
                        DefaultExt = ".csv",
                        AddExtension = true
                    };
                    if (dialog.ShowDialog(_window) == true)
                    {
                        File.WriteAllText(dialog.FileName, csv, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
                        savedPath = dialog.FileName;
                    }
                });

                return new { saved = !string.IsNullOrEmpty(savedPath), filePath = savedPath };
            }

            case "readings.importCsv":
            {
                var actor = RequireRoles(UserRole.Admin, UserRole.MeterReader);
                var year = GetInt(p, "year");
                var month = GetInt(p, "month");

                string? selectedPath = null;
                RunOnUiThread(() =>
                {
                    var dialog = new OpenFileDialog
                    {
                        Title = $"Chọn tệp CSV nhập chỉ số điện kỳ {PeriodHelper.FormatPeriod(year, month)}",
                        Filter = "Tệp CSV (*.csv)|*.csv|Tất cả tệp (*.*)|*.*"
                    };
                    if (dialog.ShowDialog(_window) == true)
                    {
                        selectedPath = dialog.FileName;
                    }
                });

                if (string.IsNullOrEmpty(selectedPath))
                {
                    return new { cancelled = true };
                }

                var parsedRows = ParseReadingImportCsv(selectedPath, out var parseErrors);
                var importResult = IsApiMode
                    ? await _apiClient.ImportDraftReadingsAsync(year, month, parsedRows)
                    : await _readingService.ImportDraftReadingsAsync(year, month, parsedRows);

                var mergedErrors = new List<ReadingImportErrorDto>();
                mergedErrors.AddRange(parseErrors);
                mergedErrors.AddRange(importResult.Errors);

                var finalResult = new ReadingImportResultDto(
                    ImportedCount: importResult.ImportedCount,
                    SkippedCount: importResult.SkippedCount + parseErrors.Count,
                    Errors: mergedErrors);

                if (!IsApiMode)
                {
                    await LogActorAsync(
                        actor,
                        "Reading.ImportCsv",
                        "BillingPeriod",
                        PeriodHelper.FormatPeriod(year, month),
                        $"Nhập chỉ số từ CSV kỳ {PeriodHelper.FormatPeriod(year, month)}: thành công {finalResult.ImportedCount} dòng, bỏ qua {finalResult.SkippedCount} dòng.");
                }

                return new
                {
                    cancelled = false,
                    filePath = selectedPath,
                    importedCount = finalResult.ImportedCount,
                    skippedCount = finalResult.SkippedCount,
                    errors = finalResult.Errors
                };
            }

            case "tariffs.list":
                RequireRoles(UserRole.Admin, UserRole.BillingClerk, UserRole.BranchDirector, UserRole.Cashier, UserRole.MeterReader);
                return IsApiMode
                    ? await _apiClient.GetTariffsAsync()
                    : await _tariffService.GetAllAsync();

            case "tariffs.save":
            {
                var actor = RequireRoles(UserRole.Admin, UserRole.BillingClerk, UserRole.BranchDirector);
                var id = GetNullableInt(p, "id");
                var effectiveYear = GetInt(p, "effectiveYear");
                var effectiveMonth = GetInt(p, "effectiveMonth");
                var sourceLabel = GetString(p, "sourceLabel") ?? string.Empty;
                var vatBasisPoints = GetInt(p, "vatBasisPoints");
                var customerType = GetEnum(p, "customerType", CustomerType.Household);
                var rowVersion = GetString(p, "rowVersion");
                var tiers = p.TryGetProperty("tiers", out var tiersEl)
                    ? JsonSerializer.Deserialize<List<TariffTierSpec>>(tiersEl.GetRawText(), JsonOptions) ?? []
                    : [];

                var req = new SaveTariffVersionRequest(
                    Id: id,
                    EffectiveFrom: new DateOnly(effectiveYear, effectiveMonth, 1),
                    SourceLabel: sourceLabel,
                    VatBasisPoints: vatBasisPoints,
                    Tiers: tiers,
                    CustomerType: customerType,
                    RowVersion: rowVersion);

                if (IsApiMode)
                {
                    return await _apiClient.SaveTariffAsync(req);
                }

                var saved = await _tariffService.SaveAsync(req);
                var groupLabel = saved.CustomerType == CustomerType.Business ? "Kinh doanh" : "Sinh hoạt";
                await LogActorAsync(
                    actor,
                    "Tariff.Save",
                    "TariffVersion",
                    $"{groupLabel}:{CurrencyFormatter.FormatDate(saved.EffectiveFrom)}",
                    $"Lưu biểu giá {groupLabel} hiệu lực {CurrencyFormatter.FormatDate(saved.EffectiveFrom)} ({saved.Tiers.Count} bậc, VAT {CurrencyFormatter.FormatVatPercent(saved.VatBasisPoints)}).");
                return saved;
            }

            case "invoices.list":
            {
                var actor = RequireAuthenticated();
                int? onlyCustomerId = null;
                if (actor.Role == UserRole.Customer)
                {
                    onlyCustomerId = actor.CustomerId
                        ?? throw new DomainValidationException("Tài khoản khách hàng chưa được gắn với hộ mua điện hợp lệ.", "CustomerId");
                }
                var year = GetInt(p, "year");
                var month = GetInt(p, "month");
                var searchText = GetString(p, "searchText");
                var filter = GetEnum(p, "filter", InvoiceListFilter.All);
                return IsApiMode
                    ? await _apiClient.GetInvoicesAsync(year, month, searchText, filter)
                    : await _invoiceService.GetItemsByPeriodAsync(year, month, searchText, filter, onlyCustomerId);
            }

            case "invoices.paidHistory":
            {
                var actor = RequireAuthenticated();
                int? onlyCustomerId = null;
                if (actor.Role == UserRole.Customer)
                {
                    onlyCustomerId = actor.CustomerId
                        ?? throw new DomainValidationException("Tài khoản khách hàng chưa được gắn với hộ mua điện hợp lệ.", "CustomerId");
                }
                var searchText = GetString(p, "searchText");
                return IsApiMode
                    ? await _apiClient.GetPaidHistoryAsync(searchText)
                    : await _invoiceService.GetPaidHistoryAsync(onlyCustomerId, searchText);
            }

            case "invoices.preview":
            {
                var actor = RequireAuthenticated();
                int? onlyCustomerId = null;
                if (actor.Role == UserRole.Customer)
                {
                    onlyCustomerId = actor.CustomerId
                        ?? throw new DomainValidationException("Tài khoản khách hàng chưa được gắn với hộ mua điện hợp lệ.", "CustomerId");
                }
                var readingId = GetInt(p, "readingId");
                return IsApiMode
                    ? await _apiClient.PreviewInvoiceAsync(readingId)
                    : await _invoiceService.PreviewByReadingAsync(readingId, onlyCustomerId);
            }

            case "invoices.detail":
            {
                var actor = RequireAuthenticated();
                int? onlyCustomerId = null;
                if (actor.Role == UserRole.Customer)
                {
                    onlyCustomerId = actor.CustomerId
                        ?? throw new DomainValidationException("Tài khoản khách hàng chưa được gắn với hộ mua điện hợp lệ.", "CustomerId");
                }
                var invoiceId = GetInt(p, "invoiceId");
                return IsApiMode
                    ? await _apiClient.GetInvoiceDetailAsync(invoiceId)
                    : await _invoiceService.GetDetailAsync(invoiceId, onlyCustomerId);
            }

            case "invoices.issue":
            {
                var actor = RequireRoles(UserRole.Admin, UserRole.BillingClerk);
                var readingId = GetInt(p, "readingId");
                if (IsApiMode)
                {
                    return await _apiClient.IssueInvoiceAsync(readingId);
                }

                var issued = await _invoiceService.IssueAsync(readingId);
                await LogActorAsync(
                    actor,
                    "Invoice.Issue",
                    "Invoice",
                    issued.InvoiceNumber,
                    $"Phát hành hóa đơn {issued.InvoiceNumber} cho hộ {issued.CustomerCodeSnapshot} ({CurrencyFormatter.FormatVnd(issued.TotalVnd)}).");
                return issued;
            }

            case "invoices.issueAllDrafts":
            {
                var actor = RequireRoles(UserRole.Admin, UserRole.BillingClerk);
                var year = GetInt(p, "year");
                var month = GetInt(p, "month");
                if (IsApiMode)
                {
                    return await _apiClient.IssueAllDraftsAsync(year, month);
                }

                var res = await _invoiceService.IssueAllDraftsInPeriodAsync(year, month);
                if (res.IssuedCount > 0)
                {
                    await LogActorAsync(
                        actor,
                        "Invoice.BatchIssue",
                        "BillingPeriod",
                        PeriodHelper.FormatPeriod(year, month),
                        $"Phát hành hàng loạt {res.IssuedCount} hóa đơn kỳ {PeriodHelper.FormatPeriod(year, month)}, tổng {CurrencyFormatter.FormatVnd(res.TotalIssuedVnd)}.");
                }
                return res;
            }

            case "invoices.printNative":
            {
                var actor = RequireAuthenticated();
                int? onlyCustomerId = null;
                if (actor.Role == UserRole.Customer)
                {
                    onlyCustomerId = actor.CustomerId
                        ?? throw new DomainValidationException("Tài khoản khách hàng chưa được gắn với hộ mua điện hợp lệ.", "CustomerId");
                }
                var invoiceId = GetInt(p, "invoiceId");
                var detail = (IsApiMode
                    ? await _apiClient.GetInvoiceDetailAsync(invoiceId)
                    : await _invoiceService.GetDetailAsync(invoiceId, onlyCustomerId))
                    ?? throw new DomainValidationException("Không tìm thấy hóa đơn để xem bản in.");
                RunOnUiThread(() => _dialogService.ShowInvoicePrintPreview(detail));
                return new { ok = true };
            }

            case "payments.recordFull":
            {
                var actor = RequireRoles(UserRole.Admin, UserRole.Cashier);
                var invoiceId = GetInt(p, "invoiceId");
                var note = GetString(p, "note");
                var paymentMethod = GetEnum(p, "paymentMethod", PaymentMethod.Cash);
                if (IsApiMode)
                {
                    return await _apiClient.RecordFullPaymentAsync(invoiceId, note, paymentMethod);
                }

                var payment = await _paymentService.RecordFullPaymentAsync(invoiceId, note: note, paymentMethod: paymentMethod);
                await LogActorAsync(
                    actor,
                    "Payment.Collect",
                    "Payment",
                    payment.InvoiceNumber,
                    $"Thu đủ {CurrencyFormatter.FormatVnd(payment.AmountVnd)} phiếu {payment.InvoiceNumber} ({FormatPaymentMethodLabel(payment.PaymentMethod)}).");
                return payment;
            }

            case "reports.period":
            {
                RequireRoles(UserRole.Admin, UserRole.BillingClerk, UserRole.BranchDirector, UserRole.Cashier);
                var year = GetInt(p, "year");
                var month = GetInt(p, "month");
                var filter = GetEnum(p, "filter", PeriodReportFilter.All);
                return IsApiMode
                    ? await _apiClient.GetPeriodReportAsync(year, month, filter)
                    : await _reportService.GetPeriodReportAsync(year, month, filter);
            }

            case "reports.exportCsv":
            {
                RequireRoles(UserRole.Admin, UserRole.BillingClerk, UserRole.BranchDirector, UserRole.Cashier);
                var year = GetInt(p, "year");
                var month = GetInt(p, "month");
                var filter = GetEnum(p, "filter", PeriodReportFilter.All);
                var report = IsApiMode
                    ? await _apiClient.GetPeriodReportAsync(year, month, filter)
                    : await _reportService.GetPeriodReportAsync(year, month, filter);
                var csvContent = BuildPeriodReportCsv(report);

                string? savedPath = null;
                RunOnUiThread(() =>
                {
                    var dialog = new SaveFileDialog
                    {
                        Title = "Xuất báo cáo đối chiếu ra tệp CSV (Excel)",
                        Filter = "Tệp CSV (Excel) (*.csv)|*.csv",
                        FileName = $"BaoCao-DienChiNhanh-{year:0000}{month:00}.csv",
                        DefaultExt = ".csv",
                        AddExtension = true
                    };

                    if (dialog.ShowDialog(_window) == true)
                    {
                        File.WriteAllText(
                            dialog.FileName,
                            csvContent,
                            new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
                        savedPath = dialog.FileName;
                    }
                });

                return new
                {
                    saved = !string.IsNullOrEmpty(savedPath),
                    filePath = savedPath
                };
            }

            case "ai.pickAndOcrMeter":
            {
                RequireRoles(UserRole.Admin, UserRole.MeterReader);
                var oldIndex = GetNullableInt(p, "oldIndex");
                var previousConsumptionKwh = GetNullableInt(p, "previousConsumptionKwh");

                string? selectedPath = null;
                RunOnUiThread(() =>
                {
                    var dialog = new OpenFileDialog
                    {
                        Title = "Chọn ảnh chụp mặt công tơ điện để nhận diện AI/OCR",
                        Filter = "Ảnh công tơ (*.png;*.jpg;*.jpeg;*.webp)|*.png;*.jpg;*.jpeg;*.webp|Tất cả tệp (*.*)|*.*"
                    };
                    if (dialog.ShowDialog(_window) == true)
                    {
                        selectedPath = dialog.FileName;
                    }
                });

                if (string.IsNullOrEmpty(selectedPath))
                {
                    return new { cancelled = true };
                }

                var bytes = await File.ReadAllBytesAsync(selectedPath);
                var ext = Path.GetExtension(selectedPath).ToLowerInvariant();
                var mimeType = ext switch
                {
                    ".jpg" or ".jpeg" => "image/jpeg",
                    ".webp" => "image/webp",
                    _ => "image/png"
                };
                var base64 = Convert.ToBase64String(bytes);
                var fileName = Path.GetFileName(selectedPath);
                var cfg = AiSettingsStore.Load();
                var activeKey = cfg.GetEffectiveApiKey();
                var req = new MeterOcrRequest(
                    ImageBase64: base64,
                    MimeType: mimeType,
                    OldIndex: oldIndex,
                    PreviousConsumptionKwh: previousConsumptionKwh,
                    FileName: fileName,
                    GeminiApiKey: string.IsNullOrWhiteSpace(activeKey) ? null : activeKey,
                    GeminiModel: cfg.GetEffectiveModel(),
                    AiProvider: cfg.Provider,
                    AiApiBaseUrl: cfg.GetEffectiveBaseUrl(),
                    AiProtocol: cfg.GetEffectiveProtocol());

                var result = IsApiMode
                    ? await _apiClient.OcrMeterAsync(req)
                    : await _meterOcrService.AnalyzeMeterImageAsync(req);

                return new
                {
                    cancelled = false,
                    fileName,
                    previewDataUrl = $"data:{mimeType};base64,{base64}",
                    result
                };
            }

            case "app.checkUpdate":
                return await _appUpdateService.CheckForUpdateAsync();

            case "app.downloadUpdate":
            {
                var downloadUrl = GetString(p, "downloadUrl") ?? string.Empty;
                var assetName = GetString(p, "assetName") ?? "DienChiNhanh.Desktop.exe";
                var checksumUrl = GetString(p, "checksumUrl");
                var launchInstaller = GetBool(p, "launchInstaller", true);
                var result = await _appUpdateService.DownloadAndVerifyAsync(
                    downloadUrl,
                    assetName,
                    checksumUrl,
                    launchInstaller,
                    EmitUpdateProgress);

                if (result.WillRestart)
                {
                    _ = Task.Delay(650).ContinueWith(_ =>
                        RunOnUiThread(() => Application.Current?.Shutdown()));
                }

                return result;
            }

            case "app.openExternalUrl":
            {
                var url = (GetString(p, "url") ?? string.Empty).Trim();
                if (!url.StartsWith("https://github.com/", StringComparison.OrdinalIgnoreCase) &&
                    !url.StartsWith("https://aistudio.google.com/", StringComparison.OrdinalIgnoreCase))
                {
                    throw new DomainValidationException("Chỉ cho phép mở liên kết chính thức tới GitHub hoặc Google AI Studio.");
                }

                Process.Start(new ProcessStartInfo
                {
                    FileName = url,
                    UseShellExecute = true
                });
                return new { ok = true };
            }

            case "stage5.getCatalog":
                RequireRoles(UserRole.Admin, UserRole.BillingClerk, UserRole.BranchDirector, UserRole.Cashier, UserRole.MeterReader);
                return IsApiMode
                    ? await _apiClient.GetCatalogAsync()
                    : await _contractService.GetCatalogAsync();

            case "contracts.list":
            {
                RequireRoles(UserRole.Admin, UserRole.MeterReader, UserRole.BillingClerk, UserRole.Cashier, UserRole.BranchDirector);
                var search = GetString(p, "searchText");
                return IsApiMode
                    ? await _apiClient.GetContractsAsync(search)
                    : await _contractService.GetContractsAsync(search);
            }

            case "contracts.save":
            {
                var actor = RequireRoles(UserRole.Admin, UserRole.BillingClerk, UserRole.BranchDirector);
                var req = DeserializeParams<SaveContractRequest>(p);
                if (IsApiMode) return await _apiClient.SaveContractAsync(req);

                var saved = await _contractService.SaveContractAsync(req);
                await LogActorAsync(actor, "Contract.Save", "ElectricityContract", saved.ContractNumber,
                    $"Lưu hợp đồng {saved.ContractNumber} ({saved.HouseholdCount} hộ).");
                return saved;
            }

            case "contracts.getDocument":
            {
                var actor = RequireAuthenticated();
                var customerId = GetInt(p, "customerId");
                var contractId = GetNullableInt(p, "contractId");
                return await LoadContractDocumentBundleAsync(actor, customerId, contractId);
            }

            case "contracts.exportDocx":
            {
                var actor = RequireAuthenticated();
                var customerId = GetInt(p, "customerId");
                var contractId = GetNullableInt(p, "contractId");
                var preferredFormat = (GetString(p, "format") ?? "docx").Trim().ToLowerInvariant();
                var bundle = await LoadContractDocumentBundleAsync(actor, customerId, contractId);
                var stem = BuildSafeContractFileStem(bundle.Document);
                var isLegacyDoc = preferredFormat == "doc";

                string? savedPath = null;
                RunOnUiThread(() =>
                {
                    var dialog = new SaveFileDialog
                    {
                        Title = "Xuất Hợp đồng mua bán điện (Word)",
                        Filter = isLegacyDoc
                            ? "Tệp Word tương thích (*.doc)|*.doc|Tệp Word (*.docx)|*.docx"
                            : "Tệp Word (*.docx)|*.docx|Tệp Word tương thích (*.doc)|*.doc",
                        FileName = isLegacyDoc ? $"{stem}.doc" : $"{stem}.docx",
                        DefaultExt = isLegacyDoc ? ".doc" : ".docx",
                        AddExtension = true
                    };
                    if (dialog.ShowDialog(_window) == true)
                    {
                        savedPath = dialog.FileName;
                    }
                });

                if (string.IsNullOrEmpty(savedPath))
                {
                    return new { saved = false, cancelled = true };
                }

                var actualExt = Path.GetExtension(savedPath).TrimStart('.').ToLowerInvariant();
                if (actualExt == "doc")
                {
                    var docHtml = ContractDocumentGenerator.GenerateWordDocHtml(bundle.Document);
                    File.WriteAllText(savedPath, docHtml, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
                }
                else
                {
                    actualExt = "docx";
                    var docxBytes = ContractDocumentGenerator.GenerateDocxBytes(bundle.Document);
                    File.WriteAllBytes(savedPath, docxBytes);
                }

                await LogActorAsync(
                    actor,
                    "Contract.ExportWord",
                    "ElectricityContract",
                    bundle.Document.ContractNumber,
                    $"Xuất hợp đồng {bundle.Document.ContractNumber} (KH {bundle.Document.CustomerCode}) ra tệp .{actualExt}.");

                return new { saved = true, filePath = savedPath, format = actualExt };
            }

            case "contracts.exportPdf":
            {
                var actor = RequireAuthenticated();
                var customerId = GetInt(p, "customerId");
                var contractId = GetNullableInt(p, "contractId");
                var bundle = await LoadContractDocumentBundleAsync(actor, customerId, contractId);
                var stem = BuildSafeContractFileStem(bundle.Document);

                string? savedPath = null;
                RunOnUiThread(() =>
                {
                    var dialog = new SaveFileDialog
                    {
                        Title = "Xuất Hợp đồng mua bán điện (PDF)",
                        Filter = "Tệp PDF (*.pdf)|*.pdf",
                        FileName = $"{stem}.pdf",
                        DefaultExt = ".pdf",
                        AddExtension = true
                    };
                    if (dialog.ShowDialog(_window) == true)
                    {
                        savedPath = dialog.FileName;
                    }
                });

                if (string.IsNullOrEmpty(savedPath))
                {
                    return new { saved = false, cancelled = true };
                }

                try
                {
                    if (_webView?.Environment is null)
                    {
                        throw new InvalidOperationException("Môi trường WebView2 chưa sẵn sàng để xuất PDF trực tiếp.");
                    }

                    await RunOnUiThreadAsync(() =>
                        ContractPdfExporter.ExportHtmlToPdfAsync(_webView.Environment, bundle.ElectronicHtml, savedPath));

                    await LogActorAsync(
                        actor,
                        "Contract.ExportPdf",
                        "ElectricityContract",
                        bundle.Document.ContractNumber,
                        $"Xuất hợp đồng {bundle.Document.ContractNumber} (KH {bundle.Document.CustomerCode}) ra tệp PDF.");

                    return new { saved = true, filePath = savedPath, format = "pdf" };
                }
                catch (Exception ex)
                {
                    RunOnUiThread(() => _dialogService.ShowContractPrintPreview(bundle.Document));
                    return new
                    {
                        saved = false,
                        fallbackPreviewOpened = true,
                        format = "pdf",
                        message = $"Không thể xuất PDF tự động ({ex.Message}). Đã mở cửa sổ xem trước để lưu PDF qua Microsoft Print to PDF."
                    };
                }
            }

            case "contracts.exportElectronic":
            {
                var actor = RequireAuthenticated();
                var customerId = GetInt(p, "customerId");
                var contractId = GetNullableInt(p, "contractId");
                var format = (GetString(p, "format") ?? "html").Trim().ToLowerInvariant();
                if (format != "xml") format = "html";

                var bundle = await LoadContractDocumentBundleAsync(actor, customerId, contractId);
                var stem = BuildSafeContractFileStem(bundle.Document);

                string? savedPath = null;
                RunOnUiThread(() =>
                {
                    var dialog = new SaveFileDialog
                    {
                        Title = format == "xml"
                            ? "Xuất Hợp đồng điện tử (XML)"
                            : "Xuất Hợp đồng điện tử (HTML bản thể hiện)",
                        Filter = format == "xml"
                            ? "Hợp đồng điện tử XML (*.xml)|*.xml"
                            : "Hợp đồng điện tử HTML (*.html)|*.html",
                        FileName = format == "xml" ? $"{stem}-DienTu.xml" : $"{stem}-DienTu.html",
                        DefaultExt = format == "xml" ? ".xml" : ".html",
                        AddExtension = true
                    };
                    if (dialog.ShowDialog(_window) == true)
                    {
                        savedPath = dialog.FileName;
                    }
                });

                if (string.IsNullOrEmpty(savedPath))
                {
                    return new { saved = false, cancelled = true };
                }

                var content = format == "xml" ? bundle.ElectronicXml : bundle.ElectronicHtml;
                File.WriteAllText(savedPath, content, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

                await LogActorAsync(
                    actor,
                    "Contract.ExportElectronic",
                    "ElectricityContract",
                    bundle.Document.ElectronicContractCode,
                    $"Xuất hợp đồng điện tử {bundle.Document.ElectronicContractCode} ({bundle.Document.ContractNumber}) định dạng .{format}.");

                return new { saved = true, filePath = savedPath, format };
            }

            case "contracts.printNative":
            {
                var actor = RequireAuthenticated();
                var customerId = GetInt(p, "customerId");
                var contractId = GetNullableInt(p, "contractId");
                var bundle = await LoadContractDocumentBundleAsync(actor, customerId, contractId);
                RunOnUiThread(() => _dialogService.ShowContractPrintPreview(bundle.Document));
                return new { ok = true };
            }

            case "contracts.openExportedFile":
            {
                RequireAuthenticated();
                var filePath = (GetString(p, "filePath") ?? string.Empty).Trim();
                if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
                {
                    throw new DomainValidationException("Không tìm thấy tệp hợp đồng đã xuất.");
                }

                var ext = Path.GetExtension(filePath).ToLowerInvariant();
                if (ext is not (".docx" or ".doc" or ".pdf" or ".html" or ".xml"))
                {
                    throw new DomainValidationException("Định dạng tệp không được phép mở từ ứng dụng.");
                }

                Process.Start(new ProcessStartInfo
                {
                    FileName = filePath,
                    UseShellExecute = true
                });
                return new { ok = true };
            }

            case "meters.expiring":
            {
                RequireRoles(UserRole.Admin, UserRole.MeterReader, UserRole.BillingClerk, UserRole.Cashier, UserRole.BranchDirector);
                var days = GetNullableInt(p, "withinDays") ?? 30;
                return IsApiMode
                    ? await _apiClient.GetExpiringMetersAsync(days)
                    : await _contractService.GetMetersExpiringCalibrationAsync(days);
            }

            case "readings.saveAdvanced":
            {
                var actor = RequireRoles(UserRole.Admin, UserRole.MeterReader);
                var req = DeserializeParams<SaveAdvancedReadingRequest>(p);
                if (IsApiMode) return await _apiClient.SaveAdvancedReadingAsync(req);

                var saved = await _inspectionService.SaveAdvancedReadingAsync(req);
                await LogActorAsync(actor, "Reading.SaveAdvanced", "MeterReading", $"{req.MeterId}:{PeriodHelper.FormatPeriod(req.Year, req.Month)}",
                    $"Ghi chỉ số nâng cao {saved.OldIndex} -> {saved.NewIndex} ({saved.ConsumptionKwh} kWh).");
                return new
                {
                    readingId = saved.Id,
                    consumptionKwh = saved.ConsumptionKwh,
                    approvalStatus = saved.ApprovalStatus,
                    anomalyReason = saved.AnomalyReason,
                    deviationPercent = saved.DeviationPercent
                };
            }

            case "readings.syncAmr":
            {
                var actor = RequireRoles(UserRole.Admin, UserRole.MeterReader, UserRole.BillingClerk);
                var year = GetInt(p, "year");
                var month = GetInt(p, "month");
                var routeId = GetNullableInt(p, "readingRouteId");
                if (IsApiMode) return await _apiClient.SyncAmrReadingsAsync(year, month, routeId);

                var res = await _inspectionService.SyncAmrReadingsAsync(year, month, routeId);
                await LogActorAsync(actor, "Reading.SyncAmr", "BillingPeriod", PeriodHelper.FormatPeriod(year, month),
                    $"Đồng bộ AMR: lưu {res.SavedCount}, bất thường {res.AnomalyCount}.");
                return res;
            }

            case "readings.anomalies":
            {
                RequireRoles(UserRole.Admin, UserRole.MeterReader, UserRole.BillingClerk, UserRole.BranchDirector);
                var year = GetInt(p, "year");
                var month = GetInt(p, "month");
                return IsApiMode
                    ? await _apiClient.GetAnomaliesAsync(year, month)
                    : await _inspectionService.GetAnomaliesAsync(year, month);
            }

            case "readings.createInspection":
            {
                var actor = RequireRoles(UserRole.Admin, UserRole.MeterReader, UserRole.BillingClerk);
                var req = DeserializeParams<CreateInspectionTicketRequest>(p);
                if (IsApiMode) return await _apiClient.CreateInspectionTicketAsync(req);

                var ticket = await _inspectionService.CreateInspectionTicketAsync(req);
                await LogActorAsync(actor, "Inspection.Create", "InspectionTicket", ticket.TicketCode,
                    $"Lập phiếu phúc tra {ticket.TicketCode} cho chỉ số ID={req.MeterReadingId}.");
                return ticket;
            }

            case "readings.approve":
            {
                var actor = RequireRoles(UserRole.Admin, UserRole.BillingClerk, UserRole.BranchDirector);
                var readingId = GetInt(p, "readingId");
                var confirmed = GetNullableInt(p, "confirmedNewIndex");
                var findings = GetString(p, "fieldFindings");
                var isRollover = p.TryGetProperty("isRollover", out var rProp) && (rProp.ValueKind == JsonValueKind.True || rProp.ValueKind == JsonValueKind.False)
                    ? rProp.GetBoolean()
                    : (bool?)null;
                var req = new ApproveReadingRequest(readingId, actor.Username, confirmed, findings, null, isRollover);
                if (IsApiMode) return await _apiClient.ApproveReadingAsync(req);

                var approved = await _inspectionService.ApproveReadingAsync(req);
                await LogActorAsync(actor, "Reading.Approve", "MeterReading", readingId.ToString(),
                    $"Phê duyệt chỉ số ID={readingId} ({approved.ConsumptionKwh} kWh).");
                return new { readingId = approved.Id, consumptionKwh = approved.ConsumptionKwh, approvalStatus = approved.ApprovalStatus };
            }

            case "einvoice.runDraft":
            {
                var actor = RequireRoles(UserRole.Admin, UserRole.BillingClerk);
                var req = DeserializeParams<RunDraftBillingRequest>(p);
                if (IsApiMode) return await _apiClient.RunDraftBillingAsync(req);

                var res = await _eInvoiceService.RunDraftBillingAsync(req);
                await LogActorAsync(actor, "Billing.RunDraft", "BillingPeriod", PeriodHelper.FormatPeriod(req.Year, req.Month),
                    $"Chạy tính hóa đơn nháp: tạo {res.CreatedCount}, bỏ qua {res.SkippedCount}.");
                return res;
            }

            case "einvoice.publish":
            {
                var actor = RequireRoles(UserRole.Admin, UserRole.BillingClerk);
                var req = DeserializeParams<PublishEInvoicesRequest>(p);
                if (IsApiMode) return await _apiClient.PublishEInvoicesAsync(req);

                var res = await _eInvoiceService.PublishEInvoicesAsync(req);
                await LogActorAsync(actor, "Billing.Publish", "BillingPeriod", PeriodHelper.FormatPeriod(req.Year, req.Month),
                    $"Phát hành HĐĐT CQT: thành công {res.PublishedCount}, chờ mã {res.PendingTaxCodeCount}.");
                return res;
            }

            case "einvoice.retryTax":
            {
                var actor = RequireRoles(UserRole.Admin, UserRole.BillingClerk);
                var year = GetInt(p, "year");
                var month = GetInt(p, "month");
                if (IsApiMode) return await _apiClient.RetryPendingTaxCodesAsync(year, month);

                var res = await _eInvoiceService.RetryPendingTaxCodesAsync(year, month);
                await LogActorAsync(actor, "Billing.RetryTax", "BillingPeriod", PeriodHelper.FormatPeriod(year, month),
                    $"Retry cấp mã CQT: thành công {res.PublishedCount}.");
                return res;
            }

            case "einvoice.adjust":
            {
                var actor = RequireRoles(UserRole.Admin, UserRole.BillingClerk);
                var req = DeserializeParams<CreateAdjustmentInvoiceRequest>(p);
                if (IsApiMode) return await _apiClient.AdjustInvoiceAsync(req);

                var res = await _eInvoiceService.CreateAdjustmentInvoiceAsync(req);
                await LogActorAsync(actor, "Invoice.Adjust", "Invoice", res.InvoiceNumber,
                    $"Lập hóa đơn điều chỉnh/thay thế {res.InvoiceNumber} từ HĐ ID={req.OriginalInvoiceId}.");
                return res;
            }

            case "einvoice.getXml":
            {
                RequireRoles(UserRole.Admin, UserRole.BillingClerk, UserRole.BranchDirector, UserRole.Cashier, UserRole.MeterReader);
                var invoiceId = GetInt(p, "invoiceId");
                var xml = IsApiMode
                    ? await _apiClient.GetInvoiceXmlAsync(invoiceId)
                    : await _eInvoiceService.GetInvoiceXmlAsync(invoiceId)
                        ?? throw new DomainValidationException("Không tìm thấy hóa đơn cần xuất XML.");
                return new { xml };
            }

            case "payments.createQr":
            {
                var actor = RequireAuthenticated();
                var invoiceId = GetInt(p, "invoiceId");
                int? onlyCustomerId = actor.Role == UserRole.Customer ? actor.CustomerId ?? throw new DomainValidationException("Thiếu liên kết khách hàng.") : null;
                return IsApiMode
                    ? await _apiClient.CreateDynamicQrAsync(invoiceId)
                    : await _vietQrPaymentService.CreateDynamicQrAsync(invoiceId, onlyCustomerId);
            }

            case "payments.verifySePay":
            {
                var actor = RequireAuthenticated();
                var invoiceId = GetInt(p, "invoiceId");
                if (IsApiMode) return await _apiClient.VerifySePayPaymentAsync(invoiceId);

                int? onlyCustomerId = actor.Role == UserRole.Customer ? actor.CustomerId ?? throw new DomainValidationException("Thiếu liên kết khách hàng.") : null;
                var res = await _sePayService.VerifyInvoicePaymentAsync(invoiceId, onlyCustomerId);
                if (res.Paid && !res.AlreadyPaid)
                {
                    await LogActorAsync(actor, "Payment.SePayAuto", "Invoice", res.InvoiceNumber, res.Message);
                }
                return onlyCustomerId.HasValue ? res with { MatchedContent = null, CheckedTransactionCount = 0 } : res;
            }

            case "payments.exportReceiptPdf":
            {
                var actor = RequireAuthenticated();
                int? onlyCustomerId = null;
                if (actor.Role == UserRole.Customer)
                {
                    onlyCustomerId = actor.CustomerId
                        ?? throw new DomainValidationException("Tài khoản khách hàng chưa được gắn với hộ mua điện hợp lệ.", "CustomerId");
                }

                var invoiceId = GetInt(p, "invoiceId");
                var detail = (IsApiMode
                    ? await _apiClient.GetInvoiceDetailAsync(invoiceId)
                    : await _invoiceService.GetDetailAsync(invoiceId, onlyCustomerId))
                    ?? throw new DomainValidationException("Không tìm thấy hóa đơn để xuất giấy xác nhận thanh toán.");

                if (!detail.IsPaid || !detail.PaidAt.HasValue)
                {
                    throw new DomainValidationException("Hóa đơn chưa được thanh toán nên chưa thể xuất giấy xác nhận thanh toán.");
                }

                var html = IsApiMode
                    ? await _apiClient.GetPaymentReceiptHtmlAsync(invoiceId)
                    : PaymentReceiptGenerator.GenerateReceiptHtml(detail.ToPaymentReceiptData());

                var stem = SanitizeFileStem($"XacNhanThanhToan-{detail.InvoiceNumber}-{detail.CustomerCodeSnapshot}");
                string? savedPath = null;
                RunOnUiThread(() =>
                {
                    var dialog = new SaveFileDialog
                    {
                        Title = "Xuất Giấy xác nhận thanh toán (PDF)",
                        Filter = "Tệp PDF (*.pdf)|*.pdf",
                        FileName = $"{stem}.pdf",
                        DefaultExt = ".pdf",
                        AddExtension = true
                    };
                    if (dialog.ShowDialog(_window) == true)
                    {
                        savedPath = dialog.FileName;
                    }
                });

                if (string.IsNullOrEmpty(savedPath))
                {
                    return new { saved = false, cancelled = true };
                }

                try
                {
                    if (_webView?.Environment is null)
                    {
                        throw new InvalidOperationException("Môi trường WebView2 chưa sẵn sàng để xuất PDF trực tiếp.");
                    }

                    await RunOnUiThreadAsync(() =>
                        ContractPdfExporter.ExportHtmlToPdfAsync(_webView.Environment, html, savedPath));

                    await LogActorAsync(
                        actor,
                        "Payment.ExportReceiptPdf",
                        "Invoice",
                        detail.InvoiceNumber,
                        $"Xuất giấy xác nhận thanh toán PDF cho hóa đơn {detail.InvoiceNumber} (KH {detail.CustomerCodeSnapshot}): {savedPath}");

                    return new { saved = true, filePath = savedPath, format = "pdf" };
                }
                catch (Exception ex)
                {
                    RunOnUiThread(() => _dialogService.ShowInvoicePrintPreview(detail));
                    return new
                    {
                        saved = false,
                        fallbackPreviewOpened = true,
                        format = "pdf",
                        message = $"Không thể xuất PDF tự động ({ex.Message}). Đã mở cửa sổ xem trước để lưu PDF qua Microsoft Print to PDF."
                    };
                }
            }

            case "sepay.getSettings":
            {
                RequireRoles(UserRole.Admin);
                return IsApiMode
                    ? await _apiClient.GetSePaySettingsAsync()
                    : SePayConfig.LoadView();
            }

            case "sepay.saveSettings":
            {
                var actor = RequireRoles(UserRole.Admin);
                var req = DeserializeParams<SaveSePaySettingsRequest>(p);
                if (IsApiMode) return await _apiClient.SaveSePaySettingsAsync(req);

                var saved = SePayConfig.SaveSettings(req);
                await LogActorAsync(actor, "SePay.UpdateConfig", "SePayConfig", saved.AccountNumber,
                    $"Cập nhật cấu hình SePay ({saved.BankName} - {saved.AccountNumber}).");
                return saved;
            }

            case "sepay.testConnection":
            {
                RequireRoles(UserRole.Admin);
                var apiToken = GetString(p, "apiToken");
                return IsApiMode
                    ? await _apiClient.TestSePayConnectionAsync(apiToken)
                    : await _sePayService.TestConnectionAsync(apiToken);
            }

            case "payments.reconcile":
            {
                var actor = RequireRoles(UserRole.Admin, UserRole.Cashier);
                var rows = p.TryGetProperty("rows", out var rowsEl)
                    ? JsonSerializer.Deserialize<List<BankStatementRow>>(rowsEl.GetRawText(), JsonOptions) ?? []
                    : [];
                if (IsApiMode) return await _apiClient.ReconcileBankStatementAsync(rows);

                var res = await _vietQrPaymentService.ReconcileBankStatementAsync(rows);
                await LogActorAsync(actor, "Payment.Reconcile", "Payment", DateTime.Now.ToString("yyyyMMdd"),
                    $"Đối soát sao kê: khớp {res.MatchedCount}, lệch {res.MismatchCount}.");
                return res;
            }

            case "cutoffs.list":
            {
                RequireRoles(UserRole.Admin, UserRole.MeterReader, UserRole.BillingClerk, UserRole.Cashier, UserRole.BranchDirector);
                var statusRaw = GetString(p, "status");
                CutoffOrderStatus? status = !string.IsNullOrWhiteSpace(statusRaw) && Enum.TryParse<CutoffOrderStatus>(statusRaw, true, out var parsed)
                    ? parsed
                    : null;
                return IsApiMode
                    ? await _apiClient.GetCutoffOrdersAsync(status)
                    : await _debtCutoffService.GetCutoffOrdersAsync(status);
            }

            case "cutoffs.scanOverdue":
            {
                var actor = RequireRoles(UserRole.Admin, UserRole.Cashier, UserRole.BillingClerk);
                if (IsApiMode) return await _apiClient.ScanOverdueAsync();

                var res = await _debtCutoffService.ScanOverdueAndRemindAsync();
                await LogActorAsync(actor, "Debt.ScanOverdue", "Invoice", DateTime.Now.ToString("yyyyMMdd"),
                    $"Quét quá hạn: đánh dấu {res.MarkedOverdueCount}, nhắc lần 1: {res.Reminder1SentCount}, nhắc lần 2: {res.Reminder2SentCount}.");
                return res;
            }

            case "cutoffs.propose":
            {
                var actor = RequireRoles(UserRole.Admin, UserRole.BillingClerk);
                var invoiceId = GetInt(p, "invoiceId");
                var note = GetString(p, "note");
                if (IsApiMode) return await _apiClient.ProposeCutoffAsync(invoiceId, note);

                var res = await _debtCutoffService.ProposeCutoffAsync(new ProposeCutoffRequest(invoiceId, actor.Username, note));
                await LogActorAsync(actor, "Cutoff.Propose", "CutoffOrder", res.OrderCode, $"Đề xuất cắt điện {res.OrderCode}.");
                return res;
            }

            case "cutoffs.approve":
            {
                var actor = RequireRoles(UserRole.Admin, UserRole.BranchDirector);
                var orderId = GetInt(p, "orderId");
                if (IsApiMode) return await _apiClient.ApproveCutoffAsync(orderId);

                var res = await _debtCutoffService.ApproveCutoffAsync(orderId, actor.Username);
                await LogActorAsync(actor, "Cutoff.Approve", "CutoffOrder", res.OrderCode, $"Duyệt lệnh cắt điện {res.OrderCode}.");
                return res;
            }

            case "cutoffs.execute":
            {
                var actor = RequireRoles(UserRole.Admin, UserRole.MeterReader);
                var orderId = GetInt(p, "orderId");
                var sealCode = GetString(p, "sealCode");
                if (IsApiMode) return await _apiClient.ExecuteCutoffAsync(orderId, sealCode);

                var res = await _debtCutoffService.ExecuteCutoffAsync(new ExecuteCutoffRequest(orderId, actor.Username, sealCode));
                await LogActorAsync(actor, "Cutoff.Execute", "CutoffOrder", orderId.ToString(), res.Message);
                return res;
            }

            case "cutoffs.reconnect":
            {
                var actor = RequireRoles(UserRole.Admin, UserRole.MeterReader);
                var orderId = GetInt(p, "orderId");
                if (IsApiMode) return await _apiClient.ReconnectCutoffAsync(orderId);

                var res = await _debtCutoffService.ExecuteReconnectAsync(orderId, actor.Username);
                await LogActorAsync(actor, "Cutoff.Reconnect", "CutoffOrder", res.OrderCode, $"Đóng điện trở lại theo lệnh {res.OrderCode}.");
                return res;
            }

            case "reports.vatAging":
            {
                RequireRoles(UserRole.Admin, UserRole.BillingClerk, UserRole.Cashier, UserRole.BranchDirector);
                var year = GetInt(p, "year");
                var month = GetInt(p, "month");
                return IsApiMode
                    ? await _apiClient.GetVatAndDebtAgingReportAsync(year, month)
                    : await _customerPortalService.GetVatAndDebtAgingReportAsync(year, month);
            }

            case "notifications.list":
            {
                RequireRoles(UserRole.Admin, UserRole.MeterReader, UserRole.BillingClerk, UserRole.Cashier, UserRole.BranchDirector);
                var customerId = GetNullableInt(p, "customerId");
                var limit = GetNullableInt(p, "limit") ?? 100;
                return IsApiMode
                    ? await _apiClient.GetNotificationsAsync(customerId, limit)
                    : await _customerPortalService.GetNotificationsAsync(customerId, limit);
            }

            case "portalRequests.list":
            {
                RequireRoles(UserRole.Admin, UserRole.BillingClerk, UserRole.BranchDirector);
                return IsApiMode
                    ? await _apiClient.GetPortalRequestsAsync()
                    : await _customerPortalService.GetRequestsAsync();
            }

            case "portalRequests.resolve":
            {
                var actor = RequireRoles(UserRole.Admin, UserRole.BillingClerk, UserRole.BranchDirector);
                var requestId = GetInt(p, "requestId");
                var responseNote = GetString(p, "responseNote") ?? string.Empty;
                if (IsApiMode) return await _apiClient.ResolvePortalRequestAsync(requestId, responseNote);

                var resolved = await _customerPortalService.ResolveRequestAsync(requestId, responseNote);
                await LogActorAsync(actor, "PortalRequest.Resolve", "CustomerRequest", resolved.RequestCode, $"Xử lý yêu cầu {resolved.RequestCode}.");
                return resolved;
            }

            default:
                throw new DomainValidationException($"Phương thức RPC không được hỗ trợ: {method}");
        }
    }

    private UserDto RequireAuthenticated() =>
        _currentUser ?? throw new DomainValidationException("Phiên làm việc đã hết hạn hoặc chưa đăng nhập.");

    private UserDto RequireRoles(params UserRole[] allowedRoles)
    {
        var user = RequireAuthenticated();
        if (!allowedRoles.Contains(user.Role))
        {
            throw new DomainValidationException(
                $"Tài khoản '{user.Username}' ({FormatRoleLabel(user.Role)}) không có quyền thực hiện thao tác này.");
        }

        return user;
    }

    private Task LogActorAsync(
        UserDto actor,
        string action,
        string entityType,
        string entityKey,
        string summary) =>
        _auditService.LogAsync(
            actor.Username,
            actor.FullName,
            FormatRoleLabel(actor.Role),
            action,
            entityType,
            entityKey,
            summary);

    private static string FormatRoleLabel(UserRole role) => role switch
    {
        UserRole.Admin => "Quản trị viên",
        UserRole.MeterReader => "NV Ghi điện",
        UserRole.BillingClerk => "NV Kinh doanh",
        UserRole.Cashier => "Thu ngân",
        UserRole.BranchDirector => "Giám đốc Chi nhánh",
        UserRole.Customer => "Khách hàng",
        _ => role.ToString()
    };

    private static string FormatPaymentMethodLabel(PaymentMethod method) => method switch
    {
        PaymentMethod.BankTransfer => "Chuyển khoản VietQR",
        PaymentMethod.EWallet => "Ví điện tử",
        _ => "Tiền mặt"
    };

    private static string BuildReadingTemplateCsv(IReadOnlyList<ReadingEntryDto> entries)
    {
        var sb = new StringBuilder();
        sb.AppendLine("MaKhachHang,HoTen,SoCongTo,ChiSoCu,ChiSoMoi");
        foreach (var entry in entries)
        {
            if (!string.IsNullOrEmpty(entry.BlockingReason) || entry.Status == ReadingStatus.Issued)
            {
                continue;
            }

            sb.AppendLine(string.Join(",",
                EscapeCsv(entry.CustomerCode),
                EscapeCsv(entry.CustomerName),
                EscapeCsv(entry.MeterSerialNumber),
                entry.OldIndex?.ToString() ?? string.Empty,
                entry.NewIndex?.ToString() ?? string.Empty));
        }

        return sb.ToString();
    }

    private static List<ReadingImportRowInput> ParseReadingImportCsv(
        string filePath,
        out List<ReadingImportErrorDto> parseErrors)
    {
        var rows = new List<ReadingImportRowInput>();
        parseErrors = new List<ReadingImportErrorDto>();

        var lines = File.ReadAllLines(filePath, Encoding.UTF8);
        for (var i = 0; i < lines.Length; i++)
        {
            var rawLine = lines[i].Trim();
            if (string.IsNullOrWhiteSpace(rawLine))
            {
                continue;
            }

            var cols = SplitCsvLine(rawLine);
            if (i == 0 && cols.Count >= 2 &&
                (cols[0].Contains("Ma", StringComparison.OrdinalIgnoreCase) ||
                 cols[0].Contains("Code", StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            // Hỗ trợ cả mẫu 5 cột (MaKhachHang,HoTen,SoCongTo,ChiSoCu,ChiSoMoi) lẫn file gọn 2 cột (MaKhachHang,ChiSoMoi)
            var identifier = cols.Count > 0 ? cols[0].Trim() : string.Empty;
            var newIndexRaw = cols.Count >= 5 ? cols[4].Trim()
                : cols.Count >= 2 ? cols[^1].Trim()
                : string.Empty;

            if (string.IsNullOrWhiteSpace(newIndexRaw))
            {
                continue;
            }

            if (!int.TryParse(newIndexRaw, out var newIndex) || newIndex < 0)
            {
                parseErrors.Add(new ReadingImportErrorDto(
                    i + 1,
                    string.IsNullOrWhiteSpace(identifier) ? "(Trống)" : identifier,
                    $"Giá trị chỉ số mới '{newIndexRaw}' không phải số nguyên không âm."));
                continue;
            }

            rows.Add(new ReadingImportRowInput(i + 1, identifier, newIndex));
        }

        return rows;
    }

    private static List<string> SplitCsvLine(string line)
    {
        // Tự động nhận diện dấu phân cách ',' hoặc ';' (Excel vùng VN/EU hay dùng ';')
        var delimiter = line.Contains(',') || !line.Contains(';') ? ',' : ';';
        var result = new List<string>();
        var current = new StringBuilder();
        var inQuotes = false;

        for (var i = 0; i < line.Length; i++)
        {
            var ch = line[i];
            if (ch == '"')
            {
                if (inQuotes && i + 1 < line.Length && line[i + 1] == '"')
                {
                    current.Append('"');
                    i++;
                }
                else
                {
                    inQuotes = !inQuotes;
                }
            }
            else if (ch == delimiter && !inQuotes)
            {
                result.Add(current.ToString());
                current.Clear();
            }
            else
            {
                current.Append(ch);
            }
        }

        result.Add(current.ToString());
        return result;
    }

    private static string BuildPeriodReportCsv(PeriodReportDto report)
    {
        var sb = new StringBuilder();
        sb.AppendLine("Số phiếu,Mã hộ,Khách hàng,Số công tơ,Chỉ số cũ,Chỉ số mới,Sản lượng (kWh),Tổng tiền (VND),Trạng thái,Đã thu (VND),Ngày thu,Ngày phát hành");
        foreach (var row in report.Rows)
        {
            var status = row.IsPaid ? "Đã thu" : "Chưa thu";
            var paidAt = row.PaidAt.HasValue ? CurrencyFormatter.FormatDateTime(row.PaidAt.Value) : string.Empty;
            var issuedAt = CurrencyFormatter.FormatDateTime(row.IssuedAt);
            sb.AppendLine(string.Join(",",
                EscapeCsv(row.InvoiceNumber),
                EscapeCsv(row.CustomerCode),
                EscapeCsv(row.CustomerName),
                EscapeCsv(row.MeterSerialNumber),
                row.OldIndex,
                row.NewIndex,
                row.ConsumptionKwh,
                row.TotalVnd,
                EscapeCsv(status),
                row.PaidAmountVnd,
                EscapeCsv(paidAt),
                EscapeCsv(issuedAt)));
        }

        sb.AppendLine();
        sb.AppendLine($"\"Tổng kỳ {PeriodHelper.FormatPeriod(report.Year, report.Month)}\",,,,,,{report.TotalKwh},{report.TotalReceivableVnd},\"Đã thu: {report.TotalCollectedVnd} | Còn nợ: {report.TotalRemainingVnd}\",,,");
        return sb.ToString();
    }

    private static string EscapeCsv(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return "\"\"";
        }

        return $"\"{value.Replace("\"", "\"\"")}\"";
    }

    private object BuildAppInfo()
    {
        var version = Assembly.GetExecutingAssembly().GetName().Version;
        var versionText = version is not null ? $"{version.Major}.{version.Minor}.{version.Build}" : "5.0.12";
        var current = _dbFactory.CurrentSettings;
        var isAdmin = _currentUser?.Role == UserRole.Admin;

        return new
        {
            version = versionText,
            connectionMode = string.IsNullOrWhiteSpace(current.ConnectionMode) ? "DirectSql" : current.ConnectionMode,
            apiBaseUrl = string.IsNullOrWhiteSpace(current.ApiBaseUrl) ? "http://localhost:5088" : current.ApiBaseUrl,
            signalRConnected = _apiClient.IsSignalRConnected,
            server = isAdmin ? current.Server : string.Empty,
            database = isAdmin ? current.Database : string.Empty,
            useWindowsAuth = isAdmin ? current.UseWindowsAuth : true,
            initializing = _dbState.IsInitializing,
            connected = _dbState.IsConnected,
            connectionError = _dbState.ConnectionError,
            configPath = isAdmin ? DatabaseConfig.GetConfigFilePath() : string.Empty
        };
    }

    private DatabaseConnectionSettings ParseDbSettings(JsonElement p)
    {
        var current = _dbFactory.CurrentSettings;
        var modeRaw = (GetString(p, "connectionMode") ?? "DirectSql").Trim();
        var connectionMode = string.Equals(modeRaw, "ApiServer", StringComparison.OrdinalIgnoreCase)
            ? "ApiServer"
            : "DirectSql";
        var apiBaseUrl = (GetString(p, "apiBaseUrl") ?? current.ApiBaseUrl).Trim().TrimEnd('/');

        var server = (GetString(p, "server") ?? current.Server).Trim();
        var database = (GetString(p, "database") ?? current.Database).Trim();
        var useWindowsAuth = GetBool(p, "useWindowsAuth", current.UseWindowsAuth);
        var username = (GetString(p, "username") ?? current.Username).Trim();
        var password = GetString(p, "password") ?? current.Password;
        var trustServerCertificate = GetBool(p, "trustServerCertificate", current.TrustServerCertificate);

        if (connectionMode == "ApiServer")
        {
            if (string.IsNullOrWhiteSpace(apiBaseUrl) ||
                (!apiBaseUrl.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
                 !apiBaseUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase)))
            {
                throw new DomainValidationException(
                    "Địa chỉ API Server phải bắt đầu bằng http:// hoặc https://",
                    "apiBaseUrl");
            }
        }
        else
        {
            if (string.IsNullOrWhiteSpace(server))
            {
                throw new DomainValidationException("Tên máy chủ SQL Server không được để trống.", "server");
            }

            if (string.IsNullOrWhiteSpace(database))
            {
                throw new DomainValidationException("Tên cơ sở dữ liệu (Database) không được để trống.", "database");
            }

            if (!useWindowsAuth && string.IsNullOrWhiteSpace(username))
            {
                throw new DomainValidationException("Tên đăng nhập SQL Server không được để trống.", "username");
            }
        }

        return new DatabaseConnectionSettings(
            Server: server,
            Database: database,
            UseWindowsAuth: useWindowsAuth,
            Username: username,
            Password: password,
            TrustServerCertificate: trustServerCertificate,
            ConnectionMode: connectionMode,
            ApiBaseUrl: apiBaseUrl);
    }

    private async Task<ContractDocumentBundleDto> LoadContractDocumentBundleAsync(
        UserDto actor,
        int customerId,
        int? contractId)
    {
        int? onlyCustomerId = null;
        if (actor.Role == UserRole.Customer)
        {
            onlyCustomerId = actor.CustomerId
                ?? throw new DomainValidationException("Tài khoản khách hàng chưa được gắn với hộ mua điện hợp lệ.", "CustomerId");
            if (onlyCustomerId.Value != customerId)
            {
                throw new DomainValidationException("Bạn chỉ được xem hợp đồng thuộc hộ mua điện của mình.", "CustomerId");
            }
        }

        return IsApiMode
            ? await _apiClient.GetContractDocumentAsync(customerId, contractId)
            : await _contractService.GetContractDocumentAsync(customerId, contractId, onlyCustomerId);
    }

    private static string BuildSafeContractFileStem(ContractDocumentData doc) =>
        SanitizeFileStem($"HopDong-{doc.ContractNumber}-{doc.CustomerCode}");

    private static string SanitizeFileStem(string raw)
    {
        var invalid = Path.GetInvalidFileNameChars();
        return new string(raw.Select(ch => invalid.Contains(ch) || ch == '/' || ch == '\\' ? '-' : ch).ToArray());
    }

    private void RunOnUiThread(Action action)
    {
        if (_window is null || _window.Dispatcher.CheckAccess())
        {
            action();
        }
        else
        {
            _window.Dispatcher.Invoke(action);
        }
    }

    private Task RunOnUiThreadAsync(Func<Task> action)
    {
        if (_window is null || _window.Dispatcher.CheckAccess())
        {
            return action();
        }

        return _window.Dispatcher.InvokeAsync(action).Task.Unwrap();
    }

    private Task SendSuccessAsync(string? id, object? data)
    {
        if (string.IsNullOrEmpty(id) || _webView is null || _window is null)
        {
            return Task.CompletedTask;
        }

        var json = JsonSerializer.Serialize(new { id, ok = true, data }, JsonOptions);
        return _window.Dispatcher.InvokeAsync(() => _webView.PostWebMessageAsJson(json)).Task;
    }

    private Task SendErrorAsync(string? id, string message, string? field)
    {
        if (string.IsNullOrEmpty(id) || _webView is null || _window is null)
        {
            return Task.CompletedTask;
        }

        var json = JsonSerializer.Serialize(new { id, ok = false, error = message, field }, JsonOptions);
        return _window.Dispatcher.InvokeAsync(() => _webView.PostWebMessageAsJson(json)).Task;
    }

    private static T DeserializeParams<T>(JsonElement p)
    {
        if (p.ValueKind != JsonValueKind.Object)
        {
            throw new DomainValidationException("Tham số gửi lên không hợp lệ.");
        }

        return JsonSerializer.Deserialize<T>(p.GetRawText(), JsonOptions)
            ?? throw new DomainValidationException("Không thể đọc dữ liệu yêu cầu.");
    }

    private static string? GetString(JsonElement p, string name) =>
        p.ValueKind == JsonValueKind.Object &&
        p.TryGetProperty(name, out var prop) &&
        prop.ValueKind == JsonValueKind.String
            ? prop.GetString()
            : null;

    private static bool GetBool(JsonElement p, string name, bool fallback) =>
        p.ValueKind == JsonValueKind.Object &&
        p.TryGetProperty(name, out var prop) &&
        (prop.ValueKind == JsonValueKind.True || prop.ValueKind == JsonValueKind.False)
            ? prop.GetBoolean()
            : fallback;

    private static int GetInt(JsonElement p, string name)
    {
        if (p.ValueKind == JsonValueKind.Object &&
            p.TryGetProperty(name, out var prop) &&
            prop.TryGetInt32(out var val))
        {
            return val;
        }

        throw new DomainValidationException($"Thiếu hoặc sai định dạng tham số '{name}'.");
    }

    private static int? GetNullableInt(JsonElement p, string name)
    {
        if (p.ValueKind != JsonValueKind.Object || !p.TryGetProperty(name, out var prop))
        {
            return null;
        }

        if (prop.ValueKind == JsonValueKind.Null || prop.ValueKind == JsonValueKind.Undefined)
        {
            return null;
        }

        return prop.TryGetInt32(out var val) ? val : null;
    }

    private static TEnum GetEnum<TEnum>(JsonElement p, string name, TEnum fallback)
        where TEnum : struct, Enum
    {
        var raw = GetString(p, name);
        return !string.IsNullOrWhiteSpace(raw) && Enum.TryParse<TEnum>(raw, ignoreCase: true, out var parsed)
            ? parsed
            : fallback;
    }
}
