---
name: verify-demo
description: Kiểm thử xUnit trên SQL Server thật theo 20 Test Cases của N1.docx, nghiệm thu bản Windows và chuẩn bị demo bảo vệ.
---

Kiểm thử và nghiệm thu hệ thống **Electricity bill ProMax** (`DienChiNhanh`) bám sát Bộ tiêu chí Chương 5 trong báo cáo `N1.docx`:

1. **Kiểm thử tự động trên SQL Server thật (`SqlServerTestScope`):**
   - Chạy unit test & integration test trên CSDL tạm `DienChiNhanh_Test_*` và dọn sạch sau mỗi test.
   - Đối chiếu chính xác đến từng đồng cả **5 ví dụ Bảng 1.8** (`921.348 đ`, `1.155.082 đ`, `6.443.496 đ`, `1.264.248 đ`, `1.355.141 đ`), ca Pro-rata `15/30` (`576.137 đ`) và ca `0 kWh`.
   - Phủ đủ **20 Test Cases (`TC01`–`TC20`)**: khóa tài khoản 15 phút sau 5 lần sai (`HTTP 423`), chặn RBAC chéo (`HTTP 403`), chặn đa mục đích `≠ 100%`, đồng bộ lô chỉ số không trùng, chặn chỉ số giảm không quay vòng, cảnh báo `±30%` chặn tính tiền trước phúc tra, TaxGateway timeout lưu `CHO_CAP_MA` + Retry, chống xuất trùng HĐ gốc (`UX_HoaDon_Goc`), Webhook VietQR HMAC-SHA256 (`401`) & Idempotency (`409`), hủy lệnh cắt điện khi KH vừa nộp VietQR, hiệu năng lô lớn và chống SQL Injection.
2. **Kiểm tra đóng gói & Smoke Test trên Windows:**
   - Chạy `build-exe.ps1`, `build-api.ps1` hoặc `build-release.ps1` xác nhận WebUI build xanh, `dotnet test` pass 100%, xuất `artifacts/release/DienChiNhanh.Desktop.exe`, `DienChiNhanh.Api.exe` và `SHA256SUMS.txt`.
   - Kiểm tra trực tiếp luồng demo trên Windows: Desktop (`DirectSql` & `ApiServer` + SignalR), in/xuất PDF HĐĐT A4 qua `InvoicePrintPreviewWindow`, và Cổng khách hàng `/portal` (tra cứu, VietQR giả lập Webhook).
3. **Nguyên tắc trung thực khi ghi `docs/nghiem-thu.md`:**
   - Luôn ghi rõ lệnh đã chạy, số lượng test thực tế đã pass/fail, ngày chạy và môi trường SQL Server.
   - Phân tách rạch ròi hạng mục **đã triển khai & đã kiểm chứng** với hạng mục **đang ở trạng thái kế hoạch hoặc cần thử thủ công trên Windows**; không bao giờ đánh dấu `Đạt` cho phần chưa chạy thực tế.
