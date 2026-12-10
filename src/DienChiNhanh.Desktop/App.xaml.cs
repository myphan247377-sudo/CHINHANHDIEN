using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Threading;
using DienChiNhanh.Data;
using DienChiNhanh.Data.Services;
using DienChiNhanh.Desktop.ApiClient;
using DienChiNhanh.Desktop.Services;
using DienChiNhanh.Desktop.WebBridge;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace DienChiNhanh.Desktop;

/// <summary>
/// Điểm khởi chạy ứng dụng WPF + WebView2, cấu hình văn hóa vi-VN, DI, khởi động tức thì và kết nối SQL Server.
/// </summary>
public partial class App : Application
{
    private ServiceProvider? _serviceProvider;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnDomainUnhandledException;

        var viCulture = CultureInfo.GetCultureInfo("vi-VN");
        CultureInfo.DefaultThreadCurrentCulture = viCulture;
        CultureInfo.DefaultThreadCurrentUICulture = viCulture;
        FrameworkElement.LanguageProperty.OverrideMetadata(
            typeof(FrameworkElement),
            new FrameworkPropertyMetadata(XmlLanguage.GetLanguage(viCulture.IetfLanguageTag)));

        var initialDbSettings = DatabaseConfig.LoadSettings();
        var dynamicFactory = new DynamicAppDbContextFactory(initialDbSettings);
        var dbState = new DatabaseConnectionState { IsInitializing = true };
        var apiClient = new BranchApiClient();
        apiClient.ConfigureBaseUrl(initialDbSettings.ApiBaseUrl);

        var services = new ServiceCollection();
        services.AddSingleton(dynamicFactory);
        services.AddSingleton<IDbContextFactory<AppDbContext>>(dynamicFactory);
        services.AddSingleton(dbState);
        services.AddSingleton(apiClient);

        services.AddSingleton<CustomerMeterService>();
        services.AddSingleton<ReadingService>();
        services.AddSingleton<TariffService>();
        services.AddSingleton<InvoiceService>();
        services.AddSingleton<PaymentService>();
        services.AddSingleton<ReportService>();
        services.AddSingleton<DashboardService>();
        services.AddSingleton<AuthService>();
        services.AddSingleton<AuditService>();
        services.AddSingleton<MeterOcrService>();
        services.AddSingleton<ContractService>();
        services.AddSingleton<InspectionService>();
        services.AddSingleton<EInvoiceService>();
        services.AddSingleton<VietQrPaymentService>();
        services.AddSingleton<SePayVerificationService>();
        services.AddSingleton<DebtCutoffService>();
        services.AddSingleton<CustomerPortalService>();
        services.AddSingleton<AppUpdateService>();
        services.AddSingleton<IUserDialogService, WpfUserDialogService>();

        services.AddSingleton<WebBridgeHandler>();
        services.AddSingleton<MainWindow>();

        _serviceProvider = services.BuildServiceProvider();

        try
        {
            var mainWindow = _serviceProvider.GetRequiredService<MainWindow>();
            MainWindow = mainWindow;
            mainWindow.Show();
        }
        catch (Exception ex)
        {
            LogUnhandledError(ex);
            MessageBox.Show(
                $"Không thể mở cửa sổ chính ứng dụng:\n{ex.Message}",
                "Lỗi khởi động – Electricity bill ProMax",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            Shutdown(-1);
            return;
        }

        // Khởi tạo kết nối & migration nền (DirectSql) hoặc kiểm tra API Server (ApiServer) để cửa sổ hiển thị ngay lập tức (< 0.5s).
        var bridge = _serviceProvider.GetRequiredService<WebBridgeHandler>();
        try
        {
            if (string.Equals(initialDbSettings.ConnectionMode, "ApiServer", StringComparison.OrdinalIgnoreCase))
            {
                await apiClient.CheckHealthAsync(initialDbSettings.ApiBaseUrl);
                dbState.IsConnected = true;
                dbState.ConnectionError = null;
            }
            else
            {
                await DatabaseInitializer.InitializeAsync(dynamicFactory);
                dbState.IsConnected = true;
                dbState.ConnectionError = null;
            }
        }
        catch (Exception ex)
        {
            LogUnhandledError(ex);
            dbState.IsConnected = false;
            dbState.ConnectionError = string.Equals(initialDbSettings.ConnectionMode, "ApiServer", StringComparison.OrdinalIgnoreCase)
                ? $"Không thể kết nối API Server: {ex.Message}"
                : $"Không thể kết nối máy chủ SQL Server: {ex.Message}";
        }
        finally
        {
            dbState.IsInitializing = false;
            bridge.NotifyDatabaseStateChanged();
        }
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        LogUnhandledError(e.Exception);
        e.Handled = true;
        MessageBox.Show(
            $"Đã xảy ra lỗi không mong muốn:\n{e.Exception.Message}\n\nChi tiết đã được ghi vào nhật ký ứng dụng.",
            "Thông báo lỗi – Điện Chi Nhánh",
            MessageBoxButton.OK,
            MessageBoxImage.Error);
    }

    private static void OnDomainUnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        if (e.ExceptionObject is Exception ex)
        {
            LogUnhandledError(ex);
        }
    }

    private static void LogUnhandledError(Exception ex)
    {
        try
        {
            var logDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "DienChiNhanh",
                "logs");
            Directory.CreateDirectory(logDir);
            var logPath = Path.Combine(logDir, "app.log");
            var entry = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {ex}\n{new string('-', 60)}\n";
            File.AppendAllText(logPath, entry);
        }
        catch
        {
            // Bỏ qua nếu không thể ghi tệp log.
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _serviceProvider?.Dispose();
        base.OnExit(e);
    }
}
