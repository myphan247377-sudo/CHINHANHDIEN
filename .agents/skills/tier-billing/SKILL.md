---
name: tier-billing
description: Thực hiện và kiểm chứng thuật toán tính tiền điện 5 bậc/6 bậc/3 khung giờ, tách kỳ đổi giá, quay vòng 10^k, VAT 8% và phát hành HĐĐT NĐ 123.
---

Thực hiện lõi tính tiền điện duy nhất (`TariffCalculator` / `TariffCalculationService`) dùng chung cho bước xem trước và phát hành hóa đơn của **Electricity bill ProMax**:

1. **Kiểu dữ liệu & làm tròn:** Toàn bộ phép tính tiền tệ và thuế dùng `decimal` 128-bit (tuyệt đối không dùng `float`/`double`), làm tròn tới hàng đồng theo `MidpointRounding.AwayFromZero`.
2. **Đọc & kiểm tra biểu giá động:** Nạp phiên bản biểu giá theo ngày hiệu lực (`HieuLucTu` – `HieuLucDen`, hỗ trợ cả **QĐ `2892/QĐ-BCT`** sinh hoạt 5 bậc + ngoài sinh hoạt theo cấp điện áp & 3 khung giờ, và **QĐ `1279/QĐ-BCT`** sinh hoạt 6 bậc cũ). Kiểm tra bậc liên tục không hở khoảng, bậc cuối mở (`NULL`), đơn giá `> 0`, không trùng ngày hiệu lực.
3. **Tính sản lượng chuẩn xác:**
   - Hỗ trợ quay vòng công tơ `((10^k) - CS_Cu) + CS_Moi` khi `IsQuayVong = true` và chặn nếu chỉ số mới `<` cũ mà chưa xác nhận quay vòng.
   - Nhân hệ số nhân `HSN` (`TU × TI`, mặc định `1.00`) và cộng gộp sản lượng khi có biên bản thay công tơ giữa kỳ.
   - Cảnh báo bất thường tự động khi `|Δ%| >= 30%`, `SL = 0`, hoặc `CS_Moi < CS_Cu`; chặn tính tiền cho đến khi được phê duyệt phúc tra (`TrangThaiDuyet = 2`).
4. **Xử lý tách kỳ, Pro-rata, đa hộ & đa mục đích:**
   - Nếu đổi giá giữa kỳ (ví dụ `16/10–15/11/2026`), chia đoạn theo tỷ lệ số ngày (đoạn cuối lấy phần dư để tổng kWh khớp 100%).
   - Định mức từng bậc sinh hoạt: `Round(DinhMucChuan * SoHoDungChung * (d_thuc / d_thang), 0, AwayFromZero)`.
   - Phân bổ đa mục đích theo tỷ lệ `%` (ràng buộc tổng `= 100%`), áp đúng: lũy tiến bậc thang (Sinh hoạt), 3 khung giờ `BT / TĐ / CĐ` theo **QĐ `963/QĐ-BCT`** (Sản xuất / Kinh doanh), hoặc đơn giá phẳng (HCSN).
5. **Truy thu, thoái hoàn, VAT & Phát hành HĐĐT:**
   - `TienTruocThue = TienDien + TruyThu - ThoaiHoan`; `TienVAT = Round(TienTruocThue * ThueSuatVAT / 100, 0, AwayFromZero)` (mặc định `8%` năm 2026, cấu hình về `10%` khi cần).
   - Phát hành trong 1 transaction SQL Server, bảo đảm duy nhất 1 hóa đơn gốc trên `(HopDongId, KyId)` (`UX_HoaDon_Goc`), sinh XML chuẩn NĐ `123/2020/NĐ-CP`, ký số mô phỏng và lấy `MaCQT` (nếu Cổng Thuế lỗi/timeout thì lưu `CHO_CAP_MA` để Retry).
6. **Kiểm chứng bắt buộc:** Phủ Unit Test độc lập cho toàn bộ **5 ví dụ Bảng 1.8** (`921.348 đ`, `1.155.082 đ`, `6.443.496 đ`, `1.264.248 đ`, `1.355.141 đ`), ca kỳ lẻ `15/30` (`576.137 đ`) và ca `0 kWh`.
