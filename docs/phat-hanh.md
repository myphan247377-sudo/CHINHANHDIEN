# Hướng dẫn Phát hành, Tự động Cập nhật, Ký số & AI – Electricity bill ProMax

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

*(Lưu ý hiện trạng: phiên bản đang đóng gói hiện tại của mã nguồn là **`v4.2.0`** với `56/56` bài kiểm thử xanh; mục tiêu nâng cấp tiếp theo là **`v5.0.0` – Giai đoạn 5** đồng bộ đầy đủ báo cáo `N1.docx`.)*

---

## 2. Phát hành tự động lên GitHub Releases & Tự cập nhật trong ứng dụng
Quy trình `.github/workflows/ci-release.yml`:
- Trên mỗi lần `push` / `pull_request`: build WebUI, build solution `.NET 10` và chạy kiểm thử đơn vị.
- Khi đẩy một tag dạng `v*` (ví dụ `git tag v5.0.0 && git push origin v5.0.0`):
  1. Đóng gói `DienChiNhanh.Desktop.exe`, `DienChiNhanh.Api.exe` và bộ cài `DienChiNhanh-win-Setup.exe`.
  2. Nếu kho GitHub có các bí mật **Azure Trusted Signing** (`AZURE_TENANT_ID`, `AZURE_CLIENT_ID`, `AZURE_CLIENT_SECRET`, `AZURE_SIGNING_ENDPOINT`, `AZURE_SIGNING_ACCOUNT`, `AZURE_CERT_PROFILE`), tự động ký số các tệp `.exe`.
  3. Tính `SHA256SUMS.txt` và xuất bản lên GitHub Releases.

### Cập nhật 1-Click trong ứng dụng Desktop (`v4.2.0+`)
- Khi khởi động hoặc bấm nút **Cập nhật** trên TitleBar/Sidebar (`Ctrl+K`), ứng dụng gọi GitHub Releases API, hiển thị tiến trình tải theo luồng `.part` (%, MB), xác thực `SHA256SUMS.txt`, tự thay thế `DienChiNhanh.Desktop.exe` tại chỗ và khởi động lại ngay vào phiên bản mới.

---

## 3. Tính năng AI Insights & OCR chỉ số công tơ
1. **Trợ lý AI Insights (`07 / 08 · Trợ lý AI`):**
   - Hoạt động ngay cả khi ngoại tuyến (`Offline SQL`): phân tích câu hỏi tiếng Việt về sản lượng, công nợ, so sánh các kỳ, top tiêu thụ, tra cứu hộ.
   - Hỗ trợ đồng thời **Google Gemini** và **API bên thứ 3 chuẩn OpenAI / Sub2API** (đủ 4 giao thức `Auto`, `OpenAiChat`, `OpenAiResponses`, `AnthropicMessages`, `GeminiNative`), tách hồ sơ Key/Model độc lập tại `%LOCALAPPDATA%\DienChiNhanh\ai-config.json`, có nút **Tải danh sách Model** và **Kiểm tra kết nối**.
2. **Quét ảnh chụp công tơ (`AI/OCR` tại màn hình Ghi điện):**
   - Hỗ trợ **Gemini Vision** / **OpenAI-compatible Vision** hoặc chế độ **Offline Heuristic** trích xuất từ tên ảnh mẫu.
   - Cảnh báo bất thường tự động (định hướng Giai đoạn 5 chuẩn hóa đồng bộ ngưỡng `|Δ%| >= 30%`, `SL = 0`, `CS_moi < CS_cu` và độ tin cậy `< 80%`).

---

## 4. Định hướng phát hành Giai đoạn 5 (`v5.0.0` – Đồng bộ `N1.docx`)
Sau khi hoàn tất 6 pha triển khai trong [PROMPT-TRIEN-KHAI.md](../PROMPT-TRIEN-KHAI.md):
1. Bổ sung kiểm thử đủ `20 Test Cases` (`TC01`–`TC20`) trên SQL Server thật trong `DienChiNhanh.Tests`.
2. Cung cấp thêm `docker-compose.yml` (tùy chọn) để chạy đồng bộ `DienChiNhanh.Api` + Cổng khách hàng `/portal` + `SQL Server` cho môi trường triển khai Web/API.
3. Gắn ngưỡng kiểm tra mặc định cho API `/api/v1` và dịch vụ Sandbox (`AMR`, `TaxGateway`, `VietQR Webhook`, `Zalo/SMS`) hoàn toàn tự động trong bản phát hành không cần tài khoản thật bên ngoài.
