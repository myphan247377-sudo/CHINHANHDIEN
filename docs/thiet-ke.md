# Thiết kế Kiến trúc, CSDL 21 Thực thể 3NF & Giao diện – Electricity bill ProMax (`DienChiNhanh v5.0.10`)

Tài liệu thiết kế này đồng bộ kiến trúc của workspace `DienChiNhanh` (`.NET 10 LTS`, EF Core 10 Microsoft SQL Server, ASP.NET Core Web API, SignalR, React 19 + TypeScript + Tailwind CSS v4, WPF + WebView2) với thiết kế **21 thực thể 3NF, hệ thống RESTful API `/api/v1`, thuật toán tính tiền điện, xác thực SePay, xuất Hợp đồng DOCX/PDF/Điện tử, Giấy xác nhận thanh toán PDF và giao diện chuẩn báo cáo `N1.docx` (`v5.0.10`)**.

---

## 1. Kiến trúc Thành phần & Triển khai

```mermaid
flowchart LR
    subgraph Client["Tầng Khách (Client Tier)"]
        DESKTOP["DienChiNhanh.Desktop (WPF .NET 10 + WebView2 + Print A4)"]
        WEBUI["DienChiNhanh.WebUI (React 19 + TypeScript + Tailwind CSS v4)"]
        PORTAL["Cổng tra cứu KH (/portal + VietQR + Ước tính 5 bậc)"]
        DESKTOP --- WEBUI
    end

    subgraph ApiTier["Tầng Ứng dụng & Cổng API (Application Tier)"]
        API["DienChiNhanh.Api (/api/v1/* + JWT/RBAC 6 vai trò + SignalR)"]
        MOCK["Sandbox Gateways (AMR/AMI, Thuế CQT/HSM, VietQR Webhook, Zalo/SMS)"]
        API --- MOCK
    end

    subgraph CoreData["Lõi Nghiệp vụ & Dữ liệu (Domain & Data Tier)"]
        CORE["DienChiNhanh.Core (Entities + TariffCalculator 5 bậc/3 giá/tách kỳ)"]
        DATA["DienChiNhanh.Data (EF Core 10 + Services + Stored Procedure ±30%)"]
        DATA --> CORE
    end

    SQL[("Microsoft SQL Server\n(18 bảng 3NF + sp_PhatHienBatThuongChiSo)")]

    DESKTOP -->|DirectSql| DATA
    DESKTOP -->|ApiServer + SignalR| API
    PORTAL --> API
    API --> DATA
    DATA --> SQL
```

- **`DienChiNhanh.Core` (`Domain Layer`):** Không phụ thuộc EF Core, ASP.NET Core hay WPF. Chứa thực thể, enum, `PasswordHasher`, `PeriodHelper` và `TariffCalculator` (hàm thuần dùng `decimal` 128-bit, hỗ trợ 5 bậc/6 bậc/3 khung giờ, quay vòng $10^k$, Pro-rata, tách kỳ đổi giá, đa mục đích).
- **`DienChiNhanh.Data` (`Application & Infrastructure Layer`):** `AppDbContext`, `DynamicAppDbContextFactory`, `DatabaseConfig`, `SePayConfig`, EF Core Migrations, `DatabaseInitializer`, Stored Procedure `sp_PhatHienBatThuongChiSo`, cùng 17 Service nghiệp vụ (`CustomerMeterService`, `ContractService`, `ReadingService`, `InspectionService`, `TariffService`, `InvoiceService`, `EInvoiceService`, `PaymentService`, `VietQrPaymentService`, `SePayVerificationService`, `DebtCutoffService`, `CustomerPortalService`, `ReportService`, `DashboardService`, `AuthService`, `AuditService`, `MeterOcrService`).
- **`DienChiNhanh.Api` (`Presentation / Gateway Layer`):** ASP.NET Core Web API `/api/v1/...`, JWT Access/Refresh Token, RBAC 6 vai trò, `RowVersion` (`HTTP 409`), SignalR `/hubs/branch`, Cổng khách hàng `/portal`, cổng SePay API/Webhook và Sandbox mô phỏng 4 hệ thống ngoài (`E7`–`E10`).
- **`DienChiNhanh.WebUI` & `DienChiNhanh.Desktop`:** Giao diện React 19 đóng gói đơn tệp nhúng trong WPF WebView2 (hỗ trợ cả `DirectSql` và `ApiServer`), giữ **OCR ảnh công tơ**, **Auto-update GitHub Releases + SHA-256** (`myphan247377-sudo/CHINHANHDIEN`), **thanh toán VietQR TPBank + xác thực SePay**, **cô lập dữ liệu Khách hàng 1-1** (đã gỡ bỏ Trợ lý AI Insights từ `v5.0.5`, giới hạn cấu hình SQL Server cho `Admin`) và cửa sổ in HĐĐT khổ A4 (`InvoicePrintPreviewWindow`).

---

## 2. Cơ sở dữ liệu 21 Thực thể chuẩn 3NF (ERD Mermaid)

> Lưu ý ánh xạ tên: Báo cáo `N1.docx` đặt tên bảng tiếng Việt (`KhachHang`, `HopDongDien`, ...), trong mã nguồn EF Core ánh xạ sang tên tiếng Anh nhất quán (`Customers`, `ElectricityContracts`, ...).

```mermaid
erDiagram
    Substation ||--o{ ReadingRoute : "chia tuyến"
    Customer ||--o{ ElectricityContract : "ký hợp đồng"
    ReadingRoute ||--o{ ElectricityContract : "quản lý"
    ElectricityContract ||--o{ ContractPurpose : "tỷ lệ % = 100"
    TariffGroup ||--o{ ContractPurpose : "nhóm giá"
    ElectricityContract ||--o{ Meter : "gắn công tơ"
    Meter ||--o{ MeterReplacement : "lịch sử đổi"
    Meter ||--o{ MeterReading : "chỉ số kỳ"
    BillingPeriod ||--o{ MeterReading : "thuộc kỳ"
    MeterReading ||--o| InspectionTicket : "phiếu phúc tra"
    TariffVersion ||--o{ TariffTier : "chi tiết bậc/giờ"
    TariffGroup ||--o{ TariffTier : "thuộc nhóm"
    ElectricityContract ||--o{ Invoice : "hóa đơn kỳ"
    BillingPeriod ||--o{ Invoice : "kỳ hóa đơn"
    TariffVersion ||--o{ Invoice : "phiên bản áp dụng"
    Invoice ||--o{ InvoiceLine : "chi tiết bảng kê"
    Invoice ||--o{ Payment : "thanh toán"
    Invoice ||--o{ CutoffOrder : "lệnh cắt/tái lập"
    AppUser ||--o{ AuditLog : "nhật ký kiểm toán"
    Customer ||--o{ NotificationLog : "thông báo đa kênh"
    Customer ||--o{ CustomerRequest : "yêu cầu/khiếu nại"

    Customer {
        bigint Id PK
        varchar Code UK "PE0100xxxx"
        nvarchar FullName
        varchar CccdMst
        varchar Phone
        varchar Email
        nvarchar Address
        tinyint CustomerCategory "1=CN,2=HKD,3=DN,4=HCSN"
        bool IsActive
    }
    ElectricityContract {
        bigint Id PK
        bigint CustomerId FK
        varchar ContractNumber UK
        int ReadingRouteId FK
        int HouseholdCount "N_ho >= 1"
        tinyint VoltageLevel "1=Ha,2=Trung,3=Cao"
        tinyint Status "1=DangCap,2=TamNgung,3=ThanhLy"
    }
    ContractPurpose {
        bigint Id PK
        bigint ContractId FK
        int TariffGroupId FK
        decimal Percentage "Tong = 100%"
    }
    Meter {
        bigint Id PK
        bigint ContractId FK
        varchar SerialNumber UK
        decimal Multiplier "HSN (TU x TI)"
        tinyint DialDigits "k = 5 hoac 6"
        bool IsAmr
        date CalibrationDueDate
        varchar SealCode
        bool IsActive
    }
    MeterReading {
        bigint Id PK
        bigint MeterId FK "UK(MeterId, PeriodId)"
        int BillingPeriodId FK
        int OldIndexBt
        int NewIndexBt
        int OldIndexCd
        int NewIndexCd
        int OldIndexTd
        int NewIndexTd
        bool IsRollover
        int ConsumptionKwh
        nvarchar PhotoUrl
        tinyint ApprovalStatus "0=MoiGhi,1=CanhBao,2=DaDuyet"
    }
    TariffVersion {
        int Id PK
        varchar DecisionNumber UK "2892/QD-BCT"
        date EffectiveFrom
        date EffectiveTo "NULL = hien hanh"
        decimal VatPercent "8.00 nam 2026"
        bool IsActive
    }
    TariffTier {
        int Id PK
        int TariffVersionId FK
        int TariffGroupId FK
        tinyint VoltageLevel
        tinyint TimeSlot "0=BacThang/Phang,1=BT,2=TD,3=CD"
        int TierOrder
        int FromKwh
        int ToKwh "NULL = mo"
        decimal UnitPrice "DECIMAL(12,2)"
    }
    Invoice {
        bigint Id PK
        bigint ContractId FK
        int BillingPeriodId FK
        int TariffVersionId FK
        tinyint InvoiceKind "1=Goc,2=DieuChinh,3=ThayThe"
        varchar SeriesSymbol "1C26TDL"
        varchar InvoiceNumber UK
        varchar TaxAuthorityCode "MaCQT"
        int TotalKwh
        decimal SubtotalVnd "DECIMAL(15,0)"
        decimal SurchargeVnd
        decimal RefundVnd
        decimal VatAmountVnd "DECIMAL(15,0)"
        decimal TotalVnd "CHECK = Subtotal+VAT"
        date DueDate
        tinyint Status "0=Nhap..5=DaDC"
    }
    Payment {
        bigint Id PK
        bigint InvoiceId FK
        tinyint Channel "1=Quay,2=VietQR,3=TrichNo,4=Vi"
        decimal AmountVnd
        varchar BankReferenceCode UK "Idempotency"
        datetime PaidAt
    }
    AuditLog {
        bigint Id PK
        int UserId FK
        varchar Action
        varchar EntityType
        nvarchar OldDataJson
        nvarchar NewDataJson
        datetime Timestamp
    }
```

*(Các bảng bổ trợ còn lại trong bộ 18+ bảng: `TramBienAp`/`Substation`, `TuyenGhi`/`ReadingRoute`, `NhomGiaDien`/`TariffGroup`, `LichSuThayCongTo`/`MeterReplacement`, `KyHoaDon`/`BillingPeriod`, `PhieuPhucTra`/`InspectionTicket`, `ChiTietHoaDon`/`InvoiceLine`, `LenhNgungCapDien`/`CutoffOrder`, `ThongBao`/`NotificationLog`, `KhieuNai`/`CustomerRequest`.)*

---

## 3. Sơ đồ Tuần tự (Sequence Diagrams)

### 3.1. `UC14` – Tính tiền điện & Phát hành HĐĐT có mã CQT
```mermaid
sequenceDiagram
    actor NV as NV Kinh doanh (E3)
    participant UI as WebUI (Invoices)
    participant API as BillingAPI (/api/v1/billing)
    participant ENG as TariffCalculator
    participant DB as SQL Server
    participant TAX as Cổng Thuế (Sandbox E8)
    participant NOTI as Thông báo (E10)

    NV->>UI: Chọn kỳ & tuyến -> Tính tiền nháp
    UI->>API: POST /api/v1/billing/run-draft
    API->>DB: Lấy HĐ có chỉ số ApprovalStatus = 2 (Đã duyệt)
    loop Từng hợp đồng
        API->>ENG: Calculate(chỉ số, thay CT, đổi giá, % MĐ, truy thu/thoái hoàn)
        ENG-->>API: ChiTietHoaDon (decimal, VAT 8%)
    end
    API->>DB: Lưu HoaDonDien (Nháp) + ChiTietHoaDon
    API-->>UI: Trả bảng tổng hợp nháp

    NV->>UI: Nhấn Ký số & Phát hành HĐĐT
    UI->>API: POST /api/v1/billing/publish
    API->>TAX: Gửi XML chuẩn NĐ 123 + Chữ ký số
    alt CQT hợp lệ
        TAX-->>API: Trả MaCQT (32 ký tự)
        API->>DB: Cập nhật DA_PHAT_HANH + MaCQT (UX_HoaDon_Goc)
        API->>NOTI: Đẩy lệnh gửi Zalo OA / SMS / Email
    else Lỗi kết nối / Timeout
        API->>DB: Lưu CHO_CAP_MA để tự động Retry
    end
    API-->>UI: Hiển thị số HĐ thành công / chờ mã CQT
```

### 3.2. `UC04` – Thanh toán VietQR & Webhook gạch nợ tự động
```mermaid
sequenceDiagram
    actor KH as Khách hàng (E1)
    participant PORTAL as Cổng KH (/portal)
    participant PAY as PaymentAPI (/api/v1/payments)
    participant BANK as VietQR / Ngân hàng (E9)
    participant DB as SQL Server

    KH->>PORTAL: Chọn hóa đơn -> Thanh toán VietQR
    PORTAL->>PAY: POST /api/v1/payments/create-qr
    PAY->>BANK: Sinh QR động (TongThanhToan, MaThamChieuNH)
    PAY-->>PORTAL: Trả ảnh QR + nội dung CK
    KH->>BANK: Quét QR & xác thực OTP
    BANK->>PAY: POST /api/v1/payments/webhook (X-Signature: HMAC-SHA256)
    alt Sai HMAC-SHA256
        PAY-->>BANK: HTTP 401 Unauthorized
    else Trùng MaThamChieuNH (Idempotency)
        PAY-->>BANK: HTTP 409 Conflict
    else Hợp lệ & khớp số tiền
        PAY->>DB: BEGIN TRAN -> Insert ThanhToan + Update HoaDonDien = DA_THU -> COMMIT
        PAY-->>BANK: HTTP 200 OK
    end
```

---

## 4. Chỉ mục toàn vẹn & Thủ tục lưu trữ (`SQL Server`)

- **Ràng buộc toàn vẹn cốt lõi:**
  - `UX_HoaDon_Goc`: `CREATE UNIQUE INDEX UX_HoaDon_Goc ON Invoices(ContractId, BillingPeriodId) WHERE InvoiceKind = 1;`
  - `UX_ThanhToan_Ref`: `CREATE UNIQUE INDEX UX_ThanhToan_Ref ON Payments(BankReferenceCode) WHERE BankReferenceCode IS NOT NULL;`
  - `CK_TongTien`: `CHECK (TotalVnd = SubtotalVnd + SurchargeVnd - RefundVnd + VatAmountVnd)`
  - `IX_HoaDon_CongNo`: Non-clustered index trên `(Status, DueDate)` kèm `TotalVnd` phục vụ quét nhắc nợ `5/10/15` ngày.
- **Stored Procedure `sp_PhatHienBatThuongChiSo`:**
  - So sánh sản lượng kỳ `@KyId` với kỳ `@KyId - 1` đã duyệt: nếu `SanLuongKWh = 0`, `CS_Moi < CS_Cu` (chưa xác nhận quay vòng), hoặc `|SL - SL_Truoc| * 100 / SL_Truoc >= 30%`, tự động gán `TrangThaiDuyet = 1` (`CANH_BAO_BAT_THUONG`) và trả về số ca cần phúc tra.

---

## 5. Danh mục 18 RESTful API (`/api/v1/...`) & Thuật toán lõi

### 5.1. 18 Endpoints trọng tâm (Bảng 4.11 báo cáo)
| Method | Endpoint | Quyền RBAC | Chức năng |
|---|---|---|---|
| `POST` | `/api/v1/auth/login` | Công khai | Đăng nhập, khóa 15p khi sai 5 lần (`423`), trả JWT + Refresh Token |
| `GET/POST` | `/api/v1/customers` | `E3, E4, E5` | Tìm kiếm/phân trang hoặc tạo mới hồ sơ KH (`PE0100xxxx`) |
| `POST` | `/api/v1/contracts` | `E3` | Lập HĐMBĐ, gán tuyến TBA, $N_{\text{hộ}}$, tỷ lệ `%` đa mục đích (`= 100%`) |
| `POST` | `/api/v1/meters/replace` | `E2, E3` | Lập biên bản thay công tơ giữa kỳ, niêm chì & chốt chỉ số cũ |
| `POST` | `/api/v1/readings/sync-amr` | `E3`, Hệ thống | Đồng bộ chỉ số tự động từ hệ thống đo xa AMR/AMI (Mock) |
| `POST` | `/api/v1/readings/batch` | `E2` | Đẩy lô chỉ số + ảnh chụp từ App/CSV ngoại tuyến |
| `GET` | `/api/v1/readings/anomalies` | `E3, E5` | Lấy danh sách cảnh báo sản lượng bất thường `>= ±30%` / `SL=0` |
| `PUT` | `/api/v1/readings/{id}/approve` | `E3` | Phê duyệt / cập nhật chỉ số sau phúc tra (`TrangThaiDuyet = 2`) |
| `POST` | `/api/v1/tariffs/versions` | `E6` (+ `E5` duyệt) | Khai báo phiên bản biểu giá mới (QĐ BCT & VAT) |
| `POST` | `/api/v1/billing/run-draft` | `E3` | Chạy lô tính tiền điện nháp cho kỳ / tuyến ghi |
| `POST` | `/api/v1/billing/publish` | `E3, E5` | Ký số XML NĐ 123 và gửi Cổng Thuế cấp `MaCQT` |
| `GET` | `/api/v1/invoices/{id}/pdf` | `E1*, E3, E4` | Tải / xem PDF hóa đơn điện tử kèm VietQR |
| `POST` | `/api/v1/payments/create-qr` | `E1*, E4` | Sinh mã VietQR động cho hóa đơn cần nộp |
| `POST` | `/api/v1/payments/webhook` | `HMAC-Bank` | Tiếp nhận Webhook gạch nợ tự động (`401` sai HMAC, `409` trùng RefId) |
| `POST` | `/api/v1/payments/counter` | `E4` | Ghi nhận thu tiền mặt / POS tại quầy giao dịch |
| `POST` | `/api/v1/cutoffs/issue` | `E4 -> E5` | Đề xuất & duyệt lệnh ngừng cấp điện quá hạn `>15` ngày |
| `GET` | `/api/v1/reports/dashboard` | `E3, E4, E5` | Số liệu KPI, doanh thu 12 tháng, tỷ lệ thu, thuế GTGT, tuổi nợ |
| `GET` | `/api/v1/audit-logs` | `E6, E5` | Tra cứu nhật ký kiểm toán trước–sau theo User/bảng/thời gian |

### 5.2. Tóm tắt thuật toán `TariffCalculator` (Mục 4.6 báo cáo)
1. **Gộp sản lượng & Quay vòng:** Duyệt các bản ghi đã duyệt của hợp đồng trong kỳ (bao gồm công tơ cũ nếu đổi giữa kỳ): `hieuCS = (csMoi >= csCu) ? (csMoi - csCu) : ((10^k - csCu) + csMoi)`; cộng `ROUND(hieuCS * HSN)`.
2. **Tách kỳ đổi giá:** Giao khoảng `[Ky.TuNgay .. Ky.DenNgay]` với các `PhienBanBieuGia` hiệu lực; đoạn cuối nhận phần dư `slConLai` để tổng kWh các đoạn bằng `tongSL`; tính `tyLeNgay = doan.SoNgay / SoNgayCuaThangChuan`.
3. **Phân bổ đa mục đích & Áp giá:** Phân bổ `slDoan` theo `%` mục đích; gọi `TinhLuyTienBacThang(slMD, bacGia, SoHo, tyLeNgay)` cho Sinh hoạt, `TinhBaKhungGio(BT, TD, CD)` cho SX/KD, hoặc `slMD * DonGiaPhang` cho HCSN.
4. **Truy thu & VAT:** Cộng truy thu, trừ thoái hoàn; `tienVAT = ROUND_AWAY_FROM_ZERO(tienTruocThue * ThueSuatVAT / 100)`.

---

## 6. Thiết kế Giao diện UI/UX & Mẫu Hóa đơn điện tử

- **Bảng màu nhận diện EVN:** Xanh dương đậm `#0B3D91` (chủ đạo), Vàng cam năng lượng `#D97706` (cảnh báo phúc tra), Xanh ngọc `#0F766E` (hợp lệ/đã thu), Đỏ `#B91C1C` (quá hạn/cắt điện). Giữ tùy chọn chuyển đổi theme sẵn có cho người dùng Desktop.
- **Bố cục các màn hình chính (8 mục RBAC trong WebUI `v5.0.10`):**
  - `00. Tổng quan`: 4 thẻ KPI (Tổng KH, Sản lượng kỳ, Doanh thu, Tỷ lệ thu), biểu đồ cột nhiều kỳ, bảng cảnh báo ưu tiên (`±30%`, quá hạn `>15` ngày, đổi công tơ, mất tín hiệu AMR).
  - `01. Khách hàng & công tơ`: Hồ sơ `PE0100xxxx`, CCCD/MST, TBA/Tuyến, $N_{\text{hộ}}$, bảng tỷ lệ đa mục đích `100%`, tạo đồng bộ tài khoản `Customer` gắn 1-1 (riêng `Admin` có thể xem/sao chép/đổi mật khẩu ngay trên hồ sơ khách hàng), đổi công tơ giữa kỳ, cảnh báo hạn kiểm định & xóa cascade an toàn.
  - `02. Ghi điện theo kỳ`: Chọn tuyến/kỳ, nhập chỉ số tổng hoặc `BT/CĐ/TĐ`, đồng bộ AMR, **Quét ảnh OCR**, nhập CSV, danh sách cảnh báo `±30%` & Phiếu phúc tra bắt buộc duyệt trước khi tính tiền.
  - `03. Biểu giá bậc thang`: Quản lý QĐ `2892/QĐ-BCT`, `1279/QĐ-BCT`, VAT `8%`, mô phỏng tính thử, phê duyệt kích hoạt.
  - `04. Hóa đơn & thu tiền`: Tính nháp → Phát hành & xem trước/in HĐĐT, thanh toán trực tuyến **VietQR TPBank (`10007032005`)** + tự động xác thực **SePay** (polling 5 giây / kiểm tra ngay) cho tài khoản `Customer` và thu quầy.
  - `05. Nghiệp vụ ProMax`: Hợp đồng đa mục đích, đồng bộ AMR & phúc tra `±30%`, phát hành HĐĐT NĐ 123 (mã CQT, Retry `CHO_CAP_MA`), điều chỉnh/thay thế, VietQR + Webhook, đối soát sao kê & lệnh ngừng/tái lập điện (`>15` ngày / `<=24h`).
  - `06. Báo cáo đối chiếu`: Sản lượng, Doanh thu, **Thuế GTGT**, **Tuổi nợ quá hạn**, xuất CSV.
  - `07. Tài khoản & Nhật ký`: 6 vai trò RBAC (gắn kết 1-1 khách hàng), **xem/sao chép/đổi mật khẩu cho Admin** (tìm kiếm & lọc vai trò), **Cấu hình SePay** (API Token / Webhook Key / Test kết nối), tra cứu Audit Log JSON trước–sau.
  - **Đăng nhập & Sidebar:** Đã bỏ điền nhanh tài khoản mẫu ở `LoginView` và hiển thị hotline hỗ trợ khách hàng **`0346 902 527`** ở màn hình đăng nhập, Sidebar và `/portal`.
  - **Cổng KH `/portal`:** Thẻ hóa đơn kỳ hiện tại, biểu đồ 6–12 tháng, tải PDF/XML, VietQR thanh toán, ước tính tiền điện 5 bậc, gửi khiếu nại/đăng ký cấp điện.
  - **Mẫu in HĐĐT A4 (`InvoicePrintPreviewWindow`):** Mẫu số/Ký hiệu `1C26TĐL`, Số HĐ 8 số, Mã CQT 32 ký tự, bảng kê chi tiết 5 bậc/3 giá, VAT `8%`, số tiền bằng chữ, khung Chữ ký số `Signature Valid` (GMT+7) và mã VietQR TPBank.
