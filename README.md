# Electricity bill ProMax (`DienChiNhanh`) – Hệ thống Quản lý & Tính tiền điện Chi nhánh (`v5.0.12`)

Ứng dụng quản lý và tính tiền điện tại chi nhánh điện lực, xây dựng trên nền tảng **C# / .NET 10 LTS**, **ASP.NET Core Web API + SignalR**, **EF Core 10 (Microsoft SQL Server)**, **React 19 + TypeScript + Tailwind CSS v4** nhúng trong **WPF + Microsoft Edge WebView2** và bộ kiểm thử **xUnit**.

**Đơn vị thực hiện:** Nhóm 1 – Lớp `D 12.48.02` – Viện CNTT, Trường ĐH Tài chính – Ngân hàng Hà Nội (FBU) – Học phần: *Ứng dụng Tin học trong Tài chính – Ngân hàng (`DCT023602`)* – GVHD: **Vũ Bá Anh**.

---

> **v5.0.12 · 19/12/2026** Cổng khách hàng yêu cầu đăng nhập. Thu tiền mặt tại quầy và xác minh giao dịch ngân hàng là hai thao tác riêng. Đọc [cấu hình triển khai](docs/phat-hanh.md) trước khi chạy, nhất là khi chuyển từ bản có nhúng kết nối SQL.

## 1. Tổng hợp năng lực & hiện trạng đang chạy (`v5.0.12`)

Hệ thống đã hoàn tất đồng bộ Giai đoạn 5 (`v5.0.0`) theo báo cáo **`N1.docx`** và nâng cấp liên tiếp qua các bản **`v5.0.1` → `v5.0.12`**:

| Hạng mục | Hiện trạng đang chạy trong mã nguồn (`v5.0.12`) |
|---|---|
| **CSDL SQL Server** | **21 thực thể chuẩn 3NF** (`Substations`, `ReadingRoutes`, `TariffGroups`, `Customers`, `ElectricityContracts`, `ContractPurposes`, `Meters`, `MeterReplacements`, `BillingPeriods`, `MeterReadings`, `InspectionTickets`, `TariffVersions`, `TariffTiers`, `Invoices`, `InvoiceLines`, `Payments`, `CutoffOrders`, `NotificationLogs`, `CustomerRequests`, `AppUsers`, `AuditLogs`), ràng buộc toàn vẹn (`UX_HoaDon_Goc`, `UX_HoaDon_Reading_Goc`, `UX_ThanhToan_Ref`, `CK_HoaDon_TongTien`, `IX_HoaDon_CongNo`) + Stored Procedure `sp_PhatHienBatThuongChiSo` |
| **Biểu giá & Thuế** | **QĐ `2892/QĐ-BCT`** (Sinh hoạt **5 bậc** + Sản xuất/Kinh doanh theo cấp điện áp & khung giờ + HCSN giá phẳng), **QĐ `1279/QĐ-BCT`** (6 bậc cũ phục vụ tách kỳ), **QĐ `963/QĐ-BCT`** (3 khung giờ BT/TĐ/CĐ), **VAT `8%`** (cấu hình động theo phiên bản) |
| **Nghiệp vụ tính tiền** | Hàm thuần `TariffCalculator` (`decimal` 128-bit, `MidpointRounding.AwayFromZero`) đáp ứng đủ **5 tình huống đặc biệt**: quay vòng $10^k$ + `HSN`, thay công tơ giữa kỳ (`CarryoverKwh`), đa hộ dùng chung $N_{\text{hộ}}$, Pro-rata & tách kỳ đổi giá, đa mục đích (tổng `= 100%`), truy thu/thoái hoàn |
| **Phân quyền RBAC & Cô lập** | **6 vai trò** (`E1`–`E6`: `Customer`, `MeterReader`, `BillingClerk`, `Cashier`, `BranchDirector`, `Admin`), khóa tạm 15 phút sau 5 lần sai (`HTTP 423`), JWT + Refresh Token, tài khoản `Customer` gắn 1-1 với hộ đang cấp điện & cô lập dữ liệu cá nhân (`onlyCustomerId`), chỉ `Admin` mới xem/sửa cấu hình SQL Server và xem/đổi mật khẩu tài khoản (`PasswordProtector` AES-GCM) |
| **Luồng & Tích hợp (`v5.0.12`)** | API chuẩn `/api/...` & `/api/v1/...`, SignalR `/hubs/branch`, `RowVersion` (`HTTP 409`), OCR ảnh công tơ (`MeterOcrService`), cảnh báo `±30%` + Phúc tra chặn tính tiền, HĐĐT NĐ 123 + XML + `MaCQT` (`CHO_CAP_MA` + Retry), Cổng khách hàng `/portal`, **VietQR động TPBank (`10007032005`)** + **tự động xác thực giao dịch qua SePay API polling / Webhook** + hủy lệnh cắt đang chờ và lập lệnh tái cấp sau khi hết nợ, địa chỉ chi nhánh thống nhất **`FBU Hà Nội-31-DVH`**, hotline hỗ trợ khách hàng `0346 902 527`, giới hạn SĐT tối đa 10 chữ số, **xem & xuất Hợp đồng đã ký (`.docx`/`.doc`/`.pdf` & Hợp đồng điện tử `.html`/`.xml`)** cả khi đăng ký mới và tại Mục 5, **Admin xóa tài khoản dưới quyền**, **pop-up thanh toán thành công cho Khách hàng (chỉ tắt khi ấn `OK`) + lịch sử các đơn đã thanh toán & xuất Giấy xác nhận thanh toán PDF**, **Auto-update 1-Click** từ `myphan247377-sudo/CHINHANHDIEN` (đã loại bỏ chức năng Trợ lý AI Insights từ `v5.0.5` và phần điền nhanh tài khoản mẫu ở màn hình đăng nhập từ `v5.0.8`) |
| **Kiểm thử xUnit** | **`126/126` tests** xanh trên SQL Server thật (bao gồm bộ `20 Test Cases` `TC01`–`TC20`, 5 ví dụ kiểm chứng `VD1`–`VD5`, kiểm thử RBAC, RowVersion, xóa cascade, SePay, OCR, quản lý/xóa tài khoản Admin, giới hạn SĐT 10 số, xuất Hợp đồng DOCX/DOC/HTML/XML, lịch sử thanh toán & Giấy xác nhận thanh toán PDF + 4 test hồi quy sửa lỗi logic) |

---

## 2. Cấu trúc solution hiện tại

- `src/DienChiNhanh.Core`: 21 thực thể nghiệp vụ 3NF, `PasswordHasher`, `PasswordProtector` (AES-256-GCM), `HmacHelper`, `TariffCalculator`, `VietnameseNumberWords`, `PeriodHelper`, `CurrencyFormatter`, `ContractDocumentData` & `ContractDocumentGenerator` (DOCX/DOC/HTML/XML), `PaymentReceiptGenerator` (Giấy xác nhận thanh toán A4). Độc lập hoàn toàn với EF Core, ASP.NET Core và WPF.
- `src/DienChiNhanh.Data`: `AppDbContext`, `DynamicAppDbContextFactory`, `DatabaseConfig` (mặc định .\SQLEXPRESS), `SePayConfig`, 5 EF Core Migrations + `sp_PhatHienBatThuongChiSo`, `DatabaseInitializer` (seed `1279/QĐ-BCT`, `2892/QĐ-BCT`, 6 tài khoản `E1`–`E6` và bộ hồ sơ mẫu `PE01001289`..`PE01001296`), `RowVersionHelper`, `UpdateVersionHelper`, `GeminiApiHelper` và **17 service nghiệp vụ** (`AuditService`, `AuthService`, `ContractService`, `CustomerMeterService`, `CustomerPortalService`, `DashboardService`, `DebtCutoffService`, `EInvoiceService`, `InspectionService`, `InvoiceService`, `MeterOcrService`, `PaymentService`, `ReadingService`, `ReportService`, `SePayVerificationService`, `TariffService`, `VietQrPaymentService`).
- `src/DienChiNhanh.Api`: Máy chủ **ASP.NET Core Web API (`net10.0`, `v5.0.12`)** – JWT Bearer + Refresh Token, RBAC 6 vai trò, lockout `423`, SignalR (`/hubs/branch`), `HTTP 409` qua `RowVersion`, OCR công tơ (`/api/ai/ocr-meter`), quản lý/đổi mật khẩu & xóa tài khoản `AdminOnly` (`/api/users/*`), lịch sử đã thanh toán & phiếu xác nhận thanh toán (`/api/invoices/paid-history`, `/api/v1/payments/{id}/receipt-html`), trọn bộ `/api/v1/...` và cổng web `/portal` (kèm địa chỉ `FBU Hà Nội-31-DVH` & hotline `0346 902 527`).
- `src/DienChiNhanh.WebUI`: Giao diện **React 19 + TypeScript + Tailwind CSS v4**, đóng gói đơn tệp `index.html` nhúng vào `.exe`, chạy song song `DirectSql` / `ApiServer + SignalR`, gồm 8 màn hình chính (`DashboardView`, `CustomersView`, `ReadingsView`, `TariffsView`, `InvoicesView` có pop-up thanh toán thành công/lịch sử/PDF, `Stage5OperationsView` có xem & xuất hợp đồng đã ký, `ReportsView`, `AdminView` có tab cấu hình SePay, xem/đổi mật khẩu & xóa tài khoản dưới quyền).
- `src/DienChiNhanh.Desktop`: Ứng dụng **WPF + WebView2 (`net10.0-windows`, `v5.0.12`)**, tích hợp cấu hình SQL Server (Admin-only), tự động cập nhật 1-click kèm `SHA256SUMS.txt`, xuất PDF trực tiếp (`ContractPdfExporter` cho Hợp đồng & Giấy xác nhận thanh toán) và xem trước bản in A4 chuẩn NĐ 123 (`InvoicePrintPreviewWindow`, `ContractPrintPreviewWindow`).
- `tests/DienChiNhanh.Tests`: 126 bài kiểm thử xUnit chạy trên **Microsoft SQL Server** thật (`SqlServerTestScope`).

---

## 3. Tài liệu & Hướng dẫn dự án

- [PROMPT-TRIEN-KHAI.md](PROMPT-TRIEN-KHAI.md): Đặc tả lộ trình đồng bộ 6 pha (`GĐ5.1` → `GĐ5.6`) theo báo cáo `N1.docx` (đã hoàn thành).
- [docs/phan-tich.md](docs/phan-tich.md): Đặc tả phân tích (13 bước nghiệp vụ, 10 tác nhân, RBAC 6 vai trò, 18 FR, 8 NFR, 8 đặc tả UC trọng tâm, bảng giá QĐ 2892/1279/963 & 5 ví dụ kiểm chứng).
- [docs/thiet-ke.md](docs/thiet-ke.md): Kiến trúc `.NET 10`, ERD 21 thực thể 3NF, Sequence Diagram `UC14` & `UC04`, 18 API `/api/v1`, thuật toán & UI/UX chuẩn EVN.
- [docs/demo.md](docs/demo.md): Kịch bản demo bảo vệ, dàn ý 10 slide và bảng phân công chính thức 06 thành viên Nhóm 1.
- [docs/nghiem-thu.md](docs/nghiem-thu.md): Kết quả nghiệm thu `v5.0.12` trên SQL Server thật và ma trận truy vết `FR-01`–`FR-18` + `TC01`–`TC20`.
- [docs/phat-hanh.md](docs/phat-hanh.md): Hướng dẫn đóng gói phát hành, GitHub Releases CI/CD, OCR công tơ & cấu hình SePay.
- [TIEN-DO.md](TIEN-DO.md): Nhật ký tiến độ triển khai thực tế qua từng mốc/giai đoạn từ `M0` đến `v5.0.12`.

---

## 4. Lệnh chạy, kiểm thử và đóng gói (`v5.0.12`)

```powershell
# Khôi phục, build và chạy bộ kiểm thử (126 tests trên SQL Server thật)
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

- Ứng dụng nạp cấu hình kết nối theo thứ tự: biến môi trường `DIENCHINHANH_CONNECTION_STRING` → `%LOCALAPPDATA%\DienChiNhanh\db-config.json` → `appsettings.json` → Windows Authentication trên `.\SQLEXPRESS`, CSDL `DienChiNhanh`. Nếu máy phát triển chạy SQL Server instance riêng (VD: `.\SQLEXPRESS`), đặt `$env:DIENCHINHANH_TEST_SERVER=".\SQLEXPRESS"` trước khi chạy `dotnet test`.
- Tài khoản mẫu mặc định khi khởi tạo CSDL: `admin`/`admin123` (`Admin`), `giamdoc`/`123456` (`BranchDirector`), `nvkd01`/`123456` (`BillingClerk`), `ghidien`/`123456` (`MeterReader`), `thungan`/`123456` (`Cashier`), `khachhang`/`123456` (`Customer` gắn 1-1 với `PE01001289`).

---

## 5. Bộ ví dụ kiểm chứng chuẩn theo `N1.docx` (Đã seed & kiểm chứng ở `v5.0.12`)

Hệ thống khởi tạo sẵn dữ liệu biểu giá **QĐ `1279/QĐ-BCT`**, **QĐ `2892/QĐ-BCT`** (VAT `8%`) và bộ hồ sơ mẫu `PE01001289`, `PE01001290`, `PE01001295`, `PE01001296` khớp tuyệt đối 5 ví dụ kiểm chứng:

| Mã ví dụ | Hồ sơ / Kịch bản | Trước thuế (đ) | VAT 8% (đ) | Tổng thanh toán (đ) |
|---|---|---:|---:|---:|
| **VD1 (`TC08`)** | `PE01001289` (Nguyễn Hoàng Nam), T11/2026, `350 kWh` (1 hộ, QĐ 2892) | `853.100` | `68.248` | **`921.348`** |
| **VD2 (`TC09`)** | `PE01001290` (Phạm Thu Hà), 2 hộ dùng chung, `480 kWh` | `1.069.520` | `85.562` | **`1.155.082`** |
| **VD3 (`TC14`)** | `PE01001295` (Cửa hàng An Phú), KD khác `<1kV` (`BT=1000, TĐ=400, CĐ=400`) | `5.966.200` | `477.296` | **`6.443.496`** |
| **VD4 (`TC12`)** | Quay vòng 5 số (`99.850→00.120`) + Thay CT giữa kỳ (`0→180`) = `450 kWh` | `1.170.600` | `93.648` | **`1.264.248`** |
| **VD5 (`TC13`)** | Tách kỳ đổi giá `16/10–15/11` (`240 kWh` QĐ 1279 + `225 kWh` QĐ 2892) | `1.254.760` | `100.381` | **`1.355.141`** |
