using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using DienChiNhanh.Core.Billing;
using DienChiNhanh.Core.Contracts;

namespace DienChiNhanh.Desktop.Printing;

/// <summary>
/// Dựng tài liệu FlowDocument khổ A4 cho Hợp đồng mua bán điện phục vụ xem trước &amp; in ấn qua PrintDialog.
/// </summary>
public static class ContractDocumentBuilder
{
    private const double A4Width = 793.7;
    private const double A4Height = 1122.5;

    public static FlowDocument BuildA4Document(ContractDocumentData data)
    {
        ArgumentNullException.ThrowIfNull(data);

        var doc = new FlowDocument
        {
            PageWidth = A4Width,
            PageHeight = A4Height,
            ColumnWidth = A4Width - 112,
            PagePadding = new Thickness(56),
            FontFamily = new FontFamily("Times New Roman"),
            FontSize = 13,
            Foreground = Brushes.Black,
            Background = Brushes.White
        };

        var primaryBrush = new SolidColorBrush(Color.FromRgb(11, 61, 145));
        var tealBrush = new SolidColorBrush(Color.FromRgb(15, 118, 110));

        // Top 2-column header
        var topTable = new Table { CellSpacing = 0, Margin = new Thickness(0, 0, 0, 12) };
        topTable.Columns.Add(new TableColumn { Width = new GridLength(310) });
        topTable.Columns.Add(new TableColumn());
        var topGroup = new TableRowGroup();
        var topRow = new TableRow();

        var leftHeader = new Paragraph { TextAlignment = TextAlignment.Center, Margin = new Thickness(0) };
        leftHeader.Inlines.Add(new Run($"{data.ProviderName}\n") { FontWeight = FontWeights.Bold, FontSize = 12, Foreground = primaryBrush });
        leftHeader.Inlines.Add(new Run($"MST: {data.ProviderTaxCode}\n") { FontSize = 11.5 });
        leftHeader.Inlines.Add(new Run($"Hotline CSKH: {data.Hotline}") { FontSize = 11.5, FontWeight = FontWeights.SemiBold });

        var rightHeader = new Paragraph { TextAlignment = TextAlignment.Center, Margin = new Thickness(0) };
        rightHeader.Inlines.Add(new Run("CỘNG HÒA XÃ HỘI CHỦ NGHĨA VIỆT NAM\n") { FontWeight = FontWeights.Bold, FontSize = 12.5 });
        rightHeader.Inlines.Add(new Run("Độc lập - Tự do - Hạnh phúc\n") { FontWeight = FontWeights.Bold, FontSize = 12, TextDecorations = TextDecorations.Underline });
        rightHeader.Inlines.Add(new Run($"Hà Nội, ngày {data.SignedDate:dd} tháng {data.SignedDate:MM} năm {data.SignedDate:yyyy}") { FontSize = 11.5, FontStyle = FontStyles.Italic });

        topRow.Cells.Add(new TableCell(leftHeader));
        topRow.Cells.Add(new TableCell(rightHeader));
        topGroup.Rows.Add(topRow);
        topTable.RowGroups.Add(topGroup);
        doc.Blocks.Add(topTable);

        // Title
        var titlePara = new Paragraph { TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 4, 0, 10) };
        titlePara.Inlines.Add(new Run("HỢP ĐỒNG MUA BÁN ĐIỆN\n") { FontSize = 18, FontWeight = FontWeights.Bold, Foreground = primaryBrush });
        titlePara.Inlines.Add(new Run($"(Mục đích: {ContractDocumentData.FormatCustomerType(data.CustomerType)})\n") { FontSize = 13, FontWeight = FontWeights.SemiBold });
        titlePara.Inlines.Add(new Run($"Số hợp đồng: {data.ContractNumber}   ·   Mã HĐ điện tử: {data.ElectronicContractCode}") { FontSize = 12, FontWeight = FontWeights.Bold, Foreground = tealBrush });
        doc.Blocks.Add(titlePara);

        doc.Blocks.Add(new Paragraph(new Run(
            "Căn cứ Luật Điện lực số 61/2024/QH15; Luật Giao dịch điện tử số 20/2023/QH15; Quyết định 2892/QĐ-BCT ngày 31/10/2026 của Bộ Công Thương và các quy định pháp luật hiện hành. Hai bên thống nhất ký kết Hợp đồng mua bán điện như sau:"))
        {
            FontStyle = FontStyles.Italic,
            FontSize = 12,
            Margin = new Thickness(0, 0, 0, 10)
        });

        // Bên A & Bên B
        doc.Blocks.Add(BuildSectionHeading($"BÊN BÁN ĐIỆN (BÊN A): {data.ProviderName}", primaryBrush));
        doc.Blocks.Add(BuildBodyPara($"Đại diện: {data.ProviderRepresentative}  |  MST: {data.ProviderTaxCode}"));
        doc.Blocks.Add(BuildBodyPara($"Địa chỉ: {data.ProviderAddress}"));
        doc.Blocks.Add(BuildBodyPara($"Tài khoản thanh toán: {data.BankAccountInfo}  |  Hotline: {data.Hotline}", 10));

        doc.Blocks.Add(BuildSectionHeading($"BÊN MUA ĐIỆN (BÊN B): {data.CustomerFullName}", primaryBrush));
        doc.Blocks.Add(BuildBodyPara($"Mã khách hàng: {data.CustomerCode}  |  Trạng thái: {data.StatusLabel}"));
        doc.Blocks.Add(BuildBodyPara($"Số CCCD / MST: {Safe(data.CccdMst)}  |  SĐT: {Safe(data.Phone)}  |  Email: {Safe(data.Email)}"));
        doc.Blocks.Add(BuildBodyPara($"Địa chỉ sử dụng điện: {data.ServiceAddress}"));
        doc.Blocks.Add(BuildBodyPara($"Tài khoản cổng khách hàng: {(string.IsNullOrWhiteSpace(data.LinkedUsername) ? "Chưa kích hoạt" : "@" + data.LinkedUsername)}", 10));

        // Điều 1
        doc.Blocks.Add(BuildSectionHeading("ĐIỀU 1. THÔNG SỐ ĐIỂM ĐO, CÔNG TƠ & MỤC ĐÍCH SỬ DỤNG ĐIỆN", primaryBrush));

        var infoTable = new Table
        {
            CellSpacing = 0,
            BorderBrush = Brushes.Gray,
            BorderThickness = new Thickness(0.8),
            Margin = new Thickness(0, 2, 0, 10)
        };
        infoTable.Columns.Add(new TableColumn { Width = new GridLength(220) });
        infoTable.Columns.Add(new TableColumn());
        var infoGroup = new TableRowGroup();
        AddKvRow(infoGroup, "Số sê-ri công tơ", data.MeterSerialNumber);
        AddKvRow(infoGroup, "Kỳ bắt đầu hiệu lực", PeriodHelper.FormatPeriod(data.StartYear, data.StartMonth));
        AddKvRow(infoGroup, "Chỉ số ban đầu / HSN", $"{data.InitialIndex:N0} kWh (Mặt {data.DialDigits} số · HSN {data.Multiplier:0.##})");
        AddKvRow(infoGroup, "Số hộ dùng chung", $"{data.HouseholdCount} hộ");
        AddKvRow(infoGroup, "Cấp điện áp", ContractDocumentData.FormatVoltageLevel(data.VoltageLevel));
        AddKvRow(infoGroup, "Tuyến ghi / Trạm biến áp",
            string.IsNullOrWhiteSpace(data.ReadingRouteCode) ? "Tuyến mặc định" : $"{data.ReadingRouteCode} ({data.ReadingRouteName})");
        AddKvRow(infoGroup, "Mục đích sử dụng (%)",
            string.Join("; ", data.Purposes.Select(p => $"{p.Code} – {p.Name} ({p.Percentage:0.##}%)")));
        infoTable.RowGroups.Add(infoGroup);
        doc.Blocks.Add(infoTable);

        // Điều 2, 3, 4
        doc.Blocks.Add(BuildSectionHeading("ĐIỀU 2. GIÁ BÁN ĐIỆN, GHI CHỈ SỐ & THANH TOÁN", primaryBrush));
        doc.Blocks.Add(BuildBodyPara("1. Giá bán điện áp dụng theo QĐ 2892/QĐ-BCT (sinh hoạt 5 bậc / ngoài sinh hoạt 3 khung giờ BT-TĐ-CĐ hoặc giá phẳng) và thuế GTGT 8%."));
        doc.Blocks.Add(BuildBodyPara("2. Các trường hợp biến động sản lượng >= ±30% hoặc 0 kWh được phúc tra hiện trường trước khi phát hành HĐĐT."));
        doc.Blocks.Add(BuildBodyPara($"3. Thanh toán trong 15 ngày kể từ ngày phát hành hóa đơn qua quầy hoặc VietQR ({data.BankAccountInfo}, đối soát tự động SePay).", 8));

        doc.Blocks.Add(BuildSectionHeading("ĐIỀU 3. QUYỀN, NGHĨA VỤ & NGỪNG/TÁI LẬP CẤP ĐIỆN", primaryBrush));
        doc.Blocks.Add(BuildBodyPara("1. Bên A bảo đảm cấp điện ổn định, gửi hóa đơn điện tử và nhắc nợ quá hạn sau 5 ngày, 10 ngày."));
        doc.Blocks.Add(BuildBodyPara("2. Quá hạn trên 15 ngày, Bên A thông báo trước 24 giờ và thực hiện ngừng cấp điện; tái lập <= 24 giờ sau khi Bên B hoàn tất thanh toán.", 8));

        doc.Blocks.Add(BuildSectionHeading("ĐIỀU 4. HIỆU LỰC & CHỨNG THỰC HỢP ĐỒNG ĐIỆN TỬ", primaryBrush));
        doc.Blocks.Add(BuildBodyPara($"1. Hợp đồng có hiệu lực từ ngày {data.SignedDate:dd/MM/yyyy}, lưu trữ song song bản Word/PDF và Hợp đồng điện tử."));

        // Digital seal border
        var sealBorder = new Border
        {
            BorderBrush = tealBrush,
            BorderThickness = new Thickness(1),
            Background = new SolidColorBrush(Color.FromRgb(240, 253, 250)),
            CornerRadius = new CornerRadius(4),
            Padding = new Thickness(10, 8, 10, 8),
            Margin = new Thickness(0, 6, 0, 12)
        };
        sealBorder.Child = new TextBlock
        {
            Text = $"✔ CHỨNG THỰC HỢP ĐỒNG ĐIỆN TỬ (SHA-256) · Mã HĐĐT: {data.ElectronicContractCode}\nMã băm: {data.DigitalSignatureHash}\nThời điểm xác thực: {data.SignedAtUtc.ToLocalTime():dd/MM/yyyy HH:mm:ss} (GMT+7) · Hotline CSKH: {data.Hotline}",
            FontFamily = new FontFamily("Segoe UI"),
            FontSize = 11,
            FontWeight = FontWeights.SemiBold,
            Foreground = tealBrush,
            TextWrapping = TextWrapping.Wrap
        };
        doc.Blocks.Add(new BlockUIContainer(sealBorder));

        // Signature table
        var sigTable = new Table { CellSpacing = 0, Margin = new Thickness(0, 6, 0, 0) };
        sigTable.Columns.Add(new TableColumn());
        sigTable.Columns.Add(new TableColumn());
        var sigGroup = new TableRowGroup();
        var sigRow = new TableRow();

        var sigA = new Paragraph { TextAlignment = TextAlignment.Center };
        sigA.Inlines.Add(new Run("ĐẠI DIỆN BÊN BÁN ĐIỆN (BÊN A)\n") { FontWeight = FontWeights.Bold });
        sigA.Inlines.Add(new Run("(Đã ký số điện tử hợp lệ)\n\n") { FontStyle = FontStyles.Italic, FontSize = 11.5, Foreground = tealBrush });
        sigA.Inlines.Add(new Run(data.ProviderRepresentative) { FontWeight = FontWeights.Bold });

        var sigB = new Paragraph { TextAlignment = TextAlignment.Center };
        sigB.Inlines.Add(new Run("ĐẠI DIỆN BÊN MUA ĐIỆN (BÊN B)\n") { FontWeight = FontWeights.Bold });
        sigB.Inlines.Add(new Run("(Ký, ghi rõ họ tên hoặc xác nhận điện tử)\n\n") { FontStyle = FontStyles.Italic, FontSize = 11.5 });
        sigB.Inlines.Add(new Run(data.CustomerFullName) { FontWeight = FontWeights.Bold });

        sigRow.Cells.Add(new TableCell(sigA));
        sigRow.Cells.Add(new TableCell(sigB));
        sigGroup.Rows.Add(sigRow);
        sigTable.RowGroups.Add(sigGroup);
        doc.Blocks.Add(sigTable);

        return doc;
    }

    private static Paragraph BuildSectionHeading(string text, Brush color) =>
        new(new Run(text))
        {
            FontWeight = FontWeights.Bold,
            FontSize = 13,
            Foreground = color,
            Margin = new Thickness(0, 6, 0, 3)
        };

    private static Paragraph BuildBodyPara(string text, double bottomMargin = 2) =>
        new(new Run(text))
        {
            FontSize = 12.5,
            Margin = new Thickness(0, 0, 0, bottomMargin)
        };

    private static void AddKvRow(TableRowGroup group, string label, string value)
    {
        var row = new TableRow();
        row.Cells.Add(new TableCell(new Paragraph(new Run(label))
        {
            FontWeight = FontWeights.SemiBold,
            FontSize = 12,
            Margin = new Thickness(8, 4, 8, 4)
        })
        {
            Background = new SolidColorBrush(Color.FromRgb(248, 250, 252)),
            BorderBrush = Brushes.LightGray,
            BorderThickness = new Thickness(0.5)
        });
        row.Cells.Add(new TableCell(new Paragraph(new Run(value))
        {
            FontSize = 12,
            Margin = new Thickness(8, 4, 8, 4)
        })
        {
            BorderBrush = Brushes.LightGray,
            BorderThickness = new Thickness(0.5)
        });
        group.Rows.Add(row);
    }

    private static string Safe(string? value) =>
        string.IsNullOrWhiteSpace(value) ? "Chưa cập nhật" : value.Trim();
}
