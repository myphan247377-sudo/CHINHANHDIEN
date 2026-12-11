# Kịch bản Demo Bảo vệ, Dàn ý Slide & Phân công Nhóm 1 (`N1.docx`)

**Hệ thống:** Electricity bill ProMax (`DienChiNhanh`)  
**Đơn vị:** Nhóm 1 – Lớp `D 12.48.02` – Trường ĐH Tài chính – Ngân hàng Hà Nội (FBU) – GVHD: Vũ Bá Anh.

---

## 1. Kịch bản Demo trực tiếp (5–7 phút)

> **Chuẩn bị trước giờ bảo vệ:** Kết nối SQL Server với dữ liệu khởi tạo theo chuẩn `N1.docx` (đã seed `1279/QĐ-BCT`, `2892/QĐ-BCT` hiệu lực `01/11/2026` VAT `8%`, 6 tài khoản mẫu `E1`–`E6` và 5 hồ sơ ví dụ `PE01001289`, `PE01001290`, `PE01001295`...). Kiểm tra chạy sẵn `DienChiNhanh.Desktop.exe` và `DienChiNhanh.Api.exe` (Cổng `/portal`).

| Thời lượng | Bước thao tác trực tiếp | Bằng chứng & thông điệp cần nhấn mạnh cho Hội đồng |
|---|---|---|
| **0:00 – 1:00** | Đăng nhập bằng vai trò **Admin (`E6`)** / **Giám đốc (`E5`)**, mở **Biểu giá động** và **Khách hàng & HĐMBĐ**. | Trình bày cơ sở pháp lý `2892/QĐ-BCT` (5 bậc sinh hoạt + bảng giá 3 khung giờ ngoài SH, VAT `8%`), bản cũ `1279/QĐ-BCT` (6 bậc) để tách kỳ, và hợp đồng đa mục đích (thử nhập `60% + 30% = 90%` bị chặn vì `≠ 100%`). |
| **1:00 – 2:15** | Chuyển sang **NV Ghi chỉ số (`E2`)** tại **Ghi chỉ số**: chọn kỳ `11/2026`, đồng bộ đo xa AMR hoặc nhập/OCR ảnh công tơ cho `PE01001289` (`12.450 → 12.800` = `350 kWh`), đồng thời nhập 1 hộ tăng đột biến `>= +30%`. | Chỉ ra hệ thống tự gắn cờ `CANH_BAO_BAT_THUONG` cho ca `>= ±30%` và **chặn tính tiền**; đăng nhập **NV Kinh doanh (`E3`)** mở **Phiếu phúc tra** đối chiếu ảnh chụp và phê duyệt khóa sổ (`TrangThaiDuyet = 2`). |
| **2:15 – 3:45** | Vào **Tính tiền & Phát hành HĐĐT**: chạy **Tính tiền nháp** và kiểm tra chi tiết `PE01001289` (`100×1.901 + 100×2.289 + 150×2.894 = 853.100`, VAT 8% = `68.248`, Tổng **`921.348 đ`**). Điểm qua nhanh ca `PE01001290` (2 hộ = `1.155.082 đ`) & `PE01001295` (KD 3 giá = `6.443.496 đ`). Nhấn **Ký số & Phát hành HĐĐT**. | Nhấn mạnh dùng chung 1 hàm thuần `decimal` 128-bit (`AwayFromZero`), sinh XML chuẩn NĐ `123/2020/NĐ-CP`, cấp `MaCQT` 32 ký tự (hoặc chuyển `CHO_CAP_MA` khi giả lập mất cổng Thuế). Mở **Xem & In A4** trình bày mẫu HĐĐT chuẩn NĐ 123 + Chữ ký số + VietQR. |
| **3:45 – 5:00** | Mở **Cổng khách hàng `/portal`** trên trình duyệt: tra cứu `PE01001289`, xem biểu đồ tiêu thụ & bảng kê 5 bậc, nhấn **Thanh toán VietQR** và kích hoạt mô phỏng Webhook ngân hàng (`HMAC-SHA256`). | Chứng minh hóa đơn trên Desktop chuyển tức thì sang **ĐÃ THU** (qua SignalR), thử gửi lại Webhook cùng `MaThamChieuNH` bị trả `409 Conflict` (Idempotency chống gạch nợ trùng). Minh họa thêm ca **hủy lệnh cắt điện** khi KH vừa nộp VietQR. |
| **5:00 – 6:30** | Mở **00. Tổng quan**, **06. Báo cáo đối chiếu** (VAT – Tuổi nợ, xuất CSV), **07. Tài khoản & Nhật ký** (RBAC 6 vai trò, xem/đổi mật khẩu cho Admin, Cấu hình SePay, Audit Log) và trình diễn thanh toán **VietQR TPBank + xác thực SePay** bằng tài khoản `khachhang`. | Tổng kết: đáp ứng trọn vẹn `18 FR`, `8 NFR`, `20/20 Test Cases` (`84/84` tests xanh ở `v5.0.8`) và các tính năng tăng cường (`OCR công tơ`, `SePay`, `SignalR`, `Auto-update`). |

*(Phiên bản rút gọn 5 phút: giữ nguyên mạch `Biểu giá 5 bậc & đa mục đích → Cảnh báo ±30% & Phúc tra → Phát hành HĐĐT PE01001289 (921.348 đ) & In A4 → Thanh toán VietQR trên /portal & Webhook 409 → Dashboard & Báo cáo`.)*

---

## 2. Dàn ý 10 Slide Thuyết trình Bảo vệ

1. **Slide 1 – Giới thiệu đề tài & Nhóm 1:** Tên đề tài, tên hệ thống **Electricity bill ProMax**, danh sách 6 thành viên Lớp `D 12.48.02` & GVHD Vũ Bá Anh.
2. **Slide 2 – Bối cảnh thực tế & Cơ sở pháp lý:** Mô hình chi nhánh 42.680 KH, Luật Điện lực 2024, QĐ `2892/QĐ-BCT` (5 bậc), QĐ `963/QĐ-BCT` (3 khung giờ), VAT `8%`, HĐĐT NĐ `123/2020/NĐ-CP`.
3. **Slide 3 – Phát biểu bài toán I–P–O & 5 Tình huống đặc biệt:** Quay vòng $10^k$, thay công tơ giữa kỳ, hộ dùng chung $N_{\text{hộ}}$, Pro-rata & tách kỳ đổi giá, đa mục đích `100%`.
4. **Slide 4 – Quy trình nghiệp vụ 13 bước & Phân quyền RBAC:** Swimlane `B1`–`B13`, 6 vai trò người dùng (`E1`–`E6`) & 4 cổng ngoài mô phỏng Sandbox (`E7`–`E10`).
5. **Slide 5 – Phân tích hệ thống (BFD, DFD, Use Case):** 7 phân hệ `P1`–`P7`, 16 Use Cases (`UC01`–`UC16`), `18 FR` & `8 NFR`.
6. **Slide 6 – Thiết kế CSDL 18 bảng chuẩn 3NF & Tối ưu SQL Server:** ERD 18 bảng, `UX_HoaDon_Goc`, `UX_ThanhToan_Ref`, `sp_PhatHienBatThuongChiSo` (`±30%`).
7. **Slide 7 – Kiến trúc phần mềm & Bảo mật:** `.NET 10` (`Core`, `Data`, `Api /api/v1`, `WebUI`, `Desktop WPF+WebView2`), SignalR, Lockout `423`, Webhook `HMAC-SHA256`, `RowVersion` `409`.
8. **Slide 8 – Thuật toán tính tiền & 5 Ví dụ kiểm chứng:** Trình bày `TariffCalculator` (`decimal`), đối chiếu trực tiếp số liệu `921.348`, `1.155.082`, `6.443.496`, `1.264.248`, `1.355.141`.
9. **Slide 9 – Demo trực tiếp & Tính năng mở rộng:** Luồng khép kín Desktop + `/portal` + VietQR/SePay + In HĐĐT A4 + OCR công tơ.
10. **Slide 10 – Kiểm thử 20 Test Cases, Kết quả & Hướng phát triển:** Kết quả kiểm thử xUnit trên SQL Server, hạn chế mô phỏng và định hướng công tơ 2 chiều / giá 2 thành phần / VNeID.

---

## 3. Phân công chính thức 06 Thành viên Nhóm 1 (Khớp Bảng 0.1 báo cáo `N1.docx`)

| STT | Họ và tên & MSSV | Vai trò & Nhiệm vụ theo báo cáo | Tỷ lệ | Phụ trách khi bảo vệ |
|---:|---|---|---:|---|
| 1 | **Phan Văn Mỹ** (`2354800041`) | Nhóm trưởng (PM) – Nghiệp vụ, Chương 1 & 2, Frontend Cổng KH `/portal`, biên tập tổng thể | `20%` | Giới thiệu đề tài, Slide 1–4, điều phối demo `/portal` |
| 2 | **Trần Minh Sáng** (`2354800006`) | Phân tích nghiệp vụ (BA) – Tác nhân, RBAC, BFD, Use Case tổng quát/chi tiết, 08 đặc tả UC & FR/NFR | `19%` | Trình bày phân tích hệ thống & quy trình phúc tra/cắt điện (Slide 5) |
| 3 | **Nguyễn Văn An** (`2354800064`) | Kiến trúc sư & Backend C# – Công nghệ, Sequence/Class Diagram, thuật toán 5 bậc/3 giá, Webhook VietQR | `18%` | Trình bày kiến trúc `.NET 10`, thuật toán & bảo mật API (Slide 7–8) |
| 4 | **Nguyễn Cao Đức Phát** (`2354800096`) | Kỹ sư dữ liệu (DBA) – DFD 0–1–2, ERD 18 bảng 3NF, Từ điển dữ liệu, SQL DDL, Stored Procedure `±30%` & Index | `15%` | Trình bày thiết kế CSDL 18 bảng 3NF & tối ưu SQL Server (Slide 6) |
| 5 | **Đinh Hải Kỳ** (`2354800109`) | UI/UX & Frontend Web – Activity Diagram, giao diện quản trị, màn hình tính tiền, mẫu HĐĐT & React TS | `14%` | Thao tác Demo trực tiếp trên Desktop/WebUI & mẫu in HĐĐT A4 (Slide 9) |
| 6 | **Nguyễn Khắc Thành** (`2354800024`) | QA/QC – Chiến lược kiểm thử, 20 Test Cases, kiểm chứng 05 ví dụ tính tiền, rà soát thuật ngữ & Phụ lục | `14%` | Trình bày kết quả kiểm thử xUnit (`TC01`–`TC20`) & kết luận (Slide 10) |
