# Hướng dẫn Phát hành, Tự động Cập nhật, Ký số, OCR & SePay – Electricity bill ProMax

## 1. Cấu trúc gói phát hành (`artifacts/release/`)
Chạy script tại thư mục gốc bằng PowerShell:

```powershell
powershell -ExecutionPolicy Bypass -File .\build-release.ps1
```

Lệnh này biên dịch `DienChiNhanh.WebUI`, chạy bộ kiểm thử xUnit trên Microsoft SQL Server thật, và xuất bản vào `artifacts/release/`:
- `DienChiNhanh.Desktop.exe`: Ứng dụng Desktop độc lập (`win-x64` self-contained, WPF + WebView2, hỗ trợ `DirectSql` & `ApiServer`).
- `DienChiNhanh.Api.exe`: Máy chủ ASP.NET Core Web API + SignalR + Cổng tra cứu khách hàng (`/portal`).
- `DienChiNhanh-win-Setup.exe`: Bộ cài đặt Windows qua Velopack (tự tạo khi máy có `vpk` hoặc trên GitHub Actions).
- `SHA256SUMS.txt`: Bảng băm SHA-256 kiểm tra toàn vẹn tệp tải về.

### Cấu hình v5.0.12 từ ngày 19/12/2026

- Dùng hai tệp trong `artifacts/release` và kiểm tra SHA-256 với `SHA256SUMS.txt`. Cấu hình cục bộ và mật khẩu SQL được giữ riêng. Nếu máy chỉ dựa vào chuỗi kết nối nhúng trong bản cũ, đặt `DIENCHINHANH_CONNECTION_STRING` cho tiến trình Desktop và API trước khi chạy. Ứng dụng cũng hỗ trợ `%LOCALAPPDATA%\DienChiNhanh\db-config.json`. Mặc định dùng Windows Authentication với `.\SQLEXPRESS` và CSDL `DienChiNhanh`. Khi khởi động ứng dụng có thể chạy migration và khởi tạo dữ liệu mẫu.
- API lắng nghe tại `http://localhost:5088`. Khi triển khai qua mạng, đặt địa chỉ bằng `--urls` và cấu hình HTTPS. Thay mật khẩu các tài khoản mẫu và xoay vòng thông tin đăng nhập từng được nhúng trong các bản phát hành trước.
- Mỗi tài khoản có một phiên hiện hành. Đăng nhập mới hoặc làm mới token sẽ thay phiên cũ. Đặt khóa riêng `Jwt__SigningKey` từ 32 ký tự ngẫu nhiên trở lên để giữ khóa ký ổn định. Khi thiếu khóa hợp lệ, API sinh khóa tạm cho tiến trình.
- Đăng nhập bằng tài khoản khách hàng tại `/portal`. Tài khoản chỉ tra cứu được hồ sơ và chứng từ đã phát hành của hộ liên kết. SignalR chỉ phục vụ nhân viên. Việc tạo QR và nhấn kiểm tra giao dịch không tự xác nhận đã trả tiền.
- Thu tại quầy chỉ dùng tiền mặt. Với SePay, đặt `SEPAY_ACCOUNT_NUMBER`, `SEPAY_API_TOKEN` cho truy vấn giao dịch và `SEPAY_WEBHOOK_API_KEY` riêng nếu nhận webhook. Đối chiếu tài khoản, tiền vào, số tiền chính xác, mã hóa đơn và ID giao dịch. Khoản lệch cần đối soát. Webhook HMAC riêng tại `/api/v1/payments/webhook` chỉ hoạt động khi đặt `Payment__WebhookSecret` cho máy chủ và bên gửi.
- Hóa đơn đang chờ mã thuế chưa được thu. Khi sửa chỉ số cần chạy lại tính nháp. Hóa đơn chưa thu được điều chỉnh trên toàn số dư. Thay thế hóa đơn đã thu phải giữ nguyên tổng tiền. Khoản tăng sau khi thu được lập riêng, còn hoàn tiền đã thu cần xử lý riêng ngoài luồng này.
- Hóa đơn phải quá hạn trên 15 ngày mới được đề xuất ngừng cấp điện. Sau phê duyệt cần chờ đủ 24 giờ và nhập mã niêm. Hệ thống chỉ tạo lệnh tái cấp khi hết nợ trên hợp đồng. Kỹ thuật viên thực thi lệnh để chuyển hợp đồng về hoạt động.

---

## 2. Phát hành tự động lên GitHub Releases & Tự cập nhật trong ứng dụng
Kho lưu trữ GitHub chính thức: `https://github.com/myphan247377-sudo/CHINHANHDIEN`.

Quy trình `.github/workflows/ci-release.yml`:
- Trên mỗi lần `push` / `pull_request` tới `main`/`master`: build WebUI, build solution `.NET 10` và chạy kiểm thử đơn vị.
- Khi đẩy một tag dạng `v*` (ví dụ `git tag v5.0.13 && git push origin v5.0.13`):
  1. Đóng gói `DienChiNhanh.Desktop.exe` và `DienChiNhanh.Api.exe`. Bộ cài đặt Velopack là tùy chọn.
  2. Kiểm tra cấu hình ký số. Workflow hiện tại chưa thực hiện ký số các tệp thực thi.
  3. Tính `SHA256SUMS.txt` và xuất bản lên GitHub Releases.

### Cập nhật 1-Click trong ứng dụng Desktop (`v5.0.1+`)
- Khi khởi động hoặc bấm nút **Cập nhật** trên TitleBar/Sidebar (`Ctrl+K`), ứng dụng gọi GitHub Releases API của `myphan247377-sudo/CHINHANHDIEN`, hiển thị tiến trình tải theo luồng `.part` (%, MB), xác thực `SHA256SUMS.txt`, tự thay thế `DienChiNhanh.Desktop.exe` tại chỗ và khởi động lại ngay vào phiên bản mới.

---

## 3. Quét ảnh công tơ (`OCR`) & Cấu hình SePay tự động xác thực thanh toán (`v5.0.13`)

*(Lưu ý: Tính năng Trợ lý AI Insights đã được gỡ bỏ khỏi giao diện và API từ `v5.0.5`; hệ thống giữ nguyên tính năng **Quét ảnh công tơ OCR** tại màn hình Ghi điện.)*

1. **Quét ảnh chụp công tơ (`MeterOcrService` tại `Ghi điện`):**
   - Hỗ trợ **Gemini Vision** / **OpenAI-compatible Vision** (qua cấu hình AI cục bộ nếu người dùng thiết lập) hoặc chế độ **Offline Heuristic** trích xuất từ tên ảnh mẫu (VD: `KH001_1375.png`).
   - Cảnh báo bất thường tự động khi `|Δ%| >= 30%`, `SL = 0`, `CS_moi < CS_cu`, tăng đột biến `> 2,5x` hoặc độ tin cậy `< 80%`.
2. **Tích hợp SePay xác thực giao dịch ngân hàng TPBank (`10007032005`):**
   - **Cấu hình cục bộ bảo mật (không track Git):** lưu tại `%LOCALAPPDATA%\DienChiNhanh\sepay-config.json`, hoặc mục `"SePay"` trong `appsettings.Local.json`, hoặc biến môi trường (`SEPAY_API_TOKEN`, `SEPAY_WEBHOOK_API_KEY`, `SEPAY_ACCOUNT_NUMBER`, `SEPAY_BANK_ID`, `SEPAY_BANK_NAME`, `SEPAY_ACCOUNT_HOLDER_NAME`).
   - **Admin cấu hình trên giao diện:** đăng nhập tài khoản `Admin` → tab `07 · Tài khoản & Nhật ký` → mục **Cấu hình SePay** để nhập API Token, Webhook API Key, kiểm tra kết nối tài khoản ngân hàng.
   - **Hai cơ chế đối soát gạch nợ tự động (`SePayVerificationService`):**
     - *Polling:* Khách hàng/Thu ngân mở modal VietQR trong `Hóa đơn & thu tiền`, hệ thống tự động kiểm tra giao dịch mỗi 5 giây hoặc khi bấm **Kiểm tra giao dịch ngay** (`POST /api/v1/payments/verify-sepay`).
     - *Webhook:* SePay gửi biến động số dư tới `POST /api/v1/payments/sepay-webhook` kèm header `Authorization: Apikey <key>`. Hệ thống tự chuẩn hóa nội dung chuyển khoản, đối chiếu đúng số tiền, gạch nợ idempotent (`SEPAY-...`), hủy lệnh cắt điện chờ xử lý và tự phát lệnh tái lập cấp điện nếu hợp đồng đang tạm ngừng và đã hết nợ.

---

## 4. Trạng thái hoàn thiện Giai đoạn 5 (`v5.0.0` → `v5.0.13`)
1. Đã hoàn tất toàn bộ 6 pha (`GĐ5.1` → `GĐ5.6`) và phủ đủ `20 Test Cases` (`TC01`–`TC20`) + 5 ví dụ kiểm chứng trên SQL Server thật.
2. Đã nâng cấp xuyên suốt `v5.0.1`–`v5.0.13`: hỗ trợ cấu hình DB cục bộ, xóa vĩnh viễn cascade khách hàng, gắn kết 1-1 tài khoản `Customer` & cô lập dữ liệu, thanh toán VietQR TPBank + xác thực tự động SePay API/Webhook, pop-up thanh toán thành công (đóng bằng `OK`) + lịch sử đã thanh toán & xuất Giấy xác nhận thanh toán PDF, khóa cấu hình kết nối SQL chỉ dành riêng cho `Admin`, bỏ điền nhanh tài khoản mẫu ở LoginView, đồng bộ địa chỉ chi nhánh `FBU Hà Nội-31-DVH`, thêm hotline hỗ trợ `0346 902 527`, cho phép `Admin` xem/đổi mật khẩu & xóa tài khoản dưới quyền, giới hạn SĐT tối đa 10 chữ số, và xem & xuất Hợp đồng mua bán điện đã ký (DOCX/DOC/PDF/Điện tử).
3. Đã hoàn thiện API `/api/v1`, Cổng khách hàng `/portal` và các dịch vụ Sandbox (`AMR`, `TaxGateway`, `NotificationLog`) hoạt động độc lập trong bản phát hành.
