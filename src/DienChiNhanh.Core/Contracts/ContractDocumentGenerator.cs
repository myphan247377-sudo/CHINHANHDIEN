using System.Globalization;
using System.IO.Compression;
using System.Security;
using System.Security.Cryptography;
using System.Text;
using DienChiNhanh.Core.Billing;
using DienChiNhanh.Core.Entities;

namespace DienChiNhanh.Core.Contracts;

/// <summary>
/// Bộ sinh tài liệu Hợp đồng mua bán điện thuần .NET BCL:
/// File Word (.docx OOXML &amp; .doc tương thích), Bản thể hiện Hợp đồng điện tử (.html chuẩn A4/PDF) và XML điện tử (.xml).
/// </summary>
public static class ContractDocumentGenerator
{
    private static readonly Encoding Utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

    public static byte[] GenerateDocxBytes(ContractDocumentData data)
    {
        ArgumentNullException.ThrowIfNull(data);

        using var ms = new MemoryStream();
        using (var archive = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            WriteZipEntry(archive, "[Content_Types].xml", BuildContentTypesXml());
            WriteZipEntry(archive, "_rels/.rels", BuildRootRelsXml());
            WriteZipEntry(archive, "word/_rels/document.xml.rels", BuildDocumentRelsXml());
            WriteZipEntry(archive, "word/styles.xml", BuildStylesXml());
            WriteZipEntry(archive, "word/document.xml", BuildDocumentXml(data));
        }

        return ms.ToArray();
    }

    public static string GenerateWordDocHtml(ContractDocumentData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        var bodyContent = BuildContractInnerHtml(data, forWord: true);
        return $$"""
        <html xmlns:o="urn:schemas-microsoft-com:office:office"
              xmlns:w="urn:schemas-microsoft-com:office:word"
              xmlns="http://www.w3.org/TR/REC-html40">
        <head>
          <meta charset="utf-8" />
          <title>Hợp đồng mua bán điện {{H(data.ContractNumber)}}</title>
          <!--[if gte mso 9]>
          <xml>
            <w:WordDocument>
              <w:View>Print</w:View>
              <w:Zoom>100</w:Zoom>
              <w:DoNotOptimizeForBrowser/>
            </w:WordDocument>
          </xml>
          <![endif]-->
          <style>
            @page { size: 21cm 29.7cm; margin: 2cm 2cm 2cm 2.5cm; }
            body { font-family: 'Times New Roman', Times, serif; font-size: 13pt; line-height: 1.45; color: #0f172a; }
            table { border-collapse: collapse; width: 100%; }
            .bordered th, .bordered td { border: 1px solid #475569; padding: 6px 8px; font-size: 11.5pt; }
            .bordered th { background: #eef2ff; font-weight: bold; text-align: left; }
            .center { text-align: center; }
            .bold { font-weight: bold; }
            .italic { font-style: italic; }
            .section-title { font-weight: bold; text-transform: uppercase; margin: 12pt 0 4pt 0; color: #0b3d91; }
            .e-seal { border: 1.5px solid #0f766e; background: #f0fdfa; padding: 8pt 10pt; margin-top: 10pt; font-size: 10.5pt; color: #0f766e; }
          </style>
        </head>
        <body>
          {{bodyContent}}
        </body>
        </html>
        """;
    }

    public static string GenerateElectronicHtml(ContractDocumentData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        var bodyContent = BuildContractInnerHtml(data, forWord: false);
        return $$"""
        <!DOCTYPE html>
        <html lang="vi">
        <head>
          <meta charset="utf-8" />
          <meta name="viewport" content="width=device-width, initial-scale=1.0" />
          <title>Hợp đồng điện tử {{H(data.ContractNumber)}} – {{H(data.CustomerCode)}}</title>
          <style>
            @page { size: A4 portrait; margin: 14mm 15mm 14mm 18mm; }
            * { box-sizing: border-box; }
            body {
              margin: 0;
              padding: 20px;
              background: #e2e8f0;
              color: #0f172a;
              font-family: 'Times New Roman', 'Segoe UI', serif;
              font-size: 13.5px;
              line-height: 1.55;
            }
            .sheet {
              max-width: 794px;
              margin: 0 auto;
              background: #ffffff;
              padding: 30px 36px;
              border: 1px solid #cbd5e1;
              box-shadow: 0 10px 30px rgba(15, 23, 42, 0.08);
            }
            @media print {
              body { background: #ffffff; padding: 0; }
              .sheet { border: none; box-shadow: none; padding: 0; max-width: none; }
            }
            table { border-collapse: collapse; width: 100%; }
            .bordered th, .bordered td { border: 1px solid #64748b; padding: 6px 9px; font-size: 12.5px; vertical-align: top; }
            .bordered th { background: #eff6ff; color: #0b3d91; font-weight: 700; text-align: left; }
            .center { text-align: center; }
            .bold { font-weight: 700; }
            .italic { font-style: italic; }
            .section-title {
              font-weight: 700;
              text-transform: uppercase;
              color: #0b3d91;
              margin: 14px 0 6px 0;
              padding-bottom: 3px;
              border-bottom: 1px solid #dbeafe;
              font-size: 13.5px;
            }
            .party-box {
              border: 1px solid #cbd5e1;
              background: #f8fafc;
              border-radius: 6px;
              padding: 10px 14px;
              margin: 8px 0;
            }
            .e-seal {
              border: 1.5px solid #0f766e;
              background: #f0fdfa;
              border-radius: 8px;
              padding: 12px 14px;
              margin-top: 14px;
              display: flex;
              gap: 14px;
              align-items: center;
              color: #0f766e;
              font-family: 'Segoe UI', sans-serif;
              font-size: 12px;
            }
            .qr-box {
              background: #ffffff;
              border: 1px solid #99f6e4;
              padding: 6px;
              border-radius: 6px;
              flex-shrink: 0;
            }
            .mono { font-family: Consolas, 'Courier New', monospace; }
            .meta-pill {
              display: inline-block;
              background: #eff6ff;
              color: #0b3d91;
              border: 1px solid #bfdbfe;
              padding: 2px 10px;
              border-radius: 999px;
              font-family: 'Segoe UI', sans-serif;
              font-size: 11.5px;
              font-weight: 600;
            }
          </style>
        </head>
        <body>
          <div class="sheet">
            {{bodyContent}}
          </div>
        </body>
        </html>
        """;
    }

    public static string GenerateElectronicXml(ContractDocumentData data)
    {
        ArgumentNullException.ThrowIfNull(data);

        var sb = new StringBuilder();
        sb.AppendLine("<?xml version=\"1.0\" encoding=\"utf-8\"?>");
        sb.AppendLine("<HopDongDienTu>");
        sb.AppendLine("  <ThongTinChung>");
        sb.AppendLine($"    <SoHopDong>{X(data.ContractNumber)}</SoHopDong>");
        sb.AppendLine($"    <MaHopDongDienTu>{X(data.ElectronicContractCode)}</MaHopDongDienTu>");
        sb.AppendLine($"    <NgayKy>{data.SignedDate:yyyy-MM-dd}</NgayKy>");
        sb.AppendLine($"    <TrangThai>{X(data.StatusLabel)}</TrangThai>");
        sb.AppendLine($"    <LoaiHopDong>{X(ContractDocumentData.FormatCustomerType(data.CustomerType))}</LoaiHopDong>");
        sb.AppendLine($"    <SoHoDungChung>{data.HouseholdCount}</SoHoDungChung>");
        sb.AppendLine($"    <CapDienAp>{X(ContractDocumentData.FormatVoltageLevel(data.VoltageLevel))}</CapDienAp>");
        sb.AppendLine("  </ThongTinChung>");

        sb.AppendLine("  <BenBanDien>");
        sb.AppendLine($"    <TenDonVi>{X(data.ProviderName)}</TenDonVi>");
        sb.AppendLine($"    <DaiDien>{X(data.ProviderRepresentative)}</DaiDien>");
        sb.AppendLine($"    <MaSoThue>{X(data.ProviderTaxCode)}</MaSoThue>");
        sb.AppendLine($"    <DiaChi>{X(data.ProviderAddress)}</DiaChi>");
        sb.AppendLine($"    <TaiKhoanThanhToan>{X(data.BankAccountInfo)}</TaiKhoanThanhToan>");
        sb.AppendLine($"    <Hotline>{X(data.Hotline)}</Hotline>");
        sb.AppendLine("  </BenBanDien>");

        sb.AppendLine("  <BenMuaDien>");
        sb.AppendLine($"    <MaKhachHang>{X(data.CustomerCode)}</MaKhachHang>");
        sb.AppendLine($"    <HoTen>{X(data.CustomerFullName)}</HoTen>");
        sb.AppendLine($"    <CccdMst>{X(SafeDisplay(data.CccdMst))}</CccdMst>");
        sb.AppendLine($"    <SoDienThoai>{X(SafeDisplay(data.Phone))}</SoDienThoai>");
        sb.AppendLine($"    <Email>{X(SafeDisplay(data.Email))}</Email>");
        sb.AppendLine($"    <DiaChiSuDungDien>{X(data.ServiceAddress)}</DiaChiSuDungDien>");
        sb.AppendLine($"    <TaiKhoanCongKH>{X(SafeDisplay(data.LinkedUsername))}</TaiKhoanCongKH>");
        sb.AppendLine("  </BenMuaDien>");

        sb.AppendLine("  <ThongSoCongTo>");
        sb.AppendLine($"    <SoSeriCongTo>{X(data.MeterSerialNumber)}</SoSeriCongTo>");
        sb.AppendLine($"    <KyBatDau>{PeriodHelper.FormatPeriod(data.StartYear, data.StartMonth)}</KyBatDau>");
        sb.AppendLine($"    <ChiSoBanDau>{data.InitialIndex}</ChiSoBanDau>");
        sb.AppendLine($"    <SoChuSoMat>{data.DialDigits}</SoChuSoMat>");
        sb.AppendLine($"    <HeSoNhan>{data.Multiplier.ToString("0.##", CultureInfo.InvariantCulture)}</HeSoNhan>");
        sb.AppendLine($"    <MaNiemChi>{X(SafeDisplay(data.SealCode))}</MaNiemChi>");
        sb.AppendLine($"    <TuyenGhi>{X(SafeDisplay(data.ReadingRouteCode))}</TuyenGhi>");
        sb.AppendLine($"    <TramBienAp>{X(SafeDisplay(data.SubstationName))}</TramBienAp>");
        sb.AppendLine("  </ThongSoCongTo>");

        sb.AppendLine("  <DanhSachMucDich>");
        foreach (var p in GetNormalizedPurposes(data))
        {
            sb.AppendLine(
                $"    <MucDich Ma=\"{X(p.Code)}\" TyLePhanTram=\"{p.Percentage.ToString("0.##", CultureInfo.InvariantCulture)}\">{X(p.Name)}</MucDich>");
        }
        sb.AppendLine("  </DanhSachMucDich>");

        sb.AppendLine("  <ChungThuSo>");
        sb.AppendLine($"    <MaHopDongDienTu>{X(data.ElectronicContractCode)}</MaHopDongDienTu>");
        sb.AppendLine("    <ThuatToan>SHA-256</ThuatToan>");
        sb.AppendLine($"    <MaBamChuKy>{X(data.DigitalSignatureHash)}</MaBamChuKy>");
        sb.AppendLine($"    <NgayKyUtc>{data.SignedAtUtc:O}</NgayKyUtc>");
        sb.AppendLine("    <TrangThai>HOP_LE</TrangThai>");
        sb.AppendLine("  </ChungThuSo>");
        sb.AppendLine("</HopDongDienTu>");
        return sb.ToString();
    }

    private static string BuildContractInnerHtml(ContractDocumentData data, bool forWord)
    {
        var purposes = GetNormalizedPurposes(data);
        var purposeRows = string.Join("", purposes.Select(p =>
            $"<tr><td>{H(p.Code)}</td><td>{H(p.Name)}</td><td class=\"center bold\">{p.Percentage:0.##}%</td></tr>"));

        var signedLocal = data.SignedAtUtc.ToLocalTime();
        var qrMarkup = forWord
            ? string.Empty
            : $"<div class=\"qr-box\">{BuildVectorQrSvg(data)}</div>";

        return $$"""
        <table style="margin-bottom:10px;">
          <tr>
            <td style="width:45%;vertical-align:top;text-align:center;">
              <div class="bold" style="font-size:12px;color:#0b3d91;">{{H(data.ProviderName)}}</div>
              <div style="font-size:11.5px;">MST: {{H(data.ProviderTaxCode)}}</div>
              <div style="font-size:11.5px;">Hotline CSKH: <strong>{{H(data.Hotline)}}</strong></div>
            </td>
            <td style="width:55%;vertical-align:top;text-align:center;">
              <div class="bold" style="font-size:12.5px;">CỘNG HÒA XÃ HỘI CHỦ NGHĨA VIỆT NAM</div>
              <div class="bold" style="font-size:12px;text-decoration:underline;">Độc lập - Tự do - Hạnh phúc</div>
              <div class="italic" style="font-size:11.5px;margin-top:4px;">Hà Nội, ngày {{data.SignedDate:dd}} tháng {{data.SignedDate:MM}} năm {{data.SignedDate:yyyy}}</div>
            </td>
          </tr>
        </table>

        <div class="center" style="margin:12px 0 8px 0;">
          <div class="bold" style="font-size:17px;color:#0b3d91;letter-spacing:0.3px;">HỢP ĐỒNG MUA BÁN ĐIỆN</div>
          <div class="bold" style="font-size:13px;">(Phục vụ mục đích {{H(ContractDocumentData.FormatCustomerType(data.CustomerType))}})</div>
          <div style="margin-top:4px;font-size:12.5px;">
            Số hợp đồng: <strong class="mono">{{H(data.ContractNumber)}}</strong>
            &nbsp;|&nbsp;
            <span class="meta-pill">Mã HĐ điện tử: {{H(data.ElectronicContractCode)}}</span>
            &nbsp;|&nbsp;
            <span style="display:inline-block;background:#dcfce7;color:#166534;border:1px solid #86efac;padding:2px 10px;border-radius:999px;font-family:'Segoe UI',sans-serif;font-size:11.5px;font-weight:700;">&#10004; ĐÃ KÝ XÁC THỰC · {{data.SignedDate:dd/MM/yyyy}}</span>
          </div>
        </div>

        <div class="italic" style="font-size:12px;margin-bottom:10px;">
          Căn cứ Luật Điện lực số 61/2024/QH15; Luật Giao dịch điện tử số 20/2023/QH15; Quyết định 2892/QĐ-BCT ngày 31/10/2026 của Bộ Công Thương và các quy định pháp luật hiện hành về mua bán điện. Hai bên thống nhất ký kết Hợp đồng mua bán điện với các nội dung sau:
        </div>

        <div class="party-box">
          <div class="bold" style="color:#0b3d91;margin-bottom:4px;">BÊN BÁN ĐIỆN (BÊN A): {{H(data.ProviderName)}}</div>
          <div>Đại diện: <strong>{{H(data.ProviderRepresentative)}}</strong> &nbsp;|&nbsp; Mã số thuế: <strong>{{H(data.ProviderTaxCode)}}</strong></div>
          <div>Địa chỉ trụ sở: {{H(data.ProviderAddress)}}</div>
          <div>Tài khoản nhận thanh toán: <strong>{{H(data.BankAccountInfo)}}</strong> &nbsp;|&nbsp; Hotline: <strong>{{H(data.Hotline)}}</strong></div>
        </div>

        <div class="party-box">
          <div class="bold" style="color:#0b3d91;margin-bottom:4px;">BÊN MUA ĐIỆN (BÊN B): {{H(data.CustomerFullName)}}</div>
          <div>Mã khách hàng: <strong class="mono">{{H(data.CustomerCode)}}</strong> &nbsp;|&nbsp; Trạng thái: <strong>{{H(data.StatusLabel)}}</strong></div>
          <div>Số CCCD / MST: <strong>{{H(SafeDisplay(data.CccdMst))}}</strong> &nbsp;|&nbsp; Điện thoại: <strong>{{H(SafeDisplay(data.Phone))}}</strong> &nbsp;|&nbsp; Email: {{H(SafeDisplay(data.Email))}}</div>
          <div>Địa chỉ sử dụng điện: <strong>{{H(data.ServiceAddress)}}</strong></div>
          <div>Tài khoản tra cứu &amp; thanh toán trực tuyến: <strong class="mono">{{H(string.IsNullOrWhiteSpace(data.LinkedUsername) ? "Chưa kích hoạt" : "@" + data.LinkedUsername)}}</strong></div>
        </div>

        <div class="section-title">Điều 1. Thông số điểm đo, công tơ &amp; mục đích sử dụng điện</div>
        <table class="bordered" style="margin-bottom:8px;">
          <tr>
            <th style="width:28%;">Số sê-ri công tơ</th>
            <td style="width:22%;" class="mono bold">{{H(data.MeterSerialNumber)}}</td>
            <th style="width:28%;">Kỳ bắt đầu hiệu lực</th>
            <td style="width:22%;">{{H(PeriodHelper.FormatPeriod(data.StartYear, data.StartMonth))}}</td>
          </tr>
          <tr>
            <th>Chỉ số ban đầu (kWh)</th>
            <td class="mono bold">{{data.InitialIndex:N0}}</td>
            <th>Số chữ số mặt / HSN</th>
            <td>{{data.DialDigits}} số · HSN {{data.Multiplier:0.##}}</td>
          </tr>
          <tr>
            <th>Số hộ dùng chung</th>
            <td><strong>{{data.HouseholdCount}}</strong> hộ</td>
            <th>Cấp điện áp</th>
            <td>{{H(ContractDocumentData.FormatVoltageLevel(data.VoltageLevel))}}</td>
          </tr>
          <tr>
            <th>Tuyến ghi / Trạm biến áp</th>
            <td>{{H(FormatRouteAndSubstation(data))}}</td>
            <th>Mã niêm chì</th>
            <td>{{H(SafeDisplay(data.SealCode))}}</td>
          </tr>
        </table>

        <table class="bordered">
          <thead>
            <tr>
              <th style="width:24%;">Mã nhóm giá</th>
              <th style="width:56%;">Mục đích sử dụng điện áp giá</th>
              <th style="width:20%;text-align:center;">Tỷ lệ (%)</th>
            </tr>
          </thead>
          <tbody>
            {{purposeRows}}
          </tbody>
        </table>

        <div class="section-title">Điều 2. Giá bán điện, phương thức đo đếm &amp; thanh toán</div>
        <div>1. Giá bán điện áp dụng theo biểu giá do Bộ Công Thương quy định tại từng thời điểm (hiện hành theo QĐ 2892/QĐ-BCT &amp; QĐ 963/QĐ-BCT, thuế GTGT 8% theo quy định hiện hành).</div>
        <div>2. Chỉ số công tơ được ghi định kỳ hằng tháng; các trường hợp sản lượng biến động bất thường (&ge; ±30% hoặc 0 kWh) sẽ được phúc tra hiện trường trước khi phát hành hóa đơn điện tử.</div>
        <div>3. Bên B thanh toán tiền điện trong vòng 15 ngày kể từ ngày phát hành hóa đơn qua quầy giao dịch hoặc chuyển khoản VietQR động (<strong>{{H(data.BankAccountInfo)}}</strong>, đối soát tự động SePay).</div>

        <div class="section-title">Điều 3. Quyền, nghĩa vụ &amp; ngừng/tái lập cấp điện</div>
        <div>1. Bên A bảo đảm chất lượng điện năng, thông báo kịp thời hóa đơn điện tử và các thông báo nhắc nợ quá hạn (sau 5 ngày và 10 ngày).</div>
        <div>2. Quá hạn thanh toán trên 15 ngày dù đã nhắc nợ, Bên A có quyền ngừng cấp điện sau khi thông báo trước 24 giờ và tái lập trong vòng 24 giờ kể từ khi Bên B hoàn tất nghĩa vụ thanh toán.</div>
        <div>3. Bên B bảo quản công tơ, niêm chì đo đếm, phối hợp phúc tra và kịp thời thông báo thay đổi mục đích sử dụng điện hoặc số hộ dùng chung.</div>

        <div class="section-title">Điều 4. Hiệu lực &amp; giá trị pháp lý hợp đồng điện tử</div>
        <div>1. Hợp đồng có hiệu lực kể từ ngày ký và được lập thành bản giấy/Word/PDF hoặc Hợp đồng điện tử theo Luật Giao dịch điện tử 20/2023/QH15.</div>
        <div>2. Mọi thắc mắc hoặc yêu cầu hỗ trợ kỹ thuật, vui lòng liên hệ tổng đài/hotline chăm sóc khách hàng: <strong>{{H(data.Hotline)}}</strong>.</div>

        <div class="e-seal">
          {{qrMarkup}}
          <div>
            <div class="bold" style="font-size:12.5px;">&#10004; CHỨNG THỰC HỢP ĐỒNG ĐIỆN TỬ HỢP LỆ (SHA-256 DIGITAL SIGNATURE)</div>
            <div>Mã HĐĐT: <strong class="mono">{{H(data.ElectronicContractCode)}}</strong> &nbsp;|&nbsp; Số HĐ: <strong class="mono">{{H(data.ContractNumber)}}</strong></div>
            <div>Mã băm chữ ký số: <span class="mono" style="word-break:break-all;">{{H(data.DigitalSignatureHash)}}</span></div>
            <div>Thời điểm xác thực: {{signedLocal:dd/MM/yyyy HH:mm:ss}} (GMT+7) &nbsp;|&nbsp; Kênh hỗ trợ KH: <strong>{{H(data.Hotline)}}</strong></div>
          </div>
        </div>

        <table style="margin-top:16px;">
          <tr>
            <td style="width:50%;text-align:center;vertical-align:top;">
              <div class="bold">ĐẠI DIỆN BÊN BÁN ĐIỆN (BÊN A)</div>
              <div class="italic" style="font-size:11.5px;">(Đã ký số điện tử)</div>
              <div style="margin-top:10px;display:inline-block;border:1px solid #0f766e;background:#f0fdfa;color:#0f766e;padding:6px 12px;font-size:11px;">
                <strong>{{H(data.ProviderName)}}</strong><br/>
                Mã HĐĐT: {{H(data.ElectronicContractCode)}}
              </div>
              <div class="bold" style="margin-top:8px;">{{H(data.ProviderRepresentative)}}</div>
            </td>
            <td style="width:50%;text-align:center;vertical-align:top;">
              <div class="bold">ĐẠI DIỆN BÊN MUA ĐIỆN (BÊN B)</div>
              <div class="italic" style="font-size:11.5px;color:#0f766e;">(Đã ký xác nhận · {{data.SignedDate:dd/MM/yyyy}})</div>
              <div style="margin-top:10px;display:inline-block;border:1px dashed #64748b;background:#f8fafc;color:#334155;padding:6px 12px;font-size:11px;">
                Khách hàng: <strong>{{H(data.CustomerCode)}}</strong><br/>
                Trạng thái: {{H(data.StatusLabel)}}
              </div>
              <div class="bold" style="margin-top:8px;">{{H(data.CustomerFullName)}}</div>
            </td>
          </tr>
        </table>
        """;
    }

    private static string BuildVectorQrSvg(ContractDocumentData data)
    {
        const int size = 21;
        var seedPayload = $"EHD|{data.ElectronicContractCode}|{data.ContractNumber}|{data.CustomerCode}|{data.DigitalSignatureHash}";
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

    private static void WriteZipEntry(ZipArchive archive, string entryName, string content)
    {
        var entry = archive.CreateEntry(entryName, CompressionLevel.Optimal);
        using var stream = entry.Open();
        using var writer = new StreamWriter(stream, Utf8NoBom);
        writer.Write(content);
    }

    private static string BuildContentTypesXml() =>
        """
        <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
        <Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">
          <Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>
          <Default Extension="xml" ContentType="application/xml"/>
          <Override PartName="/word/document.xml" ContentType="application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml"/>
          <Override PartName="/word/styles.xml" ContentType="application/vnd.openxmlformats-officedocument.wordprocessingml.styles+xml"/>
        </Types>
        """;

    private static string BuildRootRelsXml() =>
        """
        <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
        <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
          <Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="word/document.xml"/>
        </Relationships>
        """;

    private static string BuildDocumentRelsXml() =>
        """
        <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
        <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
          <Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles" Target="styles.xml"/>
        </Relationships>
        """;

    private static string BuildStylesXml() =>
        """
        <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
        <w:styles xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main">
          <w:docDefaults>
            <w:rPrDefault>
              <w:rPr>
                <w:rFonts w:ascii="Times New Roman" w:hAnsi="Times New Roman" w:cs="Times New Roman" w:eastAsia="Times New Roman"/>
                <w:sz w:val="26"/>
                <w:szCs w:val="26"/>
                <w:color w:val="0F172A"/>
              </w:rPr>
            </w:rPrDefault>
            <w:pPrDefault>
              <w:pPr>
                <w:spacing w:after="100" w:line="276" w:lineRule="auto"/>
              </w:pPr>
            </w:pPrDefault>
          </w:docDefaults>
          <w:style w:type="paragraph" w:default="1" w:styleId="Normal">
            <w:name w:val="Normal"/>
          </w:style>
        </w:styles>
        """;

    private static string BuildDocumentXml(ContractDocumentData data)
    {
        var sb = new StringBuilder();
        sb.AppendLine("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>");
        sb.AppendLine("<w:document xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\">");
        sb.AppendLine("  <w:body>");

        // Header 2-column borderless table (Provider + National Motto)
        sb.AppendLine(BuildBorderlessTwoColumnTable(
            [
                (data.ProviderName, true, "0B3D91", 22),
                ($"MST: {data.ProviderTaxCode}", false, "334155", 20),
                ($"Hotline CSKH: {data.Hotline}", true, "0F172A", 20)
            ],
            [
                ("CỘNG HÒA XÃ HỘI CHỦ NGHĨA VIỆT NAM", true, "0F172A", 22),
                ("Độc lập - Tự do - Hạnh phúc", true, "0F172A", 22),
                ($"Hà Nội, ngày {data.SignedDate:dd} tháng {data.SignedDate:MM} năm {data.SignedDate:yyyy}", false, "334155", 20)
            ]));

        sb.AppendLine(BuildParagraph("HỢP ĐỒNG MUA BÁN ĐIỆN", bold: true, align: "center", sizeHalfPts: 32, colorHex: "0B3D91", spaceBefore: 160, spaceAfter: 40));
        sb.AppendLine(BuildParagraph($"(Mục đích: {ContractDocumentData.FormatCustomerType(data.CustomerType)})", bold: true, align: "center", sizeHalfPts: 24, spaceAfter: 40));
        sb.AppendLine(BuildParagraph($"Số hợp đồng: {data.ContractNumber}   |   Mã HĐ điện tử: {data.ElectronicContractCode}   |   ĐÃ KÝ XÁC THỰC ({data.SignedDate:dd/MM/yyyy})", bold: true, align: "center", sizeHalfPts: 22, colorHex: "0F766E", spaceAfter: 140));

        sb.AppendLine(BuildParagraph(
            "Căn cứ Luật Điện lực số 61/2024/QH15; Luật Giao dịch điện tử số 20/2023/QH15; Quyết định 2892/QĐ-BCT ngày 31/10/2026 của Bộ Công Thương và các quy định pháp luật hiện hành. Hai bên thống nhất ký kết Hợp đồng mua bán điện với các điều khoản sau:",
            italic: true,
            sizeHalfPts: 22,
            spaceAfter: 120));

        sb.AppendLine(BuildParagraph($"BÊN BÁN ĐIỆN (BÊN A): {data.ProviderName}", bold: true, colorHex: "0B3D91", spaceAfter: 40));
        sb.AppendLine(BuildParagraph($"Đại diện: {data.ProviderRepresentative}   |   Mã số thuế: {data.ProviderTaxCode}", spaceAfter: 40));
        sb.AppendLine(BuildParagraph($"Địa chỉ: {data.ProviderAddress}", spaceAfter: 40));
        sb.AppendLine(BuildParagraph($"Tài khoản thanh toán: {data.BankAccountInfo}   |   Hotline: {data.Hotline}", spaceAfter: 120));

        sb.AppendLine(BuildParagraph($"BÊN MUA ĐIỆN (BÊN B): {data.CustomerFullName}", bold: true, colorHex: "0B3D91", spaceAfter: 40));
        sb.AppendLine(BuildParagraph($"Mã khách hàng: {data.CustomerCode}   |   Trạng thái hợp đồng: {data.StatusLabel}", spaceAfter: 40));
        sb.AppendLine(BuildParagraph($"Số CCCD / MST: {SafeDisplay(data.CccdMst)}   |   SĐT: {SafeDisplay(data.Phone)}   |   Email: {SafeDisplay(data.Email)}", spaceAfter: 40));
        sb.AppendLine(BuildParagraph($"Địa chỉ sử dụng điện: {data.ServiceAddress}", spaceAfter: 40));
        sb.AppendLine(BuildParagraph($"Tài khoản cổng khách hàng: {(string.IsNullOrWhiteSpace(data.LinkedUsername) ? "Chưa kích hoạt" : "@" + data.LinkedUsername)}", spaceAfter: 140));

        sb.AppendLine(BuildParagraph("ĐIỀU 1. THÔNG SỐ ĐIỂM ĐO, CÔNG TƠ & MỤC ĐÍCH SỬ DỤNG ĐIỆN", bold: true, colorHex: "0B3D91", spaceBefore: 80, spaceAfter: 80));

        sb.AppendLine(BuildBorderedTable(
            ["Hạng mục thông số", "Chi tiết áp dụng"],
            [
                ["Số sê-ri công tơ", data.MeterSerialNumber],
                ["Kỳ bắt đầu hiệu lực", PeriodHelper.FormatPeriod(data.StartYear, data.StartMonth)],
                ["Chỉ số ban đầu (kWh)", $"{data.InitialIndex:N0} kWh (Mặt {data.DialDigits} số, HSN {data.Multiplier:0.##})"],
                ["Số hộ dùng chung", $"{data.HouseholdCount} hộ"],
                ["Cấp điện áp", ContractDocumentData.FormatVoltageLevel(data.VoltageLevel)],
                ["Tuyến ghi / Trạm biến áp", FormatRouteAndSubstation(data)],
                ["Mã niêm chì", SafeDisplay(data.SealCode)]
            ],
            [3600, 5400]));

        sb.AppendLine(BuildParagraph("Phân bổ mục đích sử dụng điện (tổng = 100%):", bold: true, spaceBefore: 100, spaceAfter: 60));

        var purposeRows = GetNormalizedPurposes(data)
            .Select(p => new[] { p.Code, p.Name, $"{p.Percentage:0.##}%" })
            .ToArray();
        sb.AppendLine(BuildBorderedTable(
            ["Mã nhóm giá", "Mục đích sử dụng điện", "Tỷ lệ (%)"],
            purposeRows,
            [2000, 5400, 1600]));

        sb.AppendLine(BuildParagraph("ĐIỀU 2. GIÁ BÁN ĐIỆN, GHI CHỈ SỐ & THANH TOÁN", bold: true, colorHex: "0B3D91", spaceBefore: 120, spaceAfter: 60));
        sb.AppendLine(BuildParagraph("1. Giá bán điện áp dụng theo QĐ 2892/QĐ-BCT (sinh hoạt 5 bậc / ngoài sinh hoạt theo 3 khung giờ BT-TĐ-CĐ hoặc giá phẳng HCSN) và thuế GTGT 8% theo quy định hiện hành.", spaceAfter: 40));
        sb.AppendLine(BuildParagraph("2. Chỉ số công tơ được ghi hằng tháng; các trường hợp tăng/giảm bất thường (>= ±30% hoặc 0 kWh) được lập phiếu phúc tra kiểm chứng trước khi phát hành hóa đơn.", spaceAfter: 40));
        sb.AppendLine(BuildParagraph($"3. Thời hạn thanh toán là 15 ngày kể từ ngày phát hành HĐĐT qua quầy hoặc VietQR ({data.BankAccountInfo}, đối soát tự động SePay).", spaceAfter: 100));

        sb.AppendLine(BuildParagraph("ĐIỀU 3. QUYỀN, NGHĨA VỤ & NGỪNG/TÁI LẬP CẤP ĐIỆN", bold: true, colorHex: "0B3D91", spaceBefore: 80, spaceAfter: 60));
        sb.AppendLine(BuildParagraph("1. Bên A bảo đảm cung cấp điện ổn định, gửi thông báo hóa đơn và nhắc nợ khi quá hạn 5 ngày và 10 ngày.", spaceAfter: 40));
        sb.AppendLine(BuildParagraph("2. Quá hạn thanh toán trên 15 ngày, Bên A thực hiện thông báo trước 24 giờ và ngừng cấp điện theo quy định; tái lập cấp điện trong vòng 24 giờ sau khi Bên B nộp đủ.", spaceAfter: 40));
        sb.AppendLine(BuildParagraph("3. Bên B bảo quản thiết bị đo đếm, niêm chì và thông báo kịp thời khi thay đổi mục đích sử dụng điện hoặc số hộ dùng chung.", spaceAfter: 100));

        sb.AppendLine(BuildParagraph("ĐIỀU 4. HIỆU LỰC & CHỨNG THỰC HỢP ĐỒNG ĐIỆN TỬ", bold: true, colorHex: "0B3D91", spaceBefore: 80, spaceAfter: 60));
        sb.AppendLine(BuildParagraph($"1. Hợp đồng có hiệu lực từ ngày {data.SignedDate:dd/MM/yyyy}, được lưu trữ song song bản giấy/Word/PDF và Hợp đồng điện tử có giá trị pháp lý tương đương.", spaceAfter: 40));
        sb.AppendLine(BuildParagraph($"2. Chứng thực điện tử: Mã HĐĐT {data.ElectronicContractCode} | Thuật toán SHA-256 | Mã băm: {data.DigitalSignatureHash}", bold: true, colorHex: "0F766E", sizeHalfPts: 20, spaceAfter: 40));
        sb.AppendLine(BuildParagraph($"3. Thời điểm ký xác thực: {data.SignedAtUtc.ToLocalTime():dd/MM/yyyy HH:mm:ss} (GMT+7) | Hotline hỗ trợ KH: {data.Hotline}", sizeHalfPts: 20, spaceAfter: 160));

        sb.AppendLine(BuildBorderlessTwoColumnTable(
            [
                ("ĐẠI DIỆN BÊN BÁN ĐIỆN (BÊN A)", true, "0F172A", 24),
                ("(Đã ký số điện tử hợp lệ)", false, "0F766E", 20),
                ($"Mã HĐĐT: {data.ElectronicContractCode}", true, "0F766E", 20),
                ("", false, "0F172A", 20),
                (data.ProviderRepresentative, true, "0F172A", 24)
            ],
            [
                ("ĐẠI DIỆN BÊN MUA ĐIỆN (BÊN B)", true, "0F172A", 24),
                ($"(Đã ký xác nhận · {data.SignedDate:dd/MM/yyyy})", false, "0F766E", 20),
                ($"Mã KH: {data.CustomerCode} ({data.StatusLabel})", false, "475569", 20),
                ("", false, "0F172A", 20),
                (data.CustomerFullName, true, "0F172A", 24)
            ]));

        // Page size A4 (11906 x 16838 twips), margins: top/bottom/right ~2cm (1134), left ~2.5cm (1417)
        sb.AppendLine("""
            <w:sectPr>
              <w:pgSz w:w="11906" w:h="16838"/>
              <w:pgMar w:top="1134" w:right="1134" w:bottom="1134" w:left="1417" w:header="720" w:footer="720" w:gutter="0"/>
            </w:sectPr>
          </w:body>
        </w:document>
        """);

        return sb.ToString();
    }

    private static string BuildParagraph(
        string text,
        bool bold = false,
        bool italic = false,
        string align = "left",
        int sizeHalfPts = 24,
        string colorHex = "0F172A",
        int spaceBefore = 0,
        int spaceAfter = 60)
    {
        var jc = align switch
        {
            "center" => "<w:jc w:val=\"center\"/>",
            "right" => "<w:jc w:val=\"right\"/>",
            "both" => "<w:jc w:val=\"both\"/>",
            _ => string.Empty
        };

        var rPr = new StringBuilder();
        if (bold) rPr.Append("<w:b/>");
        if (italic) rPr.Append("<w:i/>");
        rPr.Append($"<w:color w:val=\"{colorHex}\"/>");
        rPr.Append($"<w:sz w:val=\"{sizeHalfPts}\"/><w:szCs w:val=\"{sizeHalfPts}\"/>");

        return $"""
            <w:p>
              <w:pPr>{jc}<w:spacing w:before="{spaceBefore}" w:after="{spaceAfter}" w:line="276" w:lineRule="auto"/></w:pPr>
              <w:r><w:rPr>{rPr}</w:rPr><w:t xml:space="preserve">{X(text)}</w:t></w:r>
            </w:p>
            """;
    }

    private static string BuildBorderlessTwoColumnTable(
        IReadOnlyList<(string Text, bool Bold, string ColorHex, int SizeHalfPts)> leftLines,
        IReadOnlyList<(string Text, bool Bold, string ColorHex, int SizeHalfPts)> rightLines)
    {
        var leftParagraphs = string.Join("", leftLines.Select(l =>
            BuildParagraph(l.Text, bold: l.Bold, align: "center", sizeHalfPts: l.SizeHalfPts, colorHex: l.ColorHex, spaceAfter: 30)));
        var rightParagraphs = string.Join("", rightLines.Select(l =>
            BuildParagraph(l.Text, bold: l.Bold, align: "center", sizeHalfPts: l.SizeHalfPts, colorHex: l.ColorHex, spaceAfter: 30)));

        return $"""
            <w:tbl>
              <w:tblPr>
                <w:tblW w:w="9000" w:type="dxa"/>
                <w:tblBorders>
                  <w:top w:val="none"/><w:left w:val="none"/><w:bottom w:val="none"/><w:right w:val="none"/><w:insideH w:val="none"/><w:insideV w:val="none"/>
                </w:tblBorders>
              </w:tblPr>
              <w:tblGrid><w:gridCol w:w="4500"/><w:gridCol w:w="4500"/></w:tblGrid>
              <w:tr>
                <w:tc><w:tcPr><w:tcW w:w="4500" w:type="dxa"/></w:tcPr>{leftParagraphs}</w:tc>
                <w:tc><w:tcPr><w:tcW w:w="4500" w:type="dxa"/></w:tcPr>{rightParagraphs}</w:tc>
              </w:tr>
            </w:tbl>
            """;
    }

    private static string BuildBorderedTable(
        IReadOnlyList<string> headers,
        IReadOnlyList<string[]> rows,
        IReadOnlyList<int> colWidths)
    {
        var sb = new StringBuilder();
        sb.AppendLine("<w:tbl>");
        sb.AppendLine("  <w:tblPr>");
        sb.AppendLine($"    <w:tblW w:w=\"{colWidths.Sum()}\" w:type=\"dxa\"/>");
        sb.AppendLine("    <w:tblBorders>");
        sb.AppendLine("      <w:top w:val=\"single\" w:sz=\"4\" w:space=\"0\" w:color=\"64748B\"/>");
        sb.AppendLine("      <w:left w:val=\"single\" w:sz=\"4\" w:space=\"0\" w:color=\"64748B\"/>");
        sb.AppendLine("      <w:bottom w:val=\"single\" w:sz=\"4\" w:space=\"0\" w:color=\"64748B\"/>");
        sb.AppendLine("      <w:right w:val=\"single\" w:sz=\"4\" w:space=\"0\" w:color=\"64748B\"/>");
        sb.AppendLine("      <w:insideH w:val=\"single\" w:sz=\"4\" w:space=\"0\" w:color=\"CBD5E1\"/>");
        sb.AppendLine("      <w:insideV w:val=\"single\" w:sz=\"4\" w:space=\"0\" w:color=\"CBD5E1\"/>");
        sb.AppendLine("    </w:tblBorders>");
        sb.AppendLine("  </w:tblPr>");
        sb.Append("  <w:tblGrid>");
        foreach (var w in colWidths) sb.Append($"<w:gridCol w:w=\"{w}\"/>");
        sb.AppendLine("</w:tblGrid>");

        // Header row
        sb.AppendLine("  <w:tr>");
        for (var i = 0; i < headers.Count; i++)
        {
            sb.AppendLine($"    <w:tc><w:tcPr><w:tcW w:w=\"{colWidths[i]}\" w:type=\"dxa\"/><w:shd w:val=\"clear\" w:color=\"auto\" w:fill=\"EFF6FF\"/></w:tcPr>{BuildParagraph(headers[i], bold: true, sizeHalfPts: 22, colorHex: "0B3D91", spaceBefore: 30, spaceAfter: 30)}</w:tc>");
        }
        sb.AppendLine("  </w:tr>");

        foreach (var row in rows)
        {
            sb.AppendLine("  <w:tr>");
            for (var i = 0; i < headers.Count; i++)
            {
                var cellText = i < row.Length ? row[i] : string.Empty;
                sb.AppendLine($"    <w:tc><w:tcPr><w:tcW w:w=\"{colWidths[i]}\" w:type=\"dxa\"/></w:tcPr>{BuildParagraph(cellText, sizeHalfPts: 22, spaceBefore: 30, spaceAfter: 30)}</w:tc>");
            }
            sb.AppendLine("  </w:tr>");
        }

        sb.AppendLine("</w:tbl>");
        return sb.ToString();
    }

    private static IReadOnlyList<ContractPurposeItem> GetNormalizedPurposes(ContractDocumentData data)
    {
        if (data.Purposes is { Count: > 0 })
        {
            return data.Purposes;
        }

        return data.CustomerType == CustomerType.Business
            ? [new ContractPurposeItem("KD_KHAC", "Kinh doanh dịch vụ khác", 100m)]
            : [new ContractPurposeItem("SH", "Sinh hoạt bậc thang", 100m)];
    }

    private static string FormatRouteAndSubstation(ContractDocumentData data)
    {
        var route = string.IsNullOrWhiteSpace(data.ReadingRouteCode)
            ? "Tuyến mặc định"
            : string.IsNullOrWhiteSpace(data.ReadingRouteName)
                ? data.ReadingRouteCode
                : $"{data.ReadingRouteCode} ({data.ReadingRouteName})";

        return string.IsNullOrWhiteSpace(data.SubstationName)
            ? route
            : $"{route} – {data.SubstationName}";
    }

    private static string SafeDisplay(string? value) =>
        string.IsNullOrWhiteSpace(value) ? "Chưa cập nhật" : value.Trim();

    private static string X(string? value) =>
        SecurityElement.Escape(value ?? string.Empty) ?? string.Empty;

    private static string H(string? value) =>
        SecurityElement.Escape(value ?? string.Empty) ?? string.Empty;
}
