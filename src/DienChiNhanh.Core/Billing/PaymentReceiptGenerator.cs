using System.Security;
using System.Security.Cryptography;
using System.Text;
using DienChiNhanh.Core.Entities;

namespace DienChiNhanh.Core.Billing;

public sealed record PaymentReceiptLine(
    int TierOrder,
    string TierDescription,
    int FromKwh,
    int? ToKwh,
    int Kwh,
    long UnitPriceVnd,
    long LineAmountVnd);

public sealed record PaymentReceiptData(
    int InvoiceId,
    string InvoiceNumber,
    string InvoiceSeries,
    string? TaxAuthorityCode,
    int PeriodYear,
    int PeriodMonth,
    string CustomerCode,
    string CustomerName,
    string CustomerAddress,
    CustomerType CustomerType,
    string MeterSerialNumber,
    int OldIndex,
    int NewIndex,
    int ConsumptionKwh,
    long SubtotalVnd,
    int VatBasisPoints,
    long VatAmountVnd,
    long TotalVnd,
    long PaidAmountVnd,
    DateTime IssuedAt,
    DateTime PaidAt,
    PaymentMethod PaymentMethod,
    string? BankReferenceCode,
    string? PaymentNote,
    IReadOnlyList<PaymentReceiptLine> Lines,
    string ProviderName = "CÔNG TY ĐIỆN LỰC CHI NHÁNH – ELECTRICITY BILL PROMAX",
    string ProviderTaxCode = "0100100079-001",
    string ProviderAddress = "Số 18 Trần Nguyên Hãn, Hoàn Kiếm, Hà Nội",
    string Hotline = "0346 902 527");

/// <summary>
/// Bộ sinh Giấy xác nhận thanh toán tiền điện chuẩn A4 dùng thuần .NET BCL.
/// </summary>
public static class PaymentReceiptGenerator
{
    public static string ComputeVerificationHash(PaymentReceiptData data)
    {
        ArgumentNullException.ThrowIfNull(data);

        var canonical = string.Join(
            '|',
            data.InvoiceId,
            data.InvoiceNumber,
            data.InvoiceSeries,
            data.TaxAuthorityCode ?? string.Empty,
            PeriodHelper.FormatPeriod(data.PeriodYear, data.PeriodMonth),
            data.CustomerCode,
            data.MeterSerialNumber,
            data.PaidAmountVnd,
            data.PaidAt.ToUniversalTime().ToString("O"),
            data.PaymentMethod.ToString(),
            data.BankReferenceCode ?? string.Empty);

        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(canonical));
        return Convert.ToHexString(bytes);
    }

    public static string GenerateReceiptHtml(PaymentReceiptData data)
    {
        ArgumentNullException.ThrowIfNull(data);

        var verificationHash = ComputeVerificationHash(data);
        var receiptCode = $"XNTT-{data.PeriodYear:0000}{data.PeriodMonth:00}-{verificationHash[..8]}";
        var issuedLocal = data.IssuedAt.Kind == DateTimeKind.Utc ? data.IssuedAt.ToLocalTime() : data.IssuedAt;
        var paidLocal = data.PaidAt.Kind == DateTimeKind.Utc ? data.PaidAt.ToLocalTime() : data.PaidAt;
        var generatedLocal = DateTime.Now;
        var vatPercentText = $"{data.VatBasisPoints / 100m:0.##}%";
        var amountInWords = VietnameseNumberWords.ToVietnameseCurrencyWords(data.PaidAmountVnd);
        var qrSvg = BuildVectorQrSvg(data, receiptCode, verificationHash);

        var lineRows = string.Join(
            "",
            data.Lines
                .OrderBy(l => l.TierOrder)
                .Select(l =>
                {
                    var range = l.ToKwh.HasValue
                        ? $"{l.FromKwh:N0} – {l.ToKwh.Value:N0}"
                        : $"Từ {l.FromKwh:N0}";
                    return $"<tr>" +
                           $"<td class=\"center\">{l.TierOrder}</td>" +
                           $"<td>{H(l.TierDescription)}</td>" +
                           $"<td class=\"center mono\">{H(range)}</td>" +
                           $"<td class=\"right mono\">{l.Kwh:N0}</td>" +
                           $"<td class=\"right mono\">{l.UnitPriceVnd:N0}</td>" +
                           $"<td class=\"right mono bold\">{l.LineAmountVnd:N0}</td>" +
                           $"</tr>";
                }));

        return $$"""
        <!DOCTYPE html>
        <html lang="vi">
        <head>
          <meta charset="utf-8" />
          <meta name="viewport" content="width=device-width, initial-scale=1.0" />
          <title>Giấy xác nhận thanh toán {{H(data.InvoiceNumber)}} – {{H(data.CustomerCode)}}</title>
          <style>
            @page { size: A4 portrait; margin: 14mm 15mm 14mm 15mm; }
            * { box-sizing: border-box; }
            body {
              margin: 0;
              padding: 20px;
              background: #e2e8f0;
              color: #0f172a;
              font-family: 'Segoe UI', Arial, sans-serif;
              font-size: 12.5px;
              line-height: 1.5;
            }
            .sheet {
              max-width: 794px;
              margin: 0 auto;
              background: #ffffff;
              padding: 28px 34px;
              border: 1px solid #cbd5e1;
              box-shadow: 0 10px 30px rgba(15, 23, 42, 0.08);
            }
            @media print {
              body { background: #ffffff; padding: 0; }
              .sheet { border: none; box-shadow: none; padding: 0; max-width: none; }
            }
            table { border-collapse: collapse; width: 100%; }
            .center { text-align: center; }
            .right { text-align: right; }
            .bold { font-weight: 700; }
            .mono { font-family: Consolas, 'Courier New', monospace; }
            .header-line {
              display: flex;
              justify-content: space-between;
              align-items: flex-start;
              gap: 16px;
              padding-bottom: 12px;
              border-bottom: 2px solid #0b3d91;
            }
            .paid-stamp {
              display: inline-block;
              border: 2px solid #047857;
              background: #ecfdf5;
              color: #047857;
              padding: 5px 14px;
              border-radius: 6px;
              font-weight: 800;
              font-size: 13px;
              letter-spacing: 0.6px;
              text-transform: uppercase;
            }
            .title-block {
              text-align: center;
              margin: 16px 0 14px 0;
            }
            .title-block h1 {
              margin: 0;
              font-size: 20px;
              color: #0b3d91;
              letter-spacing: 0.4px;
            }
            .box-grid {
              display: grid;
              grid-template-columns: 1fr 1fr;
              gap: 12px;
              margin-bottom: 14px;
            }
            .info-card {
              border: 1px solid #cbd5e1;
              background: #f8fafc;
              border-radius: 8px;
              padding: 10px 13px;
            }
            .info-card h2 {
              margin: 0 0 6px 0;
              font-size: 12px;
              text-transform: uppercase;
              color: #0b3d91;
              border-bottom: 1px solid #e2e8f0;
              padding-bottom: 4px;
            }
            .kv {
              display: flex;
              justify-content: space-between;
              gap: 10px;
              font-size: 12px;
              padding: 2.5px 0;
            }
            .kv .k { color: #475569; }
            .kv .v { font-weight: 600; text-align: right; color: #0f172a; }
            .bordered th, .bordered td {
              border: 1px solid #cbd5e1;
              padding: 6px 8px;
              font-size: 12px;
            }
            .bordered th {
              background: #eff6ff;
              color: #0b3d91;
              font-weight: 700;
              text-align: left;
            }
            .summary-box {
              margin-top: 12px;
              border: 1px solid #99f6e4;
              background: #f0fdfa;
              border-radius: 8px;
              padding: 12px 15px;
            }
            .total-highlight {
              font-size: 18px;
              font-weight: 800;
              color: #047857;
            }
            .seal-footer {
              margin-top: 16px;
              border: 1.5px solid #0f766e;
              background: #f8fafc;
              border-radius: 8px;
              padding: 12px 14px;
              display: flex;
              gap: 14px;
              align-items: center;
            }
            .qr-box {
              background: #ffffff;
              border: 1px solid #cbd5e1;
              padding: 5px;
              border-radius: 6px;
              flex-shrink: 0;
            }
          </style>
        </head>
        <body>
          <div class="sheet">
            <div class="header-line">
              <div>
                <div class="bold" style="font-size:13.5px;color:#0b3d91;">{{H(data.ProviderName)}}</div>
                <div style="font-size:11.5px;color:#334155;">Địa chỉ: {{H(data.ProviderAddress)}}</div>
                <div style="font-size:11.5px;color:#334155;">MST: <strong>{{H(data.ProviderTaxCode)}}</strong> &nbsp;|&nbsp; Hotline CSKH: <strong>{{H(data.Hotline)}}</strong></div>
              </div>
              <div style="text-align:right;">
                <div class="paid-stamp">&#10004; ĐÃ THANH TOÁN ĐỦ</div>
                <div style="font-size:11px;color:#475569;margin-top:5px;">Mã chứng từ: <strong class="mono">{{H(receiptCode)}}</strong></div>
              </div>
            </div>

            <div class="title-block">
              <h1>GIẤY XÁC NHẬN THANH TOÁN TIỀN ĐIỆN</h1>
              <div style="font-size:12.5px;color:#334155;margin-top:4px;">
                Số hóa đơn: <strong class="mono">{{H(data.InvoiceNumber)}}</strong>
                &nbsp;|&nbsp; Ký hiệu: <strong class="mono">{{H(data.InvoiceSeries)}}</strong>
                &nbsp;|&nbsp; Kỳ cước: <strong>{{H(PeriodHelper.FormatPeriod(data.PeriodYear, data.PeriodMonth))}}</strong>
              </div>
            </div>

            <div class="box-grid">
              <div class="info-card">
                <h2>Thông tin khách hàng &amp; công tơ</h2>
                <div class="kv"><span class="k">Mã khách hàng</span><span class="v mono">{{H(data.CustomerCode)}}</span></div>
                <div class="kv"><span class="k">Họ tên chủ hộ</span><span class="v">{{H(data.CustomerName)}}</span></div>
                <div class="kv"><span class="k">Địa chỉ sử dụng điện</span><span class="v">{{H(data.CustomerAddress)}}</span></div>
                <div class="kv"><span class="k">Loại khách hàng</span><span class="v">{{H(FormatCustomerType(data.CustomerType))}}</span></div>
                <div class="kv"><span class="k">Số sê-ri công tơ</span><span class="v mono">{{H(data.MeterSerialNumber)}}</span></div>
                <div class="kv"><span class="k">Chỉ số / Sản lượng</span><span class="v mono">{{data.OldIndex:N0}} &rarr; {{data.NewIndex:N0}} ({{data.ConsumptionKwh:N0}} kWh)</span></div>
              </div>

              <div class="info-card">
                <h2>Chi tiết giao dịch thanh toán</h2>
                <div class="kv"><span class="k">Trạng thái</span><span class="v" style="color:#047857;">Đã thanh toán đủ</span></div>
                <div class="kv"><span class="k">Thời gian thanh toán</span><span class="v mono">{{paidLocal:dd/MM/yyyy HH:mm:ss}}</span></div>
                <div class="kv"><span class="k">Ngày phát hành HĐ</span><span class="v mono">{{issuedLocal:dd/MM/yyyy HH:mm}}</span></div>
                <div class="kv"><span class="k">Phương thức thanh toán</span><span class="v">{{H(FormatPaymentMethod(data.PaymentMethod))}}</span></div>
                <div class="kv"><span class="k">Mã tham chiếu / GD NH</span><span class="v mono">{{H(SafeDisplay(data.BankReferenceCode))}}</span></div>
                <div class="kv"><span class="k">Mã CQT (nếu có)</span><span class="v mono">{{H(SafeDisplay(data.TaxAuthorityCode))}}</span></div>
              </div>
            </div>

            <table class="bordered">
              <thead>
                <tr>
                  <th style="width:7%;text-align:center;">Bậc</th>
                  <th style="width:35%;">Mô tả mức bậc / khung giờ</th>
                  <th style="width:18%;text-align:center;">Định mức (kWh)</th>
                  <th style="width:12%;text-align:right;">Sản lượng</th>
                  <th style="width:13%;text-align:right;">Đơn giá (đ)</th>
                  <th style="width:15%;text-align:right;">Thành tiền (đ)</th>
                </tr>
              </thead>
              <tbody>
                {{lineRows}}
              </tbody>
            </table>

            <div class="summary-box">
              <div class="kv"><span class="k">Tiền điện trước thuế</span><span class="v mono">{{data.SubtotalVnd:N0}} đ</span></div>
              <div class="kv"><span class="k">Thuế GTGT ({{H(vatPercentText)}})</span><span class="v mono">{{data.VatAmountVnd:N0}} đ</span></div>
              <div class="kv"><span class="k">Tổng giá trị hóa đơn</span><span class="v mono">{{data.TotalVnd:N0}} đ</span></div>
              <div class="kv" style="margin-top:6px;padding-top:6px;border-top:1px dashed #5eead4;align-items:center;">
                <span class="bold" style="color:#0f172a;font-size:13.5px;">SỐ TIỀN ĐÃ THANH TOÁN ĐỦ</span>
                <span class="total-highlight mono">{{data.PaidAmountVnd:N0}} đ</span>
              </div>
              <div style="margin-top:4px;font-size:12px;">
                Số tiền viết bằng chữ: <strong style="font-style:italic;">{{H(amountInWords)}}.</strong>
              </div>
              {{BuildNoteBlock(data.PaymentNote)}}
            </div>

            <div class="seal-footer">
              <div class="qr-box">{{qrSvg}}</div>
              <div style="font-size:11.5px;color:#0f172a;min-width:0;flex:1;">
                <div class="bold" style="color:#0f766e;font-size:12.5px;">&#10004; CHỨNG TỪ XÁC NHẬN THANH TOÁN ĐIỆN TỬ HỢP LỆ</div>
                <div>Mã xác nhận: <strong class="mono">{{H(receiptCode)}}</strong> &nbsp;|&nbsp; Số hóa đơn: <strong class="mono">{{H(data.InvoiceNumber)}}</strong></div>
                <div>Mã băm SHA-256: <span class="mono" style="word-break:break-all;font-size:11px;">{{H(verificationHash)}}</span></div>
                <div style="color:#475569;margin-top:2px;">
                  Xuất chứng từ lúc {{generatedLocal:dd/MM/yyyy HH:mm:ss}} (GMT+7) &nbsp;|&nbsp; Hỗ trợ khách hàng: <strong>{{H(data.Hotline)}}</strong>
                </div>
              </div>
            </div>
          </div>
        </body>
        </html>
        """;
    }

    private static string BuildNoteBlock(string? note) =>
        string.IsNullOrWhiteSpace(note)
            ? string.Empty
            : $"<div style=\"margin-top:4px;font-size:11.5px;color:#475569;\">Ghi chú giao dịch: {H(note)}</div>";

    private static string FormatCustomerType(CustomerType type) =>
        type == CustomerType.Business ? "Ngoài sinh hoạt / Kinh doanh" : "Sinh hoạt";

    private static string FormatPaymentMethod(PaymentMethod method) => method switch
    {
        PaymentMethod.BankTransfer => "Chuyển khoản ngân hàng (VietQR / SePay)",
        PaymentMethod.EWallet => "Ví điện tử",
        PaymentMethod.AutoDebit => "Trích nợ tự động",
        _ => "Tiền mặt tại quầy"
    };

    private static string SafeDisplay(string? value) =>
        string.IsNullOrWhiteSpace(value) ? "—" : value.Trim();

    private static string H(string? text) =>
        SecurityElement.Escape(text ?? string.Empty) ?? string.Empty;

    private static string BuildVectorQrSvg(PaymentReceiptData data, string receiptCode, string verificationHash)
    {
        const int size = 21;
        var seedPayload = $"XNTT|{receiptCode}|{data.InvoiceNumber}|{data.CustomerCode}|{data.PaidAmountVnd}|{verificationHash}";
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(seedPayload));
        var matrix = new bool[size, size];

        DrawFinder(matrix, 0, 0);
        DrawFinder(matrix, size - 7, 0);
        DrawFinder(matrix, 0, size - 7);

        for (var i = 8; i < size - 8; i++)
        {
            matrix[6, i] = i % 2 == 0;
            matrix[i, 6] = i % 2 == 0;
        }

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

        var rects = new StringBuilder();
        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                if (matrix[x, y])
                {
                    rects.Append($"<rect x=\"{x}\" y=\"{y}\" width=\"1\" height=\"1\"/>");
                }
            }
        }

        return $"<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 {size} {size}\" width=\"78\" height=\"78\" shape-rendering=\"crispEdges\"><rect width=\"{size}\" height=\"{size}\" fill=\"#ffffff\"/><g fill=\"#0f172a\">{rects}</g></svg>";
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
}
