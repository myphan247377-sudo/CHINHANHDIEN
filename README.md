# Electricity bill ProMax (`DienChiNhanh`) – Hệ thống Quản lý & Tính tiền điện Chi nhánh

Ứng dụng quản lý và tính tiền điện tại chi nhánh điện lực, xây dựng trên nền tảng **C# / .NET 10 LTS**, **ASP.NET Core Web API + SignalR**, **EF Core 10 (Microsoft SQL Server)**, **React 19 + TypeScript + Tailwind CSS v4** nhúng trong **WPF + Microsoft Edge WebView2** và bộ kiểm thử **xUnit**.

**Đơn vị thực hiện:** Nhóm 1 – Lớp `D 12.48.02` – Viện CNTT, Trường ĐH Tài chính – Ngân hàng Hà Nội (FBU) – Học phần: *Ứng dụng Tin học trong Tài chính – Ngân hàng (`DCT023602`)* – GVHD: **Vũ Bá Anh**.

---

## 1. Hiện trạng mã nguồn đang chạy (`v4.2.0`) vs Mục tiêu Giai đoạn 5 (`N1.docx`)

Dự án đang trong quá trình đồng bộ từ phiên bản chạy ổn định **`v4.2.0`** sang chuẩn đầy đủ của báo cáo **`N1.docx`**. Bảng dưới đây phân tách minh bạch giữa phần **đã chạy trong mã nguồn hiện tại** và **mục tiêu nâng cấp Giai đoạn 5**:

| Hạng mục | Hiện trạng mã nguồn đang chạy (`v4.2.0`) | Mục tiêu đồng bộ Giai đoạn 5 (theo `N1.docx`) |
|---|---|---|
| **CSDL SQL Server** | **12 bảng** (`Customers`, `Meters`, `BillingPeriods`, `MeterReadings`, `TariffVersions`, `TariffTiers`, `Invoices`, `InvoiceLines`, `Payments`, `AppUsers`, `AuditLogs`, `MeterReplacements`) | **18+ bảng chuẩn 3NF** (bổ sung `TramBienAp`, `TuyenGhi`, `HopDongDien`, `HopDong_MucDich`, `NhomGiaDien`, `PhieuPhucTra`, `LenhNgungCapDien`, `ThongBao`, `KhieuNai`) + Stored Procedure `sp_PhatHienBatThuongChiSo` |
| **Biểu giá & Thuế** | Biểu giá minh họa 3 bậc (`2.000/2.500/3.000 đ/kWh`), VAT `10%`, tách nhóm Sinh hoạt/Kinh doanh | **QĐ `2892/QĐ-BCT`** (Sinh hoạt **5 bậc** + ngoài SH theo cấp điện áp), **QĐ `1279/QĐ-BCT`** (6 bậc cũ tách kỳ), **QĐ `963/QĐ-BCT`** (3 khung giờ BT/TĐ/CĐ), **VAT `8%`** |
| **Nghiệp vụ tính tiền** | Bậc thang chuẩn + cộng dồn đổi công tơ giữa kỳ (`CarryoverKwh`) | Đủ **5 tình huống đặc biệt**: quay vòng $10^k$ + `HSN`, thay CT giữa kỳ, đa hộ $N_{\text{hộ}}$, Pro-rata & tách kỳ đổi giá, đa mục đích `= 100%`, truy thu/thoái hoàn |
| **Phân quyền RBAC** | **4 vai trò** (`Admin`, `MeterReader`, `BillingClerk`, `Cashier`) | **6 vai trò** (`E1`–`E6`: thêm `BranchDirector`, `Customer`), khóa sai MK 5 lần (`HTTP 423`), Refresh Token |
| **Luồng & Tích hợp** | API `/api/...`, SignalR, Portal `/portal` cơ bản, **AI Insights**, **OCR ảnh công tơ**, **Auto-update GitHub Releases** | API chuẩn `/api/v1/...` (18 endpoint), cảnh báo `±30%` + Phúc tra chặn tính tiền, HĐĐT XML NĐ 123 + `MaCQT` (`CHO_CAP_MA` + Retry), VietQR Webhook `HMAC-SHA256` (`409` Idempotency), nhắc nợ 5/10/15 ngày & lệnh cắt/tái lập, giữ nguyên AI/OCR/SignalR/Auto-update |
| **Kiểm thử xUnit** | **`56/56` tests** xanh trên SQL Server thật | Bổ sung bộ **`20 Test Cases` (`TC01`–`TC20`)** & **5 ví dụ kiểm chứng** (`PE01001289` = `921.348 đ`...) |

---

## 2. Cấu trúc solution hiện tại

- `src/DienChiNhanh.Core`: Thực thể nghiệp vụ, `PasswordHasher`, `TariffCalculator` (hàm thuần dùng `decimal` và `MidpointRounding.AwayFromZero`), `PeriodHelper`, `CurrencyFormatter`. Độc lập hoàn toàn với EF Core và WPF.
- `src/DienChiNhanh.Data`: `AppDbContext`, `DynamicAppDbContextFactory`, `DatabaseConfig`, EF Core Migrations, `DatabaseInitializer`, `RowVersionHelper`, `UpdateVersionHelper` và 11 service (`CustomerMeterService`, `ReadingService`, `TariffService`, `InvoiceService`, `PaymentService`, `ReportService`, `DashboardService`, `AuthService`, `AuditService`, `AiAssistantService`, `MeterOcrService`).
- `src/DienChiNhanh.Api`: Máy chủ **ASP.NET Core Web API (`net10.0`)** – JWT Bearer, RBAC, SignalR (`/hubs/branch`), `HTTP 409` qua `RowVersion`, AI Insights & OCR (`/api/ai/ask`, `/api/ai/ocr-meter`), API tra cứu công khai `/api/public/lookup` và cổng web `/portal`.
- `src/DienChiNhanh.WebUI`: Giao diện **React 19 + TypeScript + Tailwind CSS v4**, đóng gói đơn tệp `index.html` nhúng vào `.exe`, chạy song song `DirectSql` / `ApiServer + SignalR`.
- `src/DienChiNhanh.Desktop`: Ứng dụng **WPF + WebView2 (`net10.0-windows`, `v4.2.0`)**, tích hợp cấu hình SQL Server, cấu hình AI cục bộ, tự động cập nhật 1-click kèm `SHA256SUMS.txt` và xem trước bản in A4 (`InvoicePrintPreviewWindow`).
- `tests/DienChiNhanh.Tests`: 56 bài kiểm thử xUnit chạy trên **Microsoft SQL Server** thật.

---

## 3. Tài liệu & Hướng dẫn dự án

- [PROMPT-TRIEN-KHAI.md](PROMPT-TRIEN-KHAI.md): Lộ trình nâng cấp 6 pha (`GĐ5.1` → `GĐ5.6`) đồng bộ mã nguồn với báo cáo `N1.docx`.
- [docs/phan-tich.md](docs/phan-tich.md): Đặc tả phân tích (13 bước nghiệp vụ, 10 tác nhân, RBAC 6 vai trò, 18 FR, 8 NFR, 8 đặc tả UC trọng tâm, bảng giá QĐ 2892/1279/963 & 5 ví dụ kiểm chứng).
- [docs/thiet-ke.md](docs/thiet-ke.md): Kiến trúc `.NET 10`, ERD 18 bảng 3NF, Sequence Diagram `UC14` & `UC04`, 18 API `/api/v1`, thuật toán & UI/UX chuẩn EVN.
- [docs/demo.md](docs/demo.md): Kịch bản demo bảo vệ, dàn ý 10 slide và bảng phân công chính thức 06 thành viên Nhóm 1.
- [docs/nghiem-thu.md](docs/nghiem-thu.md): Hiện trạng `56/56` tests trên `v4.2.0` và ma trận truy vết `FR-01`–`FR-18` + `TC01`–`TC20` cho GĐ5.
- [docs/phat-hanh.md](docs/phat-hanh.md): Hướng dẫn đóng gói phát hành, GitHub Releases CI/CD, AI Insights & OCR.
- [TIEN-DO.md](TIEN-DO.md): Nhật ký tiến độ triển khai thực tế qua từng mốc/giai đoạn.

---

## 4. Lệnh chạy, kiểm thử và đóng gói (`v4.2.0` hiện tại)

```powershell
# Khôi phục, build và chạy bộ kiểm thử (56 tests trên SQL Server thật)
dotnet restore DienChiNhanh.sln
dotnet build DienChiNhanh.sln -c Release
dotnet test DienChiNhanh.sln -c Release --no-build --verbosity normal

# Chạy Desktop hoặc Web API từ mã nguồn
dotnet run --project src/DienChiNhanh.Desktop
dotnet run --project src/DienChiNhanh.Api

# Đóng gói Desktop, API hoặc trọn bộ phát hành (artifacts/release/ + SHA256SUMS.txt)
powershell -ExecutionPolicy Bypass -File .\build-exe.ps1
powershell -ExecutionPolicy Bypass -File .\build-api.ps1
powershell -ExecutionPolicy Bypass -File .\build-release.ps1
```

- Mặc định ứng dụng kết nối SQL Server `Server=.;Database=DienChiNhanh;Trusted_Connection=True;TrustServerCertificate=True;` (có thể đổi trực tiếp trong nút **Cấu hình kết nối** hoặc qua biến môi trường `DIENCHINHANH_CONNECTION_STRING`). Nếu máy dùng SQL Server instance khác (VD: `.\SQLEXPRESS`), đặt `$env:DIENCHINHANH_TEST_SERVER=".\SQLEXPRESS"` trước khi chạy `dotnet test`.

---

## 5. Bộ ví dụ kiểm chứng chuẩn theo `N1.docx` (Mục tiêu Giai đoạn 5)

*(Lưu ý: Hiện tại bản `v4.2.0` đang seed dữ liệu demo cũ `KH001` – `125 kWh = 330.000 đ`; khi hoàn tất `GĐ5.1`–`GĐ5.2`, hệ thống sẽ chuyển sang bộ dữ liệu kiểm chứng chuẩn QĐ `2892/QĐ-BCT` với VAT `8%` dưới đây.)*

| Mã ví dụ | Hồ sơ / Kịch bản | Trước thuế (đ) | VAT 8% (đ) | Tổng thanh toán (đ) |
|---|---|---:|---:|---:|
| **VD1 (`TC08`)** | `PE01001289` (Nguyễn Hoàng Nam), T11/2026, `350 kWh` (1 hộ, QĐ 2892) | `853.100` | `68.248` | **`921.348`** |
| **VD2 (`TC09`)** | `PE01001290` (Phạm Thu Hà), 2 hộ dùng chung, `480 kWh` | `1.069.520` | `85.562` | **`1.155.082`** |
| **VD3 (`TC14`)** | `PE01001295` (Cửa hàng An Phú), KD khác `<1kV` (`BT=1000, TĐ=400, CĐ=400`) | `5.966.200` | `477.296` | **`6.443.496`** |
| **VD4 (`TC12`)** | Quay vòng 5 số (`99.850→00.120`) + Thay CT giữa kỳ (`0→180`) = `450 kWh` | `1.170.600` | `93.648` | **`1.264.248`** |
| **VD5 (`TC13`)** | Tách kỳ đổi giá `16/10–15/11` (`240 kWh` QĐ 1279 + `225 kWh` QĐ 2892) | `1.254.760` | `100.381` | **`1.355.141`** |
