# Prompt Triển khai Đồng bộ Electricity bill ProMax (Giai đoạn 5 – Theo báo cáo `N1.docx`)

> **Trạng thái tài liệu:** Lộ trình 6 pha (`GĐ5.1` → `GĐ5.6`) dưới đây **đã hoàn thành** ở mốc `v5.0.0`, và dự án tiếp tục được nâng cấp lên phiên bản **`v5.0.7`** (xem nhật ký thực tế tại [TIEN-DO.md](TIEN-DO.md)). Phần nội dung dưới đây được giữ làm tài liệu đặc tả tham chiếu gốc.

Bạn nhận workspace `DienChiNhanh` đang chạy ở phiên bản **`v4.2.0`** (đã có sẵn 5 project `.NET 10`: `Core`, `Data`, `Api`, `WebUI`, `Desktop` + `Tests` với `56` bài kiểm thử xanh trên Microsoft SQL Server, chạy song song 2 chế độ `DirectSql`/`ApiServer + SignalR`, kèm Trợ lý AI Insights, OCR ảnh công tơ và Auto-update GitHub Releases).

Đề tài gốc (Nhóm 1 – Lớp D 12.48.02, Trường ĐH Tài chính – Ngân hàng Hà Nội, GVHD Vũ Bá Anh):
*“Tìm hiểu và đặt bài toán: Bài toán tính tiền điện tại một chi nhánh điện. Phân tích, thiết kế và xây dựng phần mềm để thực hiện bài toán đó.”*

Mục tiêu của **Giai đoạn 5** là nâng cấp và đồng bộ mã nguồn `DienChiNhanh` khớp với toàn bộ đặc tả nghiệp vụ, cơ sở dữ liệu, biểu giá, giao diện và bộ kiểm thử trong báo cáo **`N1.docx`** (hệ thống **Electricity bill ProMax**), đồng thời giữ lại các tính năng tăng cường (`AI Insights`, `OCR công tơ`, `SignalR`, `Auto-update`) đang hoạt động tốt.

---

## 1. Quy chuẩn nghiệp vụ & pháp lý bắt buộc
- **Khung pháp lý:** Luật Điện lực 2024 (`61/2024/QH15`), Quyết định `2892/QĐ-BCT` (ngày `31/10/2026`, hiệu lực `01/11/2026`), Quyết định `1279/QĐ-BCT` (`10/05/2025` – biểu giá 6 bậc cũ phục vụ tách kỳ lịch sử), Quyết định `963/QĐ-BCT` (3 khung giờ BT/CĐ/TĐ), Nghị quyết `204/2025/QH15` & Nghị định `174/2025/NĐ-CP` (VAT `8%` trong năm 2026, cấu hình được về `10%`), Nghị định `123/2020/NĐ-CP` & Thông tư `78/2021/TT-BTC` (HĐĐT XML, chữ ký số, mã CQT).
- **Quy trình khép kín 13 bước (`B1`–`B13`):** Cấp điện mới → Ký HĐMBĐ & áp giá/đa mục đích/số hộ → Treo công tơ & chốt CS đầu → Đọc chỉ số (AMR/AMI hoặc App/OCR) → Cảnh báo bất thường `±30%` & Phúc tra → Phê duyệt khóa sổ → Tính tiền 5 bậc / 3 khung giờ → Ký số XML & cấp mã CQT → Gửi thông báo đa kênh → Thanh toán (Quầy / VietQR) → Gạch nợ & đối soát sao kê → Nhắc nợ quá hạn (5/10 ngày) & Lệnh ngừng (`>15` ngày) / tái lập (`<=24h`) → Báo cáo doanh thu, thuế GTGT & tuổi nợ.
- **Phân quyền 6 vai trò người dùng (`E1`–`E6`) & 4 hệ thống ngoài mô phỏng Sandbox (`E7`–`E10`):**
  - `Customer` (`E1`), `MeterReader` (`E2` – NV Ghi chỉ số/Đo đếm), `BillingClerk` (`E3` – NV Kinh doanh), `Cashier` (`E4` – NV Thu ngân/Kế toán), `BranchDirector` (`E5` – Giám đốc Chi nhánh), `Admin` (`E6` – Quản trị viên).
  - Tuân thủ đúng ma trận RBAC Bảng 3.2: NV Kinh doanh quản lý KH/HĐMBĐ/Phúc tra/Tính tiền/Phát hành; NV Ghi chỉ số ghi chỉ số/thay công tơ/cập nhật kết quả phúc tra & cắt điện; Thu ngân thu tiền/đối soát/đề xuất cắt điện; Giám đốc duyệt biểu giá/điều chỉnh HĐĐT/cắt điện/xem KPI & Audit Log; Admin quản trị tài khoản/khai báo biểu giá/Audit Log.

## 2. Biểu giá chuẩn & 5 Ví dụ kiểm chứng (bắt buộc sai số = 0 đồng)
Toàn bộ phép tính dùng `decimal` 128-bit (`DECIMAL(15,0)` / `DECIMAL(12,2)` trong SQL Server) và làm tròn nửa lên `MidpointRounding.AwayFromZero`.

### 2.1. Biểu giá bán lẻ điện sinh hoạt (chưa gồm VAT)
| Bậc | QĐ `2892/QĐ-BCT` (từ `01/11/2026` – 5 bậc) | Đơn giá (đ/kWh) | QĐ `1279/QĐ-BCT` (cũ – 6 bậc) | Đơn giá cũ (đ/kWh) |
|---|---|---:|---|---:|
| Bậc 1 | `0 – 100` kWh | `1.901` | `0 – 50` kWh (`1.984`) & `51 – 100` (`2.050`) | `1.984` / `2.050` |
| Bậc 2 | `101 – 200` kWh | `2.289` | `101 – 200` kWh | `2.380` |
| Bậc 3 | `201 – 400` kWh | `2.894` | `201 – 300` (`2.998`) & `301 – 400` (`3.350`) | `2.998` / `3.350` |
| Bậc 4 | `401 – 700` kWh | `3.456` | `Từ 401` kWh trở lên | `3.460` |
| Bậc 5 | `Từ 701` kWh trở lên | `3.844` | — | — |

### 2.2. Biểu giá ngoài sinh hoạt tham chiếu theo QĐ `2892/QĐ-BCT` (chưa VAT)
- **Sản xuất:** Cao áp `>=220kV` (`1.771 / 1.101 / 3.110`), Cao áp `35–<220kV` (`1.792 / 1.123 / 3.218`), Trung áp `1–35kV` (`1.814 / 1.166 / 3.348`), Hạ áp `<1kV` (`1.966 / 1.274 / 3.586`) theo thứ tự `(BT / TĐ / CĐ)`.
- **Kinh doanh – Lưu trú du lịch:** Trung áp trở lên (`1.814 / 1.166 / 3.348`), Hạ áp (`1.966 / 1.274 / 3.586`).
- **Kinh doanh – Trạm sạc xe điện:** Trung áp trở lên (`2.549 / 1.534 / 3.758`), Hạ áp (`2.700 / 1.620 / 4.212`).
- **Kinh doanh khác (< 1 kV):** `BT = 3.089`, `TĐ = 1.880`, `CĐ = 5.313`.
- **HCSN (< 1 kV, giá phẳng):** Bệnh viện/Trường học `2.030`; Chiếu sáng công cộng/Cơ quan `2.181`.
- **Quy định 3 khung giờ (`QĐ 963/QĐ-BCT`):** BT (`06h00–17h30` & `22h30–24h00` T2–T7; `06h00–24h00` CN), CĐ (`17h30–22h30` T2–T7; CN không có CĐ), TĐ (`00h00–06h00` hằng ngày).

### 2.3. Bộ 5 ví dụ & ca biên kiểm chứng chuẩn (VAT `8%`)
| Mã ca | Đầu vào | Trước thuế (đ) | VAT 8% (đ) | Tổng thanh toán (đ) |
|---|---|---:|---:|---:|
| **VD1 (`TC08`)** | `PE01001289` (Nguyễn Hoàng Nam), kỳ `11/2026` (30 ngày), `12.450 → 12.800` (`350 kWh`), 1 hộ, QĐ `2892` | `853.100` | `68.248` | **`921.348`** |
| **VD2 (`TC09`)** | `PE01001290` (Phạm Thu Hà), 2 hộ dùng chung (`N_hộ = 2`), `480 kWh`, QĐ `2892` | `1.069.520` | `85.562` | **`1.155.082`** |
| **VD3 (`TC14`)** | `PE01001295` (Cửa hàng An Phú), KD khác `<1kV`, `1.800 kWh` (`BT=1000, TĐ=400, CĐ=400`) | `5.966.200` | `477.296` | **`6.443.496`** |
| **VD4 (`TC12`)** | Quay vòng 5 số (`99.850 → 00.120` = `270 kWh`) + Thay CT giữa kỳ (`0 → 180` = `180 kWh`) = `450 kWh` | `1.170.600` | `93.648` | **`1.264.248`** |
| **VD5 (`TC13`)** | Tách kỳ đổi giá `16/10–15/11` (31 ngày), `465 kWh`: 16 ngày QĐ `1279` (`240 kWh = 669.460`) + 15 ngày QĐ `2892` (`225 kWh = 585.300`) | `1.254.760` | `100.381` | **`1.355.141`** |
| **TC10 (Pro-rata)** | Sinh hoạt 1 hộ, kỳ lẻ `15/30` ngày (`tyLe = 0,5`), `210 kWh`, QĐ `2892` | `533.460` | `42.677` | **`576.137`** |
| **TC11 (`0 kWh`)** | Sinh hoạt `4.200 → 4.200` (`0 kWh`) → cảnh báo phúc tra; sau duyệt: `0 đ` | `0` | `0` | **`0`** |

---

## 3. Lộ trình triển khai 6 pha (`GĐ5.1` → `GĐ5.6`)

### `GĐ5.1` – Domain Model & Cơ sở dữ liệu 18 bảng 3NF
- Mở rộng `DienChiNhanh.Core/Entities` và `AppDbContext` bổ sung đủ 18 bảng cốt lõi: `TramBienAp`, `TuyenGhi`, `KhachHang` (CCCD/MST, SĐT, Email, LoaiKH, mã `PE0100xxxx`), `HopDongDien` (SoHoDungChung, CapDienAp, TrangThai), `HopDong_MucDich` (tổng tỷ lệ `= 100%`), `NhomGiaDien`, `CongTo` (`HSN`, `SoChuSoMat`, `IsDoXaAMR`, `HanKiemDinh`, `MaNiemChi`), `LichSuThayCongTo`, `KyHoaDon`, `ChiSoDien` (BT/CĐ/TĐ, `IsQuayVong`, `AnhChupUrl`, `TrangThaiDuyet` `0/1/2`), `PhieuPhucTra`, `PhienBanBieuGia` (`SoQuyetDinh`, `HieuLucTu`, `HieuLucDen`, `ThueSuatVAT`, `IsActive`), `ChiTietBieuGia` (`KhungGio`, `CapDienAp`, `DonGia DECIMAL(12,2)`), `HoaDonDien` (`LoaiHD`, `KyHieu` `1C26TĐL`, `MaCQT`, `HanThanhToan`, `TruyThu`, `ThoaiHoan`, `TrangThai` `0..5`), `ChiTietHoaDon`, `ThanhToan` (`MaThamChieuNH` `UNIQUE` lọc `NOT NULL`), `LenhNgungCapDien`, `NguoiDung` (6 vai trò, `FailedLoginCount`, `LockoutEndUtc`), `NhatKyKiemToan` (`DuLieuCu`/`Moi` JSON, INSERT-only), `ThongBao`, `KhieuNai`.
- Sinh EF Core Migration mới, cập nhật `docs/sql-server-schema.sql`, tạo Stored Procedure `sp_PhatHienBatThuongChiSo` (`±30%` và `SL = 0`) và cập nhật `DatabaseInitializer` seed đủ QĐ `1279/QĐ-BCT`, QĐ `2892/QĐ-BCT`, 6 tài khoản mẫu (`E1`–`E6`) và hồ sơ VD1–VD5 (`PE01001289`, `PE01001290`, `PE01001295`...).

### `GĐ5.2` – Lõi tính tiền `TariffCalculator` / `TariffCalculationService`
- Cài đặt đầy đủ: tính sản lượng quay vòng $10^k$ + `HSN`, gộp đoạn thay công tơ giữa kỳ, tách kỳ đổi giá giữa tháng, nội suy định mức Pro-rata theo số ngày & `SoHoDungChung`, phân bổ đa mục đích `%`, áp giá 5 bậc / 6 bậc / 3 khung giờ (`BT/TĐ/CĐ`) / giá phẳng HCSN, cộng truy thu / trừ thoái hoàn, VAT làm tròn `AwayFromZero`.
- Viết Unit Test kiểm chứng 100% chính xác từng đồng cho `VD1`–`VD5`, `TC10` (`576.137 đ`), `TC11` (`0 đ`) và biểu giá lỗi.

### `GĐ5.3` – Services nghiệp vụ, Bảo mật RBAC & Tích hợp mô phỏng
- Nâng cấp `AuthService` (6 vai trò, lockout 15 phút khi sai 5 lần trả HTTP `423`, mật khẩu `>= 8` ký tự có hoa/thường/số/đặc biệt, Refresh Token) và `AuditService` (lưu JSON `DuLieuCu`/`DuLieuMoi`).
- Hoàn thiện `CustomerMeterService` (đa mục đích tổng `100%`, cảnh báo hết hạn kiểm định `<30` ngày, thay công tơ hỗ trợ quay vòng + niêm chì), `ReadingService` & `InspectionService` (đo xa AMR giả lập, cảnh báo `±30%` / `SL=0` / giảm, `PhieuPhucTra`, chặn tính tiền khi chưa duyệt), `InvoiceService` (tính nháp → ký số XML NĐ 123 & cấp mã CQT giả lập, trạng thái `CHO_CAP_MA` + Retry, điều chỉnh/thay thế HĐĐT), `PaymentService` (VietQR động, Webhook HMAC-SHA256 `401` + Idempotency `409`, đối soát CSV/SFTP), `DebtCutoffService` (nhắc nợ 5/10 ngày, cắt điện `>15` ngày, hủy cắt realtime nếu vừa nộp tiền, tái lập `<=24h`) và `NotificationService` (Zalo OA/SMS/Email log).

### `GĐ5.4` – Chuẩn hóa 18 RESTful API `/api/v1/...` & Cổng khách hàng `/portal`
- Triển khai đầy đủ nhóm route `/api/v1/...` khớp Bảng 4.11 báo cáo (`auth/*`, `customers`, `contracts`, `meters/replace`, `readings/sync-amr`, `readings/batch`, `readings/anomalies`, `readings/{id}/approve`, `tariffs/versions`, `billing/run-draft`, `billing/publish`, `invoices/{id}/pdf`, `invoices/{id}/xml`, `payments/create-qr`, `payments/webhook`, `payments/counter`, `payments/reconcile`, `cutoffs/*`, `reports/dashboard`, `audit-logs`), đồng thời giữ tương thích cho Desktop `BranchApiClient` & `WebBridgeHandler`.
- Nâng cấp `/portal` hỗ trợ tra cứu/đăng nhập khách hàng (`PE0100xxxx`), biểu đồ 6–12 tháng, tải PDF/XML, thanh toán VietQR + nút mô phỏng Webhook, công cụ ước tính 5 bậc, gửi đăng ký cấp điện/khiếu nại.

### `GĐ5.5` – Giao diện WebUI (màu nhận diện EVN) & Mẫu in HĐĐT A4
- Cập nhật `DienChiNhanh.WebUI`: theme mặc định chuẩn EVN (`#0B3D91`, `#D97706`, `#0F766E`, `#B91C1C`), Sidebar phân quyền 6 vai trò, Dashboard 12 tháng + 4 thẻ KPI + cảnh báo ưu tiên, các màn hình Phúc tra `±30%`, Lệnh ngừng/tái lập điện, Đối soát sao kê, Mô phỏng tính thử 5 hồ sơ biểu giá, Báo cáo thuế GTGT & tuổi nợ xuất CSV/Excel & PDF, giữ nguyên Trợ lý AI Insights & OCR công tơ.
- Nâng cấp `InvoiceDocumentBuilder.cs` theo đúng mẫu HĐĐT chuẩn NĐ 123 (Hình 4.9b): Mẫu số/Ký hiệu `1C26TĐL`, Số HĐ 8 chữ số, Mã CQT 32 ký tự, bảng kê chi tiết 5 bậc/3 giá, VAT `8%`, số tiền bằng chữ, khung Chữ ký số hợp lệ và VietQR.

### `GĐ5.6` – Bộ kiểm thử 20 Test Cases (`TC01`–`TC20`) & Đóng gói
- Bổ sung kiểm thử xUnit trên SQL Server thật (`SqlServerTestScope`) phủ toàn bộ `TC01`–`TC20` trong Bảng 5.1 báo cáo `N1.docx`, giữ toàn vẹn bộ test nền tảng.
- Chạy `build-release.ps1`, xuất `artifacts/release/` (`DienChiNhanh.Desktop.exe`, `DienChiNhanh.Api.exe`, `SHA256SUMS.txt`), thêm `docker-compose.yml` (nếu đóng gói API + SQL Server) và cập nhật kết quả thực tế vào `TIEN-DO.md` và `docs/nghiem-thu.md`.
