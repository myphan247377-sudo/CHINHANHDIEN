using System.IO;
using System.Reflection;
using System.Windows;
using DienChiNhanh.Desktop.WebBridge;
using Microsoft.Web.WebView2.Core;

namespace DienChiNhanh.Desktop;

public partial class MainWindow : Window
{
    private const string VirtualOrigin = "https://app.dienchinhanh.local";
    private const string EmbeddedHtmlResource = "DienChiNhanh.Desktop.Assets.webui.index.html";

    private readonly WebBridgeHandler _bridge;
    private byte[]? _cachedHtmlBytes;
    private bool _webViewInitialized;

    public MainWindow(WebBridgeHandler bridge)
    {
        InitializeComponent();
        _bridge = bridge;

        SourceInitialized += OnSourceInitialized;
        StateChanged += OnWindowStateChanged;
        Loaded += OnLoadedAsync;
        Closed += OnClosed;
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        NativeWindowHelper.ApplyWindowTheme(this, isDark: true);
    }

    private void OnWindowStateChanged(object? sender, EventArgs e)
    {
        RootBorder.Padding = WindowState == WindowState.Maximized
            ? new Thickness(7)
            : new Thickness(0);
    }

    private async void OnLoadedAsync(object sender, RoutedEventArgs e)
    {
        if (_webViewInitialized)
        {
            return;
        }

        _webViewInitialized = true;

        try
        {
            // Khớp màu nền Cosmic Navy trước khi khởi tạo WebView2 để tránh nháy trắng.
            WebView.DefaultBackgroundColor = System.Drawing.Color.FromArgb(255, 5, 10, 22);

            var userDataFolder = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "DienChiNhanh",
                "WebView2");
            Directory.CreateDirectory(userDataFolder);

            var environment = await CoreWebView2Environment.CreateAsync(
                browserExecutableFolder: null,
                userDataFolder: userDataFolder);

            await WebView.EnsureCoreWebView2Async(environment);

            var core = WebView.CoreWebView2;
            core.Settings.AreDefaultContextMenusEnabled = false;
            core.Settings.IsStatusBarEnabled = false;
            core.Settings.IsZoomControlEnabled = false;
            core.Settings.AreBrowserAcceleratorKeysEnabled = false;
#if DEBUG
            core.Settings.AreDevToolsEnabled = true;
#else
            core.Settings.AreDevToolsEnabled = false;
#endif

            _cachedHtmlBytes = LoadEmbeddedHtmlBytes();

            core.AddWebResourceRequestedFilter($"{VirtualOrigin}/*", CoreWebView2WebResourceContext.All);
            core.WebResourceRequested += OnWebResourceRequested;

            _bridge.Attach(this, core);
            core.Navigate($"{VirtualOrigin}/index.html");
        }
        catch (WebView2RuntimeNotFoundException)
        {
            MessageBox.Show(
                "Máy tính chưa có Microsoft Edge WebView2 Runtime.\nVui lòng cài đặt WebView2 Runtime từ Microsoft để chạy ứng dụng.",
                "Thiếu thành phần WebView2 – Electricity bill ProMax",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            Close();
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                $"Không thể khởi tạo giao diện ứng dụng:\n{ex.Message}",
                "Lỗi giao diện – Electricity bill ProMax",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            Close();
        }
    }

    private void OnWebResourceRequested(object? sender, CoreWebView2WebResourceRequestedEventArgs e)
    {
        if (!e.Request.Uri.StartsWith(VirtualOrigin, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        if (_cachedHtmlBytes is null || WebView.CoreWebView2 is null)
        {
            return;
        }

        var stream = new MemoryStream(_cachedHtmlBytes, writable: false);
        e.Response = WebView.CoreWebView2.Environment.CreateWebResourceResponse(
            stream,
            200,
            "OK",
            "Content-Type: text/html; charset=utf-8\r\nCache-Control: no-store");
    }

    private static byte[] LoadEmbeddedHtmlBytes()
    {
        var assembly = Assembly.GetExecutingAssembly();
        using var stream = assembly.GetManifestResourceStream(EmbeddedHtmlResource)
            ?? throw new InvalidOperationException($"Không tìm thấy tài nguyên giao diện nhúng '{EmbeddedHtmlResource}'.");
        using var ms = new MemoryStream();
        stream.CopyTo(ms);
        return ms.ToArray();
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        _bridge.Detach();
        if (WebView.CoreWebView2 is not null)
        {
            WebView.CoreWebView2.WebResourceRequested -= OnWebResourceRequested;
        }
    }
}
