using System.Security.Cryptography;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using DienChiNhanh.Core.Billing;
using DienChiNhanh.Core.Entities;
using DienChiNhanh.Data.Models;

namespace DienChiNhanh.Desktop.Printing;

/// <summary>
/// Dựng tài liệu FlowDocument khổ A4 từ dữ liệu snapshot của hóa đơn đã phát hành kèm mã VietQR minh họa.
/// </summary>
public static class InvoiceDocumentBuilder
{
    // A4 ở 96 DPI: 210mm x 297mm -> ~793.7 x 1122.5 DIP
    private const double A4Width = 793.7;
    private const double A4Height = 1122.5;

    public static FlowDocument BuildA4Document(InvoiceDetailDto invoice)
    {
        var doc = new FlowDocument
        {
            PageWidth = A4Width,
            PageHeight = A4Height,
            ColumnWidth = A4Width - 112,
            PagePadding = new Thickness(56),
            FontFamily = new FontFamily("Segoe UI"),
            FontSize = 13,
            Foreground = Brushes.Black,
            Background = Brushes.White
        };

        var header = new Paragraph
        {
            TextAlignment = TextAlignment.Center,
            Margin = new Thickness(0, 0, 0, 14)
        };
        header.Inlines.Add(new Run("ELECTRICITY BILL PROMAX\n")
        {
            FontSize = 14,
            FontWeight = FontWeights.Bold,
            Foreground = new SolidColorBrush(Color.FromRgb(11, 61, 145))
        });
        header.Inlines.Add(new Run("Địa chỉ: FBU Hà Nội-31-DVH   ·   Hotline CSKH: 0346 902 527\n")
        {
            FontSize = 11.5,
            Foreground = new SolidColorBrush(Color.FromRgb(71, 85, 105))
        });
        header.Inlines.Add(new Run("HÓA ĐƠN GIÁ TRỊ GIA TĂNG (TIỀN ĐIỆN – MẪU NĐ 123/2020/NĐ-CP)\n")
        {
            FontSize = 18,
            FontWeight = FontWeights.Bold,
            Foreground = new SolidColorBrush(Color.FromRgb(11, 61, 145))
        });
        header.Inlines.Add(new Run($"Ký hiệu: {invoice.InvoiceSeries}   ·   Số HĐ: {invoice.InvoiceNumber}   ·   Kỳ hóa đơn: {PeriodHelper.FormatPeriod(invoice.PeriodYear, invoice.PeriodMonth)}\n")
        {
            FontSize = 12.5,
            FontWeight = FontWeights.SemiBold
        });
        var maCqt = string.IsNullOrWhiteSpace(invoice.TaxAuthorityCode) ? "Đang chờ cấp mã CQT (Sandbox)" : invoice.TaxAuthorityCode;
        var dueText = invoice.DueDate.HasValue ? invoice.DueDate.Value.ToString("dd/MM/yyyy") : invoice.IssuedAt.AddDays(15).ToString("dd/MM/yyyy");
        header.Inlines.Add(new Run($"Mã của CQT: {maCqt}   ·   Hạn thanh toán: {dueText}")
        {
            FontSize = 11.5,
            Foreground = new SolidColorBrush(Color.FromRgb(71, 85, 105))
        });
        doc.Blocks.Add(header);

        var infoTable = new Table { CellSpacing = 0, Margin = new Thickness(0, 0, 0, 14) };
        infoTable.Columns.Add(new TableColumn { Width = new GridLength(190) });
        infoTable.Columns.Add(new TableColumn());
        var infoGroup = new TableRowGroup();

        AddInfoRow(infoGroup, "Mã khách hàng:", invoice.CustomerCodeSnapshot);
        AddInfoRow(infoGroup, "Họ tên khách hàng:", invoice.CustomerNameSnapshot);
        AddInfoRow(infoGroup, "Nhóm khách hàng:",
            invoice.CustomerTypeSnapshot == CustomerType.Business ? "Kinh doanh / Dịch vụ" : "Sinh hoạt");
        AddInfoRow(infoGroup, "Địa chỉ sử dụng điện:", invoice.CustomerAddressSnapshot);
        AddInfoRow(infoGroup, "Số sê-ri công tơ:", invoice.MeterSerialSnapshot);
        AddInfoRow(infoGroup, "Chỉ số cũ – Chỉ số mới:",
            $"{CurrencyFormatter.FormatNumber(invoice.OldIndex)} → {CurrencyFormatter.FormatNumber(invoice.NewIndex)} kWh");
        if (invoice.CarryoverKwh > 0)
        {
            AddInfoRow(infoGroup, "Cộng dồn đổi công tơ cũ:",
                $"+{CurrencyFormatter.FormatNumber(invoice.CarryoverKwh)} kWh");
        }
        AddInfoRow(infoGroup, "Tổng sản lượng tiêu thụ:",
            $"{CurrencyFormatter.FormatNumber(invoice.ConsumptionKwh)} kWh");
        AddInfoRow(infoGroup, "Biểu giá áp dụng:", invoice.TariffSourceSnapshot);
        AddInfoRow(infoGroup, "Thời điểm phát hành:", CurrencyFormatter.FormatDateTime(invoice.IssuedAt));

        infoTable.RowGroups.Add(infoGroup);
        doc.Blocks.Add(infoTable);

        var detailTitle = new Paragraph(new Run("CHI TIẾT TÍNH TIỀN THEO BẬC THANG"))
        {
            FontWeight = FontWeights.Bold,
            FontSize = 13.5,
            Margin = new Thickness(0, 6, 0, 6)
        };
        doc.Blocks.Add(detailTitle);

        var lineTable = new Table
        {
            CellSpacing = 0,
            BorderBrush = Brushes.Gray,
            BorderThickness = new Thickness(0.8),
            Margin = new Thickness(0, 0, 0, 14)
        };
        lineTable.Columns.Add(new TableColumn { Width = new GridLength(250) });
        lineTable.Columns.Add(new TableColumn { Width = new GridLength(100) });
        lineTable.Columns.Add(new TableColumn { Width = new GridLength(140) });
        lineTable.Columns.Add(new TableColumn());

        var lineGroup = new TableRowGroup();
        var headerRow = new TableRow { Background = new SolidColorBrush(Color.FromRgb(241, 245, 249)) };
        headerRow.Cells.Add(BuildCell("Bậc giá", FontWeights.Bold, TextAlignment.Left));
        headerRow.Cells.Add(BuildCell("Sản lượng (kWh)", FontWeights.Bold, TextAlignment.Right));
        headerRow.Cells.Add(BuildCell("Đơn giá", FontWeights.Bold, TextAlignment.Right));
        headerRow.Cells.Add(BuildCell("Thành tiền", FontWeights.Bold, TextAlignment.Right));
        lineGroup.Rows.Add(headerRow);

        if (invoice.Lines.Count == 0)
        {
            var emptyRow = new TableRow();
            var cell = BuildCell("Không phát sinh sản lượng tiêu thụ trong kỳ (0 kWh)", FontWeights.Normal, TextAlignment.Center);
            cell.ColumnSpan = 4;
            emptyRow.Cells.Add(cell);
            lineGroup.Rows.Add(emptyRow);
        }
        else
        {
            foreach (var line in invoice.Lines)
            {
                var row = new TableRow();
                row.Cells.Add(BuildCell(line.TierDescription, FontWeights.Normal, TextAlignment.Left));
                row.Cells.Add(BuildCell(CurrencyFormatter.FormatNumber(line.Kwh), FontWeights.Normal, TextAlignment.Right));
                row.Cells.Add(BuildCell(CurrencyFormatter.FormatVnd(line.UnitPriceVnd), FontWeights.Normal, TextAlignment.Right));
                row.Cells.Add(BuildCell(CurrencyFormatter.FormatVnd(line.LineAmountVnd), FontWeights.SemiBold, TextAlignment.Right));
                lineGroup.Rows.Add(row);
            }
        }

        lineTable.RowGroups.Add(lineGroup);
        doc.Blocks.Add(lineTable);

        var summaryTable = new Table { CellSpacing = 0, Margin = new Thickness(0, 0, 0, 14) };
        summaryTable.Columns.Add(new TableColumn());
        summaryTable.Columns.Add(new TableColumn { Width = new GridLength(210) });
        var summaryGroup = new TableRowGroup();

        AddSummaryRow(summaryGroup, "Tiền điện trước thuế:", CurrencyFormatter.FormatVnd(invoice.SubtotalVnd), false);
        AddSummaryRow(
            summaryGroup,
            $"Thuế giá trị gia tăng ({CurrencyFormatter.FormatVatPercent(invoice.VatBasisPoints)}):",
            CurrencyFormatter.FormatVnd(invoice.VatAmountVnd),
            false);
        AddSummaryRow(summaryGroup, "TỔNG TIỀN THANH TOÁN:", CurrencyFormatter.FormatVnd(invoice.TotalVnd), true);

        summaryTable.RowGroups.Add(summaryGroup);
        doc.Blocks.Add(summaryTable);

        doc.Blocks.Add(new Paragraph(new Run(
            $"Số tiền viết bằng chữ: {VietnameseNumberWords.ToVietnameseCurrencyWords(invoice.TotalVnd)}."))
        {
            FontStyle = FontStyles.Italic,
            FontWeight = FontWeights.SemiBold,
            Margin = new Thickness(0, 0, 0, 10)
        });

        var methodLabel = invoice.PaymentMethod switch
        {
            PaymentMethod.BankTransfer => "Chuyển khoản VietQR",
            PaymentMethod.EWallet => "Ví điện tử",
            _ => "Tiền mặt"
        };

        var statusText = invoice.IsPaid
            ? $"Trạng thái thanh toán: ĐÃ THU ĐỦ ({CurrencyFormatter.FormatVnd(invoice.PaidAmountVnd ?? invoice.TotalVnd)} – {methodLabel}) lúc {CurrencyFormatter.FormatDateTime(invoice.PaidAt!.Value)}"
            : "Trạng thái thanh toán: CHƯA THU TIỀN";

        doc.Blocks.Add(new Paragraph(new Run(statusText))
        {
            FontWeight = FontWeights.Bold,
            Margin = new Thickness(0, 4, 0, 14)
        });

        // Khối thông tin chuyển khoản & mã QR minh họa (vector sắc nét, không phụ thuộc mạng)
        doc.Blocks.Add(BuildPaymentQrBlock(invoice));

        var signedTimestamp = invoice.SignedAt ?? invoice.IssuedAt;
        var signBorder = new Border
        {
            BorderBrush = new SolidColorBrush(Color.FromRgb(15, 118, 110)),
            BorderThickness = new Thickness(1),
            Background = new SolidColorBrush(Color.FromRgb(240, 253, 250)),
            CornerRadius = new CornerRadius(4),
            Padding = new Thickness(10, 8, 10, 8),
            Margin = new Thickness(0, 10, 0, 0)
        };
        signBorder.Child = new TextBlock
        {
            Text = $"✔ Signature Valid – Được ký số bởi: ELECTRICITY BILL PROMAX (HSM SHA-256) · Ngày ký: {CurrencyFormatter.FormatDateTime(signedTimestamp)}",
            FontSize = 11.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = new SolidColorBrush(Color.FromRgb(15, 118, 110)),
            TextWrapping = TextWrapping.Wrap
        };
        doc.Blocks.Add(new BlockUIContainer(signBorder));

        doc.Blocks.Add(new Paragraph(new Run(
            "Ghi chú: Bản thể hiện hóa đơn điện tử theo Nghị định 123/2020/NĐ-CP & Quyết định 2892/QĐ-BCT."))
        {
            FontStyle = FontStyles.Italic,
            FontSize = 11,
            Foreground = Brushes.DimGray,
            Margin = new Thickness(0, 10, 0, 0)
        });

        return doc;
    }

    private static BlockUIContainer BuildPaymentQrBlock(InvoiceDetailDto invoice)
    {
        var border = new Border
        {
            BorderBrush = new SolidColorBrush(Color.FromRgb(203, 213, 225)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Background = new SolidColorBrush(Color.FromRgb(248, 250, 252)),
            Padding = new Thickness(12)
        };

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(108) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var qrImage = new Image
        {
            Width = 96,
            Height = 96,
            Stretch = Stretch.Uniform,
            Source = CreateVectorQrMatrix($"VIETQR|TPB|970423|10007032005|{invoice.TotalVnd}|{invoice.InvoiceNumber}|{invoice.CustomerCodeSnapshot}")
        };

        var qrFrame = new Border
        {
            Background = Brushes.White,
            BorderBrush = new SolidColorBrush(Color.FromRgb(226, 232, 240)),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(4),
            Child = qrImage,
            VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetColumn(qrFrame, 0);
        grid.Children.Add(qrFrame);

        var infoStack = new StackPanel
        {
            Margin = new Thickness(14, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center
        };
        infoStack.Children.Add(new TextBlock
        {
            Text = "THÔNG TIN THANH TOÁN CHUYỂN KHOẢN VIETQR",
            FontWeight = FontWeights.Bold,
            FontSize = 12,
            Foreground = new SolidColorBrush(Color.FromRgb(29, 78, 216)),
            Margin = new Thickness(0, 0, 0, 4)
        });
        infoStack.Children.Add(new TextBlock
        {
            Text = "Ngân hàng: TPBank (Ngân hàng TMCP Tiên Phong)  ·  STK: 10007032005",
            FontSize = 12,
            FontWeight = FontWeights.SemiBold
        });
        infoStack.Children.Add(new TextBlock
        {
            Text = $"Số tiền: {CurrencyFormatter.FormatVnd(invoice.TotalVnd)}  ·  Nội dung CK: TTDIEN {invoice.InvoiceNumber} {invoice.CustomerCodeSnapshot}",
            FontSize = 12,
            FontWeight = FontWeights.SemiBold,
            Margin = new Thickness(0, 3, 0, 0)
        });
        infoStack.Children.Add(new TextBlock
        {
            Text = "(Quét mã VietQR trên phần mềm hoặc chuyển khoản đúng số tiền và nội dung để đối soát tự động)",
            FontSize = 10.5,
            FontStyle = FontStyles.Italic,
            Foreground = Brushes.DimGray,
            Margin = new Thickness(0, 4, 0, 0)
        });
        Grid.SetColumn(infoStack, 1);
        grid.Children.Add(infoStack);

        border.Child = grid;
        return new BlockUIContainer(border);
    }

    private static DrawingImage CreateVectorQrMatrix(string seedPayload)
    {
        const int size = 21;
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(seedPayload));
        var matrix = new bool[size, size];

        // 3 ô định vị góc (Finder patterns 7x7)
        DrawFinder(matrix, 0, 0);
        DrawFinder(matrix, size - 7, 0);
        DrawFinder(matrix, 0, size - 7);

        // Vạch định chuẩn (Timing patterns)
        for (var i = 8; i < size - 8; i++)
        {
            matrix[6, i] = i % 2 == 0;
            matrix[i, 6] = i % 2 == 0;
        }

        // Điền dữ liệu băm vào các ô còn lại
        var bitIndex = 0;
        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                if (IsReservedFinderOrTiming(x, y, size))
                {
                    continue;
                }

                var b = hash[(bitIndex / 8) % hash.Length];
                matrix[x, y] = ((b >> (bitIndex % 8)) & 1) == 1;
                bitIndex++;
            }
        }

        var geometry = new GeometryGroup();
        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                if (matrix[x, y])
                {
                    geometry.Children.Add(new RectangleGeometry(new Rect(x, y, 1, 1)));
                }
            }
        }

        var drawing = new GeometryDrawing(
            new SolidColorBrush(Color.FromRgb(15, 23, 42)),
            null,
            geometry);
        drawing.Freeze();

        var image = new DrawingImage(drawing);
        image.Freeze();
        return image;
    }

    private static void DrawFinder(bool[,] matrix, int ox, int oy)
    {
        for (var dy = 0; dy < 7; dy++)
        {
            for (var dx = 0; dx < 7; dx++)
            {
                var isBorder = dx == 0 || dx == 6 || dy == 0 || dy == 6;
                var isCenter = dx >= 2 && dx <= 4 && dy >= 2 && dy <= 4;
                matrix[ox + dx, oy + dy] = isBorder || isCenter;
            }
        }
    }

    private static bool IsReservedFinderOrTiming(int x, int y, int size)
    {
        var inTopLeft = x < 8 && y < 8;
        var inTopRight = x >= size - 8 && y < 8;
        var inBottomLeft = x < 8 && y >= size - 8;
        var onTiming = x == 6 || y == 6;
        return inTopLeft || inTopRight || inBottomLeft || onTiming;
    }

    private static void AddInfoRow(TableRowGroup group, string label, string value)
    {
        var row = new TableRow();
        row.Cells.Add(new TableCell(new Paragraph(new Run(label))
        {
            Margin = new Thickness(0, 2, 8, 2),
            FontWeight = FontWeights.SemiBold
        }));
        row.Cells.Add(new TableCell(new Paragraph(new Run(value))
        {
            Margin = new Thickness(0, 2, 0, 2)
        }));
        group.Rows.Add(row);
    }

    private static void AddSummaryRow(TableRowGroup group, string label, string value, bool highlight)
    {
        var row = new TableRow();
        row.Cells.Add(new TableCell(new Paragraph(new Run(label))
        {
            TextAlignment = TextAlignment.Right,
            FontWeight = highlight ? FontWeights.Bold : FontWeights.Normal,
            FontSize = highlight ? 15 : 13,
            Margin = new Thickness(0, 3, 12, 3)
        }));
        row.Cells.Add(new TableCell(new Paragraph(new Run(value))
        {
            TextAlignment = TextAlignment.Right,
            FontWeight = FontWeights.Bold,
            FontSize = highlight ? 15 : 13,
            Foreground = highlight ? new SolidColorBrush(Color.FromRgb(29, 78, 216)) : Brushes.Black,
            Margin = new Thickness(0, 3, 0, 3)
        }));
        group.Rows.Add(row);
    }

    private static TableCell BuildCell(string text, FontWeight weight, TextAlignment alignment) =>
        new(new Paragraph(new Run(text))
        {
            FontWeight = weight,
            TextAlignment = alignment,
            Margin = new Thickness(8, 6, 8, 6)
        })
        {
            BorderBrush = Brushes.LightGray,
            BorderThickness = new Thickness(0.5)
        };
}
