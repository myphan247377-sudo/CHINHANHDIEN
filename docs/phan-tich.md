# Đặc tả Phân tích Nghiệp vụ – Hệ thống Electricity bill ProMax (`DienChiNhanh`)

**Đề tài:** *“Tìm hiểu và đặt bài toán: Bài toán tính tiền điện tại một chi nhánh điện. Phân tích, thiết kế và xây dựng phần mềm để thực hiện bài toán đó.”*  
**Nhóm thực hiện:** Nhóm 1 – Lớp `D 12.48.02` – Viện CNTT, Trường ĐH Tài chính – Ngân hàng Hà Nội (FBU) – Học phần `DCT023602` – GVHD: Vũ Bá Anh.

---

## 1. Bối cảnh, Cơ sở pháp lý & Phạm vi hệ thống

### 1.1. Bối cảnh chi nhánh điện lực
Tại Việt Nam, chi nhánh điện lực cấp quận/huyện là đơn vị trực tiếp ký Hợp đồng mua bán điện (HĐMBĐ), quản lý công tơ, ghi chỉ số, tính tiền điện, phát hành Hóa đơn điện tử (HĐĐT), thu tiền – đối soát công nợ và chăm sóc khách hàng. Mô hình tham chiếu trong báo cáo quản lý khoảng **42.680 khách hàng** (~82% sinh hoạt, 11% kinh doanh – dịch vụ, 4% sản xuất, 3% hành chính sự nghiệp – HCSN) trên 180–250 Trạm biến áp (TBA), kết hợp đồng bộ đo xa AMR/AMI và ghi chỉ số hiện trường.

### 1.2. Cơ sở pháp lý áp dụng (Cập nhật tháng 12/2026)
- **Luật Điện lực số `61/2024/QH15`** (hiệu lực `01/02/2025`): khung pháp lý HĐMBĐ, giá điện, đo đếm và điều kiện ngừng/tái lập cấp điện.
- **Quyết định `2892/QĐ-BCT`** (`31/10/2026`, hiệu lực `01/11/2026`): giá bán lẻ điện bình quân `2.159,9037 đ/kWh` (chưa VAT), cải tiến biểu giá điện sinh hoạt từ **6 bậc xuống còn 5 bậc** và cập nhật bảng giá Sản xuất, Kinh doanh (Lưu trú du lịch, Trạm sạc xe điện, KD khác), HCSN.
- **Quyết định `1279/QĐ-BCT`** (`09/05/2025`): biểu giá sinh hoạt **6 bậc cũ** dùng cho dữ liệu lịch sử và xử lý **tách kỳ đổi giá giữa tháng**.
- **Quyết định `963/QĐ-BCT`**: chuẩn hóa **03 khung giờ** (Bình thường `BT`, Cao điểm `CĐ`, Thấp điểm `TĐ`) cho điện ngoài sinh hoạt.
- **Nghị quyết `204/2025/QH15` & Nghị định `174/2025/NĐ-CP`**: giảm 2% thuế GTGT (VAT) từ `10%` xuống **`8%`** đến hết `31/12/2026` (hỗ trợ cấu hình động về `10%` từ `01/01/2027`).
- **Nghị định `123/2020/NĐ-CP` & Thông tư `78/2021/TT-BTC`**: phát hành HĐĐT định dạng XML, chữ ký số và mã xác thực Cơ quan Thuế (CQT).

### 1.3. Phạm vi & Tuyên bố mô phỏng
- **Trong phạm vi (In-scope):** Toàn bộ 7 phân hệ nghiệp vụ bán lẻ điện cấp chi nhánh (`P1`–`P7`): Quản lý KH & HĐMBĐ, Công tơ & Ghi/Phúc tra chỉ số, Biểu giá động & Tính tiền – Phát hành HĐĐT, Thu tiền – VietQR/SePay – Công nợ – Cắt/Đóng điện, CSKH & Thông báo đa kênh, Báo cáo KPI & Thuế, Quản trị RBAC & Audit Log; kết hợp OCR ảnh công tơ (`MeterOcrService`, phần Trợ lý AI Insights đã gỡ bỏ ở `v5.0.5`).
- **Ngoài phạm vi (Out-of-scope):** Điều độ lưới điện SCADA, thị trường phát điện cạnh tranh, hạch toán lương và vật tư xây lắp.
- > [!IMPORTANT]
  > **Tuyên bố mô phỏng (Sandbox/Mock):** Trong phạm vi đồ án, 04 hệ thống ngoài (`E7` Đo xa AMR/AMI, `E8` Cổng HĐĐT Tổng cục Thuế & HSM, `E9` Ngân hàng/VietQR/SFTP, `E10` Zalo OA/SMS/Email) được triển khai qua giao diện API chuẩn và **môi trường giả lập (Sandbox/Mock)** nội bộ, không đấu nối dữ liệu sản xuất thật của EVN hay Tổng cục Thuế.

---

## 2. Cơ cấu tổ chức, Tác nhân & Ma trận Phân quyền (RBAC)

### 2.1. Danh sách 10 tác nhân
| Mã | Tác nhân (Actor) | Phân loại | Vai trò & tương tác chính |
|---|---|---|---|
| `E1` | **Khách hàng** (`Customer`) | Người dùng ngoài | Đăng ký cấp điện, khiếu nại, tra cứu chỉ số/HĐĐT (PDF/XML), thanh toán VietQR, ước tính giá. |
| `E2` | **NV Ghi chỉ số / Đo đếm** (`MeterReader`) | Nội bộ | Nhận lịch ghi theo tuyến TBA, ghi chỉ số & ảnh OCR, thay công tơ, cập nhật phúc tra & lệnh cắt/đóng điện. |
| `E3` | **NV Kinh doanh / Giao dịch** (`BillingClerk`) | Nội bộ | Quản lý KH & HĐMBĐ, áp mục đích `%` & số hộ, phúc tra & duyệt chỉ số, chạy tính tiền, phát hành HĐĐT, xử lý khiếu nại. |
| `E4` | **NV Thu ngân / Kế toán** (`Cashier`) | Nội bộ | Thu tiền tại quầy, đối soát sao kê ngân hàng, nhắc nợ quá hạn, đề xuất lệnh ngừng cấp điện, báo cáo doanh thu/thuế. |
| `E5` | **Giám đốc Chi nhánh** (`BranchDirector`) | Lãnh đạo | Xem Dashboard KPI, phê duyệt biểu giá kích hoạt, duyệt điều chỉnh/hủy HĐĐT, duyệt lệnh ngừng cấp điện, xem Audit Log. |
| `E6` | **Quản trị viên** (`Admin`) | Kỹ thuật | Quản lý tài khoản, phân quyền RBAC, khai báo phiên bản biểu giá & VAT, tra cứu Audit Log, sao lưu/cấu hình DB. |
| `E7` | **Hệ thống đo xa AMR/AMI** | Hệ thống ngoài (Mock) | Đẩy tự động chỉ số chốt cuối kỳ (tổng hoặc 3 khung giờ BT/CĐ/TĐ) qua API. |
| `E8` | **Cổng HĐĐT Cơ quan Thuế** | Hệ thống ngoài (Mock) | Tiếp nhận XML hóa đơn đã ký số NĐ 123 và trả mã xác thực CQT 32 ký tự (hoặc lỗi/timeout để Retry). |
| `E9` | **Ngân hàng / Cổng VietQR** | Hệ thống ngoài (Mock) | Sinh VietQR động, gửi Webhook có chữ ký `HMAC-SHA256` gạch nợ tức thì và cung cấp tệp sao kê đối soát. |
| `E10` | **Zalo OA / SMS / Email** | Hệ thống ngoài (Mock) | Phát hành thông báo tiền điện, biên nhận, nhắc nợ, cảnh báo ngừng cấp điện và lưu trạng thái gửi. |

### 2.2. Ma trận phân quyền RBAC (Bảng 3.2 báo cáo)
Ký hiệu: `C` Tạo · `R` Xem · `U` Sửa · `D` Xóa mềm · `A` Phê duyệt/Phát hành · `E` Xuất tệp · `*` Dữ liệu cá nhân/hiện trường · `—` Không có quyền.

| Nhóm chức năng | `Customer` (`E1`) | `MeterReader` (`E2`) | `BillingClerk` (`E3`) | `Cashier` (`E4`) | `BranchDirector` (`E5`) | `Admin` (`E6`) |
|---|---|---|---|---|---|---|
| Hồ sơ KH & HĐMBĐ | `R* / C* (ĐK)` | `R (tuyến)` | `C, R, U, D` | `R` | `R, A, E` | `R` |
| Danh mục công tơ & Treo tháo | `R*` | `C, R, U` | `R, A` | `—` | `R` | `C, R, U` |
| Ghi chỉ số công tơ cuối kỳ | `R*` | `C, R, U*` | `R` | `—` | `R` | `R` |
| Phúc tra & Chốt khóa sổ chỉ số | `—` | `R, U (PT)` | `C, R, U, A` | `—` | `R, A` | `R` |
| Cấu hình biểu giá & VAT | `R` | `R` | `R` | `R` | `R, A` | `C, R, U` |
| Tính tiền & Phát hành HĐĐT | `R*, E*` | `—` | `C, R, A, E` | `R, E` | `R, A, E` | `R` |
| Điều chỉnh / Hủy HĐĐT, Truy thu | `R*` | `—` | `C, R` | `R` | `R, A` | `—` |
| Thu tiền, Gạch nợ & Đối soát | `C* (Online)` | `—` | `R` | `C, R, U, E` | `R, E` | `—` |
| Nhắc nợ & Lệnh ngừng/cấp lại | `R*` | `R, U (KQ)` | `R` | `C, R` | `R, A` | `—` |
| Khiếu nại & Thông báo CSKH | `C*, R*` | `—` | `R, U` | `R` | `R, E` | `R` |
| Báo cáo doanh thu, sản lượng, KPI | `—` | `—` | `R, E` | `R, E` | `R, E` | `—` |
| Tài khoản, RBAC & Audit Log | `U* (MK)` | `U* (MK)` | `U* (MK)` | `U* (MK)` | `R (Log)` | `C, R, U, D` |

---

## 3. Phát biểu bài toán I–P–O, 5 Tình huống đặc biệt & Quy trình 13 bước

### 3.1. Mô hình Đầu vào – Xử lý – Đầu ra – Ràng buộc
- **Đầu vào (Input):** Hồ sơ KH (`PE0100xxxx`, CCCD/MST, SĐT, Email), HĐMBĐ (số hộ $N_{\text{hộ}} \ge 1$, cấp điện áp, tỷ lệ `%` đa mục đích), hạ tầng TBA/tuyến/công tơ (Serial, 1P/3P, `HSN`, số chữ số mặt `k`, AMR/AMI, hạn kiểm định, niêm chì), chỉ số đầu–cuối kỳ (tổng KT hoặc BT/CĐ/TĐ) + ảnh chụp, biên bản thay công tơ, phiên bản biểu giá & VAT, biên bản truy thu/thoái hoàn, dữ liệu thu quầy & Webhook/sao kê ngân hàng.
- **Xử lý (Process):** Kiểm tra quay vòng $10^k$, gộp đoạn đổi công tơ, nhân `HSN`, cảnh báo `±30%` / `SL=0` / giảm và phúc tra; tách kỳ đổi giá & nội suy Pro-rata; phân bổ đa mục đích `%`; tính tiền 5 bậc / 3 khung giờ / giá phẳng; cộng truy thu/trừ thoái hoàn + VAT làm tròn đồng; ký số XML NĐ 123 & cấp mã CQT; gửi thông báo đa kênh; gạch nợ VietQR/quầy + đối soát; nhắc nợ & lệnh ngừng/tái lập điện.
- **Đầu ra (Output):** HĐĐT (XML + PDF có mã CQT, chữ ký số, VietQR), thông báo tiền điện/nhắc nợ/cắt điện/tái lập, phiếu phúc tra, biên bản đối soát, Audit Log bất biến, báo cáo KPI – sản lượng – doanh thu – thuế GTGT – tuổi nợ.
- **Ràng buộc (Constraints):** Sai số tính tiền `= 0 đ` (`decimal` 128-bit, cấm `float`/`double`); Audit Log INSERT-only; hiệu năng đáp ứng lô lớn và chống SQLi/XSS/Brute-force.

### 3.2. Năm (05) tình huống nghiệp vụ đặc biệt thực tế
1. **Công tơ quay vòng (`Rollover`):** Khi `CS_moi < CS_cu` do tràn mặt `k` chữ số: `SL = ((10^k - CS_cu) + CS_moi) * HSN`.
2. **Thay thế công tơ giữa kỳ:** Chốt chỉ số công tơ cũ, gán công tơ mới và cộng gộp `SL_tong = SL_cu + SL_moi` trong cùng kỳ hóa đơn.
3. **Nhiều hộ dùng chung 01 công tơ:** Định mức mỗi bậc sinh hoạt nhân với `SoHoDungChung` ($N_{\text{hộ}} \ge 1$).
4. **Kỳ lẻ hoặc đổi biểu giá giữa kỳ (`Pro-rata`):** Tách sản lượng theo số ngày hiệu lực và nội suy định mức từng bậc: `Q_i = round(Q_chuan,i * N_ho * (d_thuc / d_thang))`.
5. **Một công tơ dùng đa mục đích:** Gán nhiều mục đích trên 1 hợp đồng (ví dụ `60%` Sinh hoạt + `40%` Kinh doanh) với ràng buộc tổng tỷ lệ `= 100%`.

### 3.3. Quy trình nghiệp vụ khép kín 13 bước (`B1`–`B13`)
1. **B1:** KH nộp hồ sơ đề nghị cấp điện (trực tuyến hoặc quầy).
2. **B2:** NV Giao dịch/KD thẩm định, cấp mã `PE...`, lập HĐMBĐ (mục đích `%`, $N_{\text{hộ}}$, cấp điện áp).
3. **B3:** Đội Đo đếm treo công tơ, kẹp chì, nhập Serial, `HSN`, `k`, hạn kiểm định, chỉ số đầu.
4. **B4:** Đọc chỉ số cuối kỳ (đồng bộ AMR/AMI hoặc ghi tay + ảnh OCR).
5. **B5:** Hệ thống tự gắn cờ bất thường (`|Δ%| >= 30%`, `SL = 0`, `CS_moi < CS_cu`) → Phòng KD lập Phiếu phúc tra để Đội Đo đếm kiểm chứng hiện trường.
6. **B6:** Phòng Kinh doanh phê duyệt chốt khóa sổ chỉ số (`TrangThaiDuyet = 2`).
7. **B7:** Hệ thống chạy tính tiền nháp (gộp đoạn thay CT, tách kỳ đổi giá, 5 bậc/3 giá, truy thu/thoái hoàn, VAT `8%`).
8. **B7b:** Sinh XML chuẩn NĐ 123, ký số và gửi Cổng Thuế cấp `MaCQT` (`CHO_CAP_MA` + Retry nếu mất kết nối).
9. **B8:** Gửi thông báo tiền điện đa kênh (Zalo OA / SMS / Email) kèm VietQR.
10. **B9:** KH thanh toán trực tuyến VietQR hoặc tiền mặt/POS tại quầy.
11. **B10:** Gạch nợ tự động qua Webhook `HMAC-SHA256` (Idempotency) và đối soát sao kê cuối ngày.
12. **B11–B12:** Nhắc nợ tự động (`5` ngày lần 1, `10` ngày lần 2) → quá `15` ngày lập lệnh ngừng cấp điện (Giám đốc duyệt, báo trước 24h, tự hủy nếu KH vừa nộp VietQR) → nộp đủ sinh lệnh tái lập `<= 24h`.
13. **B13:** Tổng hợp báo cáo sản lượng, doanh thu, thuế GTGT, tuổi nợ & KPI.

---

## 4. Yêu cầu Chức năng (`FR-01`–`FR-18`) & Phi chức năng (`NFR-01`–`NFR-08`)

### 4.1. Bảy phân hệ & 18 Yêu cầu chức năng
| Mã FR | Phân hệ | Yêu cầu chức năng | Tiêu chí đáp ứng cốt lõi | Ưu tiên |
|---|---|---|---|---|
| `FR-01` | `P1` | Quản lý hồ sơ KH | Thêm, sửa, tìm theo mã `PE...`/CCCD/MST/SĐT; xóa mềm giữ lịch sử | `M` |
| `FR-02` | `P1` | Quản lý HĐMBĐ | Lập, sang tên, tạm ngừng, thanh lý (kiểm tra hết nợ); gán $N_{\text{hộ}} \ge 1$ | `M` |
| `FR-03` | `P1` | Áp tỷ lệ đa mục đích | Gán `1..N` nhóm giá trên 1 HĐ; chặn lưu nếu tổng tỷ lệ `≠ 100%` | `M` |
| `FR-04` | `P2` | Quản lý công tơ & kiểm định | Serial, 1P/3P, `HSN`, số chữ số `k`, cảnh báo hết hạn kiểm định trước `30` ngày | `M` |
| `FR-05` | `P2` | Treo tháo & thay CT giữa kỳ | Chốt CS cũ, CS đầu mới, niêm chì, tự gộp đoạn sản lượng kỳ đổi | `M` |
| `FR-06` | `P2` | Đồng bộ đo xa AMR/AMI | Kéo chỉ số chốt (tổng KT hoặc BT/CĐ/TĐ) qua API mô phỏng | `M` |
| `FR-07` | `P2` | Ghi chỉ số kèm ảnh OCR | Nhập tay / OCR ảnh mặt công tơ, đồng bộ lô từ thiết bị/CSV | `M` |
| `FR-08` | `P2` | Cảnh báo bất thường & phúc tra | Gắn cờ `|Δ%| >= 30%`, `SL=0`, `CS_moi < CS_cu`; chặn tính tiền khi chưa duyệt | `M` |
| `FR-09` | `P3` | Biểu giá động theo phiên bản | Khai báo QĐ BCT (5 bậc/6 bậc/3 giá/cấp điện áp) & VAT theo ngày hiệu lực | `M` |
| `FR-10` | `P3` | Tính tiền & ngoại lệ | Quay vòng $10^k$, đa hộ, Pro-rata, tách kỳ đổi giá, truy thu/thoái hoàn | `M` |
| `FR-11` | `P3` | Ký số & phát hành HĐĐT | XML NĐ 123, ký số mô phỏng, lấy `MaCQT`, PDF, `CHO_CAP_MA` + Retry | `M` |
| `FR-12` | `P3` | Điều chỉnh / thay thế HĐĐT | Lập HĐ điều chỉnh tăng/giảm hoặc thay thế giữ nguyên vết HĐ gốc | `S` |
| `FR-13` | `P4` | Thu quầy & VietQR Webhook | Thu quầy/POS; sinh VietQR động; Webhook `HMAC-SHA256` chống trùng `409` | `M` |
| `FR-14` | `P4` | Đối soát sao kê cuối ngày | Nhập tệp sao kê CSV/SFTP, tự khớp giao dịch và liệt kê chênh lệch | `S` |
| `FR-15` | `P4` | Nhắc nợ & lệnh cắt/đóng điện | Nhắc 5/10 ngày; đề xuất & duyệt cắt `>15` ngày; hủy cắt nếu đã nộp; tái lập `<=24h` | `M` |
| `FR-16` | `P5` | Thông báo đa kênh & Portal | Log Zalo OA/SMS/Email; `/portal` xem HĐĐT, biểu đồ 6–12T, VietQR, ước tính giá | `S` |
| `FR-17` | `P6` | Báo cáo quản trị & xuất tệp | Dashboard KPI 12 tháng, báo cáo sản lượng, doanh thu, VAT, tuổi nợ (Excel/PDF) | `M` |
| `FR-18` | `P7` | RBAC 6 vai trò & Audit Log | Khóa sai MK 5 lần (15p), JWT/Refresh Token, Audit Log bất biến trước–sau | `M` |

### 4.2. Yêu cầu phi chức năng (`NFR-01`–`NFR-08`)
- **`NFR-01` (Hiệu năng):** Tra cứu hóa đơn `<= 1,5s` (P95); lô lớn tối ưu truy vấn/batch (`50.000` HĐ `<= 10` phút trên hạ tầng chuẩn).
- **`NFR-02` (Độ chính xác tài chính):** Sai số `= 0 đ`; bắt buộc `DECIMAL` / `decimal` 128-bit, làm tròn `MidpointRounding.AwayFromZero`.
- **`NFR-03` (Bảo mật):** HTTPS/TLS, băm mật khẩu mạnh (PBKDF2-SHA256 / BCrypt), khóa 15 phút khi sai 5 lần (`HTTP 423`), JWT + RBAC, Webhook `HMAC-SHA256`, phòng chống SQLi/XSS/CSRF.
- **`NFR-04`–`NFR-05` (Sẵn sàng & Sao lưu):** Hỗ trợ sao lưu/khôi phục SQL Server, phục vụ cổng `/portal` 24/7.
- **`NFR-06` (Truy vết):** Audit Log INSERT-only lưu `DuLieuCu`/`DuLieuMoi` JSON.
- **`NFR-07`–`NFR-08` (Mở rộng & Sử dụng):** Triển khai linh hoạt (Desktop `DirectSql`/`ApiServer` + Docker tùy chọn), giao diện tiếng Việt Responsive, thao tác bàn phím nhanh.

---

## 5. Danh mục 16 Use Cases & Đặc tả 8 UC trọng tâm

### 5.1. Tổng quan 16 Use Cases
`UC01` Đăng nhập & RBAC · `UC02` Đăng ký cấp điện & Khiếu nại · `UC03` Tra cứu HĐĐT & Lịch sử dùng · `UC04` Thanh toán trực tuyến VietQR · `UC05` Ghi chỉ số công tơ (App/OCR) · `UC06` Quản lý hồ sơ KH & HĐMBĐ · `UC07` Phúc tra & Duyệt chỉ số bất thường · `UC08` Thu tiền tại quầy & Đối soát · `UC09` Nhắc nợ & Ngừng/cấp điện lại · `UC10` Báo cáo doanh thu & KPI · `UC11` Quản lý tài khoản & Audit Log · `UC12` Cấu hình biểu giá động & VAT · `UC13` Đồng bộ đo xa AMR/AMI · `UC14` Tính tiền & Phát hành HĐĐT có mã CQT · `UC15` Xử lý thay/hỏng CT & Truy thu · `UC16` Gửi thông báo đa kênh.

### 5.2. Đặc tả tóm tắt 8 UC trọng tâm
1. **`UC01` – Đăng nhập & RBAC:** Nhập username/mã KH + mật khẩu → kiểm tra băm & `IsActive` → sai `>= 5` lần khóa 15 phút (`HTTP 423`) → cấp Access Token + Refresh Token theo 6 vai trò và ghi Audit Log.
2. **`UC04` – Thanh toán VietQR:** KH chọn hóa đơn chưa thu → `create-qr` gắn `MaThamChieuNH` và `TongThanhToan` → Ngân hàng gọi `POST /api/v1/payments/webhook` kèm `X-Signature` (`HMAC-SHA256`) → kiểm tra HMAC (`401` nếu sai), kiểm tra Idempotency (`409` nếu trùng), cập nhật `DA_THU` trong transaction, gửi biên nhận & tự sinh lệnh tái lập nếu đang cắt điện.
3. **`UC05` – Ghi chỉ số công tơ:** Chọn tuyến/kỳ → nhập chỉ số + ảnh chụp (OCR gợi ý) → tính sản lượng, tự kiểm tra ngưỡng `±30%` / `SL=0` / `CS_moi < CS_cu` (yêu cầu xác nhận quay vòng nếu hợp lệ).
4. **`UC06` – Quản lý KH & HĐMBĐ:** Tìm theo CCCD/MST/`PE...`, tạo KH + HĐMBĐ, gán TBA/tuyến, cấp điện áp, $N_{\text{hộ}} \ge 1$, tỷ lệ `%` đa mục đích (chặn nếu tổng `≠ 100%`), thanh lý kiểm tra hết công nợ.
5. **`UC07` – Phúc tra & Duyệt chỉ số:** Xem song song `CS_cu`, `CS_moi`, SL 3 kỳ trước, `%` chênh lệch, ảnh chụp; sửa hoặc lập `PhieuPhucTra` hiện trường; duyệt chuyển `DA_DUYET` (`2`). Chặn tính tiền nếu còn bản ghi ở trạng thái `1`.
6. **`UC09` – Nhắc nợ & Ngừng/tái lập điện:** Nhắc lần 1 (quá `5` ngày), lần 2 (quá `10` ngày); quá `15` ngày lập đề xuất cắt → Giám đốc duyệt → báo trước 24h → trước khi cắt kiểm tra realtime API (nếu đã nộp VietQR thì hủy lệnh cắt); nộp đủ tự sinh lệnh tái lập `<= 24h`.
7. **`UC12` – Cấu hình biểu giá động & VAT:** Nhập `SoQuyetDinh`, `HieuLucTu`, `ThueSuatVAT`, các bậc/3 khung giờ; kiểm tra liên tục không hở/chồng lấn; chạy mô phỏng trên 5 hồ sơ mẫu; Giám đốc phê duyệt kích hoạt (tự đóng `HieuLucDen` bản cũ); không xóa/ghi đè bản đã dùng.
8. **`UC14` – Tính tiền & Phát hành HĐĐT:** Chọn kỳ/tuyến đã duyệt chỉ số → chạy tính tiền nháp (`TariffEngine`: gộp thay CT, quay vòng, tách kỳ đổi giá, Pro-rata, đa mục đích, truy thu/thoái hoàn, VAT) → rà soát → ký số XML NĐ 123 & gửi Cổng Thuế lấy `MaCQT` (lỗi mạng lưu `CHO_CAP_MA` để Retry) → xuất PDF & gửi thông báo.

---

## 6. Biểu giá chuẩn, Công thức & 5 Ví dụ kiểm chứng

### 6.1. Bảng giá sinh hoạt & ngoài sinh hoạt (chưa VAT, VAT năm 2026 = `8%`)
- **Sinh hoạt 5 bậc QĐ `2892/QĐ-BCT` (từ `01/11/2026`):** Bậc 1 (`0–100`): `1.901` · Bậc 2 (`101–200`): `2.289` · Bậc 3 (`201–400`): `2.894` · Bậc 4 (`401–700`): `3.456` · Bậc 5 (`>=701`): `3.844` đ/kWh.
- **Sinh hoạt 6 bậc cũ QĐ `1279/QĐ-BCT` (từ `10/05/2025`):** Bậc 1 (`0–50`): `1.984` · Bậc 2 (`51–100`): `2.050` · Bậc 3 (`101–200`): `2.380` · Bậc 4 (`201–300`): `2.998` · Bậc 5 (`301–400`): `3.350` · Bậc 6 (`>=401`): `3.460` đ/kWh.
- **Ngoài sinh hoạt QĐ `2892/QĐ-BCT` (`BT / TĐ / CĐ`):**
  - Sản xuất: `>=220kV` (`1.771 / 1.101 / 3.110`); `35–<220kV` (`1.792 / 1.123 / 3.218`); `1–35kV` (`1.814 / 1.166 / 3.348`); `<1kV` (`1.966 / 1.274 / 3.586`).
  - Kinh doanh lưu trú du lịch: `>=1kV` (`1.814 / 1.166 / 3.348`); `<1kV` (`1.966 / 1.274 / 3.586`).
  - Kinh doanh trạm sạc xe điện: `>=1kV` (`2.549 / 1.534 / 3.758`); `<1kV` (`2.700 / 1.620 / 4.212`).
  - Kinh doanh khác `<1kV`: `3.089 / 1.880 / 5.313`.
  - HCSN `<1kV`: Bệnh viện/Trường học `2.030` (phẳng); Chiếu sáng công cộng/Cơ quan `2.181` (phẳng).

### 6.2. Hệ thống 5 công thức toán học
1. Sản lượng 1 đoạn: `SL = ΔCS * HSN`, với `ΔCS = CS_moi - CS_cu` (nếu `CS_moi >= CS_cu`) hoặc `(10^k - CS_cu) + CS_moi` (nếu quay vòng).
2. Định mức bậc `i`: `Q_i = round(Q_chuan,i * N_ho * (d_thuc / d_thang))` (`MidpointRounding.AwayFromZero`).
3. Tiền sinh hoạt trước thuế: `T_SH = Σ (q_i * p_i)` với `q_i = min(max(SL - Σ_{j<i} Q_j, 0), Q_i)`.
4. Tiền 3 khung giờ trước thuế: `T_3G = SL_BT * p_BT + SL_TD * p_TD + SL_CD * p_CD`.
5. Thuế & Tổng thanh toán: `T_truoc_thue = T_dien + T_truy_thu - T_thoai_hoan`; `T_VAT = round(T_truoc_thue * r_VAT)`; `T_tong = T_truoc_thue + T_VAT`.

### 6.3. Năm (05) ví dụ tính toán thực tế đã kiểm chứng (Bảng 1.8)
| Ví dụ | Kịch bản & Đầu vào | Diễn giải từng dòng | Trước thuế | VAT 8% | Tổng nộp |
|---|---|---|---:|---:|---:|
| **VD1** | `PE01001289` (Nguyễn Hoàng Nam), T11/2026 (30 ngày), `12.450 → 12.800` (`350 kWh`, 1 hộ) | B1: `100×1.901 = 190.100`; B2: `100×2.289 = 228.900`; B3: `150×2.894 = 434.100` | `853.100` | `68.248` | **`921.348`** |
| **VD2** | `PE01001290` (Phạm Thu Hà), `N_hộ = 2`, `480 kWh` (B1: 200, B2: 200, B3: 400) | B1: `200×1.901 = 380.200`; B2: `200×2.289 = 457.800`; B3: `80×2.894 = 231.520` | `1.069.520` | `85.562` | **`1.155.082`** |
| **VD3** | `PE01001295` (Cửa hàng An Phú), KD khác `<1kV`, `1.800 kWh` (`BT=1000, TĐ=400, CĐ=400`) | BT: `1.000×3.089 = 3.089.000`; TĐ: `400×1.880 = 752.000`; CĐ: `400×5.313 = 2.125.200` | `5.966.200` | `477.296` | **`6.443.496`** |
| **VD4** | Quay vòng 5 số (`99.850→00.120` = `270 kWh`) + Thay CT mới (`0→180` = `180 kWh`) = `450 kWh` | B1: `100×1.901`; B2: `100×2.289`; B3: `200×2.894`; B4: `50×3.456 = 172.800` | `1.170.600` | `93.648` | **`1.264.248`** |
| **VD5** | Tách kỳ đổi giá `16/10–15/11` (31 ngày), `465 kWh` | 16 ngày QĐ 1279 (`240 kWh`: `26×1.984 + 26×2.050 + 52×2.380 + 52×2.998 + 52×3.350 + 32×3.460 = 669.460`); 15 ngày QĐ 2892 (`225 kWh`: `50×1.901 + 50×2.289 + 100×2.894 + 25×3.456 = 585.300`) | `1.254.760` | `100.381` | **`1.355.141`** |
| **TC10** | Sinh hoạt 1 hộ, kỳ lẻ `15/30` ngày (`tyLe = 0,5`), `210 kWh`, QĐ 2892 | B1: `50×1.901`; B2: `50×2.289`; B3: `100×2.894`; B4: `10×3.456` | `533.460` | `42.677` | **`576.137`** |
