using System.Windows;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace DienChiNhanh.Desktop.Printing;

/// <summary>
/// Xuất trực tiếp bản thể hiện HTML Hợp đồng mua bán điện sang tệp PDF khổ A4 bằng WebView2 PrintToPdfAsync.
/// </summary>
public static class ContractPdfExporter
{
    public static async Task ExportHtmlToPdfAsync(
        CoreWebView2Environment environment,
        string html,
        string outputPdfPath,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(environment);
        ArgumentException.ThrowIfNullOrWhiteSpace(html);
        ArgumentException.ThrowIfNullOrWhiteSpace(outputPdfPath);

        Window? host = null;
        WebView2? webView = null;

        try
        {
            webView = new WebView2();
            host = new Window
            {
                Width = 820,
                Height = 1120,
                Left = -32000,
                Top = -32000,
                WindowStyle = WindowStyle.None,
                ShowInTaskbar = false,
                ShowActivated = false,
                Content = webView
            };
            host.Show();

            await webView.EnsureCoreWebView2Async(environment);

            var navCompletedTcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            void OnNavigationCompleted(object? sender, CoreWebView2NavigationCompletedEventArgs args)
            {
                navCompletedTcs.TrySetResult(args.IsSuccess);
            }

            webView.CoreWebView2.NavigationCompleted += OnNavigationCompleted;
            try
            {
                using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeoutCts.CancelAfter(TimeSpan.FromSeconds(15));
                using var reg = timeoutCts.Token.Register(() =>
                    navCompletedTcs.TrySetException(new TimeoutException("Quá thời gian kết xuất nội dung PDF hợp đồng.")));

                webView.CoreWebView2.NavigateToString(html);
                var ok = await navCompletedTcs.Task;
                if (!ok)
                {
                    throw new InvalidOperationException("Không thể kết xuất giao diện hợp đồng sang PDF.");
                }
            }
            finally
            {
                webView.CoreWebView2.NavigationCompleted -= OnNavigationCompleted;
            }

            var printSettings = webView.CoreWebView2.Environment.CreatePrintSettings();
            printSettings.PageWidth = 8.27;
            printSettings.PageHeight = 11.69;
            printSettings.MarginTop = 0.4;
            printSettings.MarginBottom = 0.4;
            printSettings.MarginLeft = 0.4;
            printSettings.MarginRight = 0.4;
            printSettings.ShouldPrintBackgrounds = true;
            printSettings.ShouldPrintHeaderAndFooter = false;

            var printed = await webView.CoreWebView2.PrintToPdfAsync(outputPdfPath, printSettings);
            if (!printed)
            {
                throw new InvalidOperationException("WebView2 không thể ghi tệp PDF xuống đường dẫn đã chọn.");
            }
        }
        finally
        {
            webView?.Dispose();
            host?.Close();
        }
    }
}
