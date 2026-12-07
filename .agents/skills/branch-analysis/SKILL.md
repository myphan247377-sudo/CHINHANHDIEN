---
name: branch-analysis
description: Phân tích đề bài chi nhánh điện Electricity bill ProMax, viết use case, ERD 18 bảng 3NF và truy vết yêu cầu theo báo cáo N1.docx.
---

Phân tích toàn diện bài toán tính tiền điện tại chi nhánh điện lực Việt Nam cho hệ thống **Electricity bill ProMax** (Nhóm 1 – Lớp D 12.48.02, Trường ĐH Tài chính – Ngân hàng Hà Nội – FBU, GVHD Vũ Bá Anh), bám sát Luật Điện lực 2024 (`61/2024/QH15`), QĐ `2892/QĐ-BCT` (hiệu lực `01/11/2026`), QĐ `1279/QĐ-BCT`, QĐ `963/QĐ-BCT`, NQ `204/2025/QH15` (VAT 8% năm 2026) và NĐ `123/2020/NĐ-CP`.

Khi phân tích, thực hiện đầy đủ các nguyên tắc:
1. Bám sát **quy trình nghiệp vụ khép kín 13 bước (`B1`–`B13`)** qua 7 phân hệ (`P1`–`P7`): Quản lý KH & HĐMBĐ, Quản lý công tơ & ghi chỉ số, Tính tiền & phát hành HĐĐT, Thanh toán & công nợ, CSKH & thông báo đa kênh, Báo cáo & KPI, Quản trị & Audit Log.
2. Xác định rõ **10 tác nhân**: 6 vai trò người dùng RBAC (`E1` Khách hàng, `E2` NV Ghi chỉ số/Đo đếm, `E3` NV Kinh doanh, `E4` NV Thu ngân/Kế toán, `E5` Giám đốc Chi nhánh, `E6` Quản trị viên) và 4 hệ thống ngoài (`E7` Đo xa AMR/AMI, `E8` Cổng HĐĐT Thuế, `E9` Ngân hàng/VietQR, `E10` Zalo OA/SMS/Email).
3. Đối chiếu đủ **5 tình huống nghiệp vụ đặc biệt**: công tơ quay vòng ($10^k$) & hệ số nhân `HSN`, thay công tơ giữa kỳ (gộp đoạn), nhiều hộ dùng chung định mức ($N_{\text{hộ}}$), kỳ lẻ Pro-rata & tách kỳ đổi giá giữa tháng, và một công tơ dùng đa mục đích (tổng tỷ lệ `= 100%`).
4. Dùng **5 ví dụ kiểm chứng** trong Bảng 1.8 xuyên suốt tài liệu (khởi đầu bằng `PE01001289` – Nguyễn Hoàng Nam, 350 kWh, kỳ `11/2026` = `921.348 đ`).
5. Bảo đảm mỗi quy tắc nghiệp vụ đều có nơi lưu trữ trong **18 bảng chuẩn 3NF** và truy vết đầy đủ sang **18 Yêu cầu chức năng (`FR-01`–`FR-18`)**, **8 Yêu cầu phi chức năng (`NFR-01`–`NFR-08`)** và **20 Ca kiểm thử (`TC01`–`TC20`)**.
6. Ghi rõ tuyên bố trung thực trong `docs/phan-tich.md`: các kết nối ngoài (`E7`–`E10`: AMR/AMI, Cổng HĐĐT Thuế/HSM, VietQR/Ngân hàng, Zalo OA/SMS/Email) được triển khai theo cơ chế mô phỏng **Sandbox/Mock** nội bộ.
