# Biên bản Nghiệm thu & Truy vết Yêu cầu – Electricity bill ProMax (`DienChiNhanh v5.0.12`)

## Bản v5.0.12 ngày 19/12/2026

- `npm.cmd run build` chạy thành công với WebUI 5.0.12. Giao diện đã được đóng gói lại trong tài nguyên Desktop.
- `dotnet build DienChiNhanh.sln -c Release` dùng bộ gói cục bộ với SDK 10.0.404, 0 lỗi và 0 cảnh báo. Bước này không kiểm tra lại cảnh báo NuGet qua mạng.
- `dotnet test DienChiNhanh.sln -c Release --no-build` trên `.\SQLEXPRESS` đạt 126/126 ca trong 46 giây, không bỏ qua ca nào. Kết quả cục bộ lưu tại `N1/TestResults/v5.0.12.trx`.
- Xem [hướng dẫn chuyển phiên bản](phat-hanh.md) để cấu hình SQL Server, đăng nhập cổng khách hàng và xác thực thanh toán. Chưa thử giao dịch thật hoặc thao tác giao diện WPF trên bản này.

## Lịch sử nghiệm thu

> **Nguyên tắc trung thực:** Tài liệu này ghi nhận kết quả kiểm thử tự động thực tế chạy tại phiên bản **`v5.0.11`** trên SQL Server `.\SQLEXPRESS` (`.NET 10.0.404`), cùng các hạng mục nâng cấp từ `v5.0.1` đến `v5.0.11` và checklist thao tác UI thủ công trên Windows ở Phần 3.

---

## Phần 1. Kết quả kiểm thử đã quan sát (`v5.0.11`)

| Lệnh đã chạy (`.NET 10.0.404` + `.\SQLEXPRESS`) | Kết quả quan sát thực tế |
|---|---|
| `npm run build` (`tsc -b && vite build` tại `DienChiNhanh.WebUI`) | Thoát mã `0`, sinh `src/DienChiNhanh.Desktop/Assets/webui/index.html` (`630.43 kB`, `gzip: 150.63 kB`, `3.42 s`) |
| `dotnet build DienChiNhanh.sln -c Release` | `Build succeeded. 0 Error(s), 4 Warning(s)` *(chỉ gồm cảnh báo NuGet `NU1903` ở gói trung gian `Microsoft.Bcl.Cryptography 10.0.2`)* (`17.49 s`) |
| `dotnet test DienChiNhanh.sln -c Release --no-build --verbosity minimal` | **`Total: 96, Passed: 96, Failed: 0, Skipped: 0`** (`57 s`) |
| Kiểm tra CSDL test tạm sau chạy (`sqlcmd -S ".\SQLEXPRESS" -E`) | `(0 rows affected)` – không còn tồn đọng `DienChiNhanh_Test_*` |

### 1.1. Các hạng mục bổ sung & nâng cấp sau mốc `v5.0.0` (`v5.0.1` → `v5.0.11`)
- **`v5.0.1`:** Nhúng sẵn cấu hình kết nối mặc định trong `DatabaseConfig.cs` để bản phát hành chạy ngay trên máy sạch; đồng bộ GitHub Releases & Auto-update 1-Click với kho `myphan247377-sudo/CHINHANHDIEN`.
- **`v5.0.2`:** Hỗ trợ xóa vĩnh viễn khách hàng kèm dữ liệu liên quan (`DeleteMeterAsync(..., forceCascade)` và `?force=true` trên API).
- **`v5.0.3`–`v5.0.4`:** Ràng buộc tài khoản `Customer` gắn 1-1 với hộ đang cấp điện (`IsActive = true`), tạo đồng bộ tài khoản ngay khi thêm hộ mới, cô lập hóa đơn/bản in theo `onlyCustomerId`, loại bỏ hóa đơn `Draft`/`PendingTaxCode`/`Adjusted` khỏi báo cáo & cổng KH.
- **`v5.0.5`:** Thanh toán trực tuyến **VietQR động TPBank (`10007032005`)** cho tài khoản `Customer`, đồng bộ thương hiệu `Electricity bill ProMax`, giới hạn xem/sửa cấu hình SQL Server chỉ dành cho `Admin`, và gỡ bỏ hoàn toàn chức năng Trợ lý AI Insights (giữ nguyên `MeterOcrService` OCR công tơ).
- **`v5.0.6`:** Tích hợp **tự động xác thực giao dịch ngân hàng qua SePay** (`SePayConfig`, `SePayVerificationService`) hỗ trợ cả **SePay API polling** (`POST /api/v1/payments/verify-sepay`) và **SePay Webhook** (`POST /api/v1/payments/sepay-webhook`, header `Authorization: Apikey ...`), tự gạch nợ idempotent (`SEPAY-...`), hủy lệnh cắt điện chờ xử lý, phát lệnh tái lập cấp điện và tab **Cấu hình SePay** cho `Admin`.
- **`v5.0.7`:** Đồng bộ toàn bộ tài liệu dự án (`README.md`, `AGENTS.md`, `BAT-DAU.md`, `PROMPT-TRIEN-KHAI.md`, `docs/*.md`, `wpf-desktop/SKILL.md`), cập nhật chuỗi phiên bản & thông báo OCR trong mã nguồn, build lại `WebUI` nhúng và phát hành tag `v5.0.7`.
- **`v5.0.8`:** Bỏ phần **Điền nhanh tài khoản mẫu** ở `LoginView`; thêm hotline hỗ trợ khách hàng **`0346 902 527`** trên `LoginView`, `Sidebar` và `/portal`; bổ sung `PasswordProtector` (AES-256-GCM) + cột `AppUsers.EncryptedPassword` (migration `AddEncryptedPasswordToAppUser`) cho phép riêng **Admin xem, sao chép và đổi mật khẩu** của cả khách hàng lẫn các tài khoản khác tại `AdminView` và `CustomersView` (chặn `403` với các vai trò khác, không trả mật khẩu khi đăng nhập).
- **`v5.0.9`:** Tự động khởi tạo `ElectricityContract` (`ContractPurpose = 100%`) ngay khi đăng ký khách hàng mới (kèm CCCD/MST, SĐT, Email, Số hộ dùng chung); bổ sung bộ sinh tài liệu thuần .NET `ContractDocumentGenerator`, xuất Word `.docx` (OOXML) / `.doc`, xuất `.pdf` khổ A4 qua `WebView2.PrintToPdfAsync`, xuất **Hợp đồng điện tử** (`.html` kèm chữ ký số SHA-256 + QR SVG và `.xml`), 5 endpoint REST `/api/v1/contracts/{customerId}/*`, hộp thoại `ContractExportModal` tự bật khi tạo khách hàng mới và nút **Hợp đồng của tôi** cho tài khoản `Customer`; đồng thời sửa 4 lỗi logic (`InvoiceService` tính đủ $N_{\text{hộ}}$/đa mục đích/3 giá, `ReadingService` áp `HSN` & cảnh báo `±30%`/`0 kWh`, lọc `Draft`/`PendingTaxCode`/`Adjusted` khỏi `/portal` & `/api/public/lookup`, và chặn tài khoản `Customer` xem nháp trong `InvoiceService`) (`92/92` tests xanh).
- **`v5.0.10`:** Giới hạn `Số điện thoại` chỉ nhập chữ số và tối đa 10 chữ số trên cả UI (`CustomersView.tsx`, `/portal` `PortalHtml.cs`) lẫn backend (`CustomerMeterService`, `CustomerPortalService`); nâng cấp **Mục 5 (`Nghiệp vụ Electricity bill ProMax`)** hỗ trợ chọn hợp đồng đã ký, hiển thị trạng thái `ĐÃ KÝ XÁC THỰC`, xem chi tiết & xuất trực tiếp `.docx`/`.doc`/`.pdf` đã ký; bổ sung nút **Xóa** trực tiếp trên từng dòng tài khoản dưới quyền tại **Mục 07 (`Tài khoản & Nhật ký`)**; và tại quyền **Khách hàng**, thêm **pop-up `Thanh toán thành công!`** (chỉ đóng khi bấm nút `OK`), tab **Lịch sử đã thanh toán** qua nhiều kỳ và bộ sinh **Giấy xác nhận thanh toán tiền điện** xuất `.pdf` (`PaymentReceiptGenerator`, `/api/invoices/paid-history`, `/api/v1/payments/{id}/receipt-html`, RPC `payments.exportReceiptPdf`) (`96/96` tests xanh).
- **`v5.0.11`:** Đồng bộ toàn bộ địa chỉ chi nhánh / đơn vị bán điện / phần mềm thành **`FBU Hà Nội-31-DVH`** trên chứng từ Giấy xác nhận thanh toán PDF (`PaymentReceiptGenerator`), Hợp đồng `.docx`/`.doc`/`.html`/`.pdf`/`.xml` (`ContractDocumentData`, `ContractDocumentBuilder`), bản in & XML HĐĐT (`EInvoiceService`, `InvoiceDocumentBuilder`), cổng web `/portal` (`PortalHtml`) và chân thanh bên (`Sidebar.tsx`) (`96/96` tests xanh).

---

## Phần 2. Ma trận Truy vết & Nghiệm thu theo `N1.docx` (Giai đoạn 5)

### 2.1. Truy vết 18 Yêu cầu chức năng (`FR-01` → `FR-18`)
| Mã FR | Tên yêu cầu | Hiện thực kỹ thuật `v5.0.11` | Trạng thái |
|---|---|---|---|
| `FR-01` | Quản lý hồ sơ KH (`PE...`, CCCD/MST, SĐT, Email, xóa mềm) | `Customer` + `CustomerCategory` + `CustomerMeterService` + `/api/v1/customers` + `CustomersView` | **Đạt** |
| `FR-02` | Quản lý HĐMBĐ & số hộ dùng chung ($N_{\text{hộ}} \ge 1$) | `ElectricityContract` + `ContractService` + `CK_ElectricityContracts_HouseholdCount` + `Stage5OperationsView` | **Đạt** |
| `FR-03` | Áp tỷ lệ đa mục đích sử dụng (tổng `= 100%`) | `ContractPurpose` + `ContractService.SaveContractAsync` + `TariffCalculator.CalculateAdvanced` | **Đạt** |
| `FR-04` | Quản lý công tơ & cảnh báo hạn kiểm định (`<30` ngày) | `Meter` (`DialDigits`, `Multiplier`, `CalibrationDueDate`, `IsAmr`) + `/api/v1/meters/expiring` | **Đạt** |
| `FR-05` | Treo tháo & thay công tơ giữa kỳ (gộp đoạn, niêm chì) | `MeterReplacement` + `CustomerMeterService.ReplaceMeterAsync` + `CarryoverKwh` | **Đạt** |
| `FR-06` | Đồng bộ chỉ số đo xa AMR/AMI | `InspectionService.SyncAmrReadingsAsync` + `POST /api/v1/readings/sync-amr` + nút AMR | **Đạt** |
| `FR-07` | Ghi chỉ số kèm ảnh chụp OCR & nhập lô CSV/Batch | `MeterOcrService` + `InspectionService.SyncOfflineBatchAsync` + `POST /api/v1/readings/batch` | **Đạt** |
| `FR-08` | Cảnh báo `±30%` / `SL=0` / giảm & Phiếu phúc tra chặn tính tiền | `sp_PhatHienBatThuongChiSo` + `InspectionTicket` + `InvoiceService` & `EInvoiceService` chặn khi `AnomalyWarning` | **Đạt** |
| `FR-09` | Quản lý biểu giá động (`2892/QĐ-BCT` 5 bậc, `1279/QĐ-BCT` 6 bậc, `963/QĐ-BCT` 3 giá, VAT 8%) | Seed đủ `1279/QĐ-BCT` & `2892/QĐ-BCT` + `TariffGroup` + `/api/v1/tariffs/versions` | **Đạt** |
| `FR-10` | Tính tiền chính xác & 5 ngoại lệ (quay vòng, đa hộ, Pro-rata, tách kỳ, đa MĐ) | `TariffCalculator` (`CalculateConsumption`, `CalculateResidentialTiered`, `CalculateThreeTimeSlot`, `CalculateFlatRate`, `CalculateAdvanced`) | **Đạt** |
| `FR-11` | Ký số XML NĐ 123 & cấp mã CQT (hỗ trợ `CHO_CAP_MA` + Retry) | `EInvoiceService` (`PublishEInvoicesAsync`, `RetryPendingTaxCodesAsync`, `<MCCQT>`, `InvoiceDocumentBuilder`) | **Đạt** |
| `FR-12` | Điều chỉnh / thay thế HĐĐT sai sót | `EInvoiceService.CreateAdjustmentInvoiceAsync` + `POST /api/v1/invoices/{id}/adjust` | **Đạt** |
| `FR-13` | Thu tại quầy & VietQR Webhook (`HMAC-SHA256`, Idempotency) | `VietQrPaymentService` + `HmacHelper` + `UX_ThanhToan_Ref` + `/api/v1/payments/{create-qr,webhook,counter}` | **Đạt** |
| `FR-14` | Đối soát sao kê ngân hàng cuối ngày | `VietQrPaymentService.ReconcileBankStatementAsync` + `POST /api/v1/payments/reconcile` | **Đạt** |
| `FR-15` | Nhắc nợ (5/10 ngày) & Lệnh ngừng (`>15` ngày) / tái lập (`<=24h`) | `DebtCutoffService` (`ScanOverdueAndRemindAsync`, `ProposeCutoffAsync`, `Approve`, `Execute`, `ExecuteReconnect`) | **Đạt** |
| `FR-16` | Thông báo đa kênh & Cổng KH `/portal` (biểu đồ, VietQR, ước tính 5 bậc) | `NotificationLog` + `CustomerPortalService` + `PortalHtml.cs` + `/api/v1/portal/*` | **Đạt** |
| `FR-17` | Báo cáo Dashboard, Doanh thu, VAT, Tuổi nợ | `DashboardService` + `CustomerPortalService.GetVatAndDebtAgingReportAsync` + `ReportsView` | **Đạt** |
| `FR-18` | Phân quyền 6 vai trò RBAC, Lockout 423, Audit Log trước–sau | `UserRole` (`Admin`..`Customer`) + `AuthService` (lockout 5 lần -> `423`) + `AuditService.LogWithDiffAsync` | **Đạt** |

### 2.2. Bộ 20 Ca kiểm thử chuẩn theo Bảng 5.1 báo cáo `N1.docx`
| Mã TC | UC | Kịch bản kiểm thử | Kiểm thử tự động xác nhận (`v5.0.11`) | Trạng thái |
|---|---|---|---|---|
| `TC01` | `UC01` | Sai mật khẩu 5 lần liên tiếp | `Stage5WorkflowAndApiTests.TC01_LoginLockout_FiveWrongAttemptsReturns423_AndRefreshTokenWorks` (`423` + AuditLog + Refresh) | **Đạt** |
| `TC02` | `UC01` | Kiểm tra phân quyền RBAC chéo | `Stage5WorkflowAndApiTests.TC02_RbacMatrix_EnforcesSixRolesAcrossV1Endpoints` (`403` / `200`) | **Đạt** |
| `TC03` | `UC06` | HĐ đa mục đích tổng `% ≠ 100%` | `Stage5TariffAndSchemaTests.TC03_Core_*` & `Stage5WorkflowAndApiTests.TC03_MultiPurposeContract_Requires100PercentSum` | **Đạt** |
| `TC04` | `UC05` | Đồng bộ lô chỉ số không trùng | `Stage5WorkflowAndApiTests.TC04_And_TC20_OfflineBatchSync_IsIdempotentFast_AndSqlInjectionSafe` | **Đạt** |
| `TC05` | `UC05` | Chỉ số mới `<` cũ (không quay vòng) | `Stage5TariffAndSchemaTests.TC05_DecreasingIndexWithoutRollover_ThrowsDomainValidation` | **Đạt** |
| `TC06` | `UC07` | Cảnh báo bất thường tăng `>= +30%` | `Stage5WorkflowAndApiTests.TC06_And_TC07_AnomalyOver30Percent_BlocksBillingUntilInspectedAndApproved` + SP `sp_PhatHienBatThuongChiSo` | **Đạt** |
| `TC07` | `UC07` | Chốt duyệt chỉ số sau phúc tra | `Stage5WorkflowAndApiTests.TC06_And_TC07_AnomalyOver30Percent_BlocksBillingUntilInspectedAndApproved` | **Đạt** |
| `TC08` | `UC14` | Sinh hoạt 5 bậc – 1 hộ (`VD1` – `PE01001289`) | `Stage5TariffAndSchemaTests.TC08_VD1_Residential5Tier_1Household_350Kwh_Matches921348` (`921.348 đ`) | **Đạt** |
| `TC09` | `UC14` | Sinh hoạt 5 bậc – 2 hộ (`VD2` – `PE01001290`) | `Stage5TariffAndSchemaTests.TC09_VD2_Residential5Tier_2Households_480Kwh_Matches1155082` (`1.155.082 đ`) | **Đạt** |
| `TC10` | `UC14` | Sinh hoạt kỳ lẻ 15/30 ngày (Pro-rata) | `Stage5TariffAndSchemaTests.TC10_ResidentialProRata_15Of30Days_210Kwh_Matches576137` (`576.137 đ`) | **Đạt** |
| `TC11` | `UC14` | Hộ tiêu thụ `0 kWh` | `Stage5TariffAndSchemaTests.TC11_ResidentialZeroKwh_ReturnsZeroWithoutError` (`0 đ`) | **Đạt** |
| `TC12` | `UC14` | Quay vòng 5 số + Thay CT giữa kỳ (`VD4`) | `Stage5TariffAndSchemaTests.TC12_VD4_Rollover5DigitsPlusMeterReplacement_450Kwh_Matches1264248` (`1.264.248 đ`) | **Đạt** |
| `TC13` | `UC14` | Tách kỳ đổi giá `1279/QĐ-BCT` → `2892/QĐ-BCT` (`VD5`) | `Stage5TariffAndSchemaTests.TC13_VD5_MidPeriodTariffSplit_Qd1279ToQd2892_465Kwh_Matches1355141` (`1.355.141 đ`) | **Đạt** |
| `TC14` | `UC14` | Kinh doanh hạ áp 3 khung giờ (`VD3` – `PE01001295`) | `Stage5TariffAndSchemaTests.TC14_VD3_BusinessLowVoltageThreeTimeSlots_Matches6443496` (`6.443.496 đ`) | **Đạt** |
| `TC15` | `UC14` | Cổng Thuế mất kết nối khi ký số (`CHO_CAP_MA` + Retry) | `Stage5WorkflowAndApiTests.TC15_To_TC18_EInvoiceTaxRetry_NoDuplicateOriginal_VietQrWebhookAndReconcile` (`<MCCQT>`) | **Đạt** |
| `TC16` | `UC14` | Chống xuất trùng hóa đơn gốc cùng kỳ (`UX_HoaDon_Goc`) | `Stage5WorkflowAndApiTests.TC15_To_TC18_EInvoiceTaxRetry_NoDuplicateOriginal_VietQrWebhookAndReconcile` | **Đạt** |
| `TC17` | `UC04` | Webhook VietQR hợp lệ gạch nợ (HMAC-SHA256) | `Stage5WorkflowAndApiTests.TC15_To_TC18_EInvoiceTaxRetry_NoDuplicateOriginal_VietQrWebhookAndReconcile` (`200` / `401`) | **Đạt** |
| `TC18` | `UC04` | Webhook gửi trùng lần 2 (`409` Idempotency) + Đối soát | `Stage5WorkflowAndApiTests.TC15_To_TC18_EInvoiceTaxRetry_NoDuplicateOriginal_VietQrWebhookAndReconcile` (`409` + Reconcile) | **Đạt** |
| `TC19` | `UC09` | Tự hủy lệnh cắt điện khi KH vừa nộp VietQR | `Stage5WorkflowAndApiTests.TC19_CutoffOrder_AutoCancelsWhenPaidViaVietQr_AndPortalEndpointsWork` | **Đạt** |
| `TC20` | `NFR` | Hiệu năng xử lý lô 10+ hộ (<5s) & chống SQLi | `Stage5WorkflowAndApiTests.TC04_And_TC20_OfflineBatchSync_IsIdempotentFast_AndSqlInjectionSafe` | **Đạt** |

---

## Phần 3. Checklist kiểm tra trực quan thủ công trên Windows (`v5.0.11`)
1. Khởi chạy `artifacts/release/DienChiNhanh.Desktop.exe` ở cả chế độ `DirectSql` và `ApiServer + SignalR` (khi chạy `DienChiNhanh.Api.exe`); xác nhận màn hình đăng nhập không còn phần điền nhanh tài khoản mẫu, hiển thị số hỗ trợ **`0346 902 527`** và chỉ tài khoản `Admin` mới thấy thông tin máy chủ / cấu hình SQL Server.
2. Đăng nhập bằng `admin`, kiểm tra trong `07 · Tài khoản & Nhật ký` và `01 · Khách hàng & công tơ`: xem/ẩn/sao chép mật khẩu hiện tại và đổi mật khẩu tài khoản khách hàng (`khachhang`) lẫn nhân viên, sau đó thử đăng nhập lại bằng mật khẩu mới.
3. Trong tab **Nghiệp vụ ProMax**, kiểm tra tạo hợp đồng đa mục đích (100%), đồng bộ AMR, phúc tra chỉ số bất thường `±30%`, phát hành HĐĐT NĐ 123 (thử giả lập CQT timeout -> Retry) và quét/phê duyệt lệnh cắt điện.
4. Mở cửa sổ xem trước & in HĐĐT A4 (`1C26TĐL`, `Mã CQT`, số tiền bằng chữ, chữ ký số, VietQR TPBank) bằng `Microsoft Print to PDF`.
5. Đăng nhập bằng tài khoản `khachhang` (gắn 1-1 với `PE01001289`), kiểm tra thanh toán **VietQR TPBank** kèm tự động kiểm tra giao dịch **SePay** (polling 5 giây / nút **Kiểm tra giao dịch ngay**) và cấu hình SePay trong tab `07 · Tài khoản & Nhật ký` (Admin).
6. Truy cập `http://localhost:5088/portal`: đăng nhập bằng tài khoản của hộ `PE01001289`, xem biểu đồ sản lượng, ước tính 5 bậc `2892/QĐ-BCT`, tải XML/bản thể hiện A4, tạo VietQR và kiểm tra giao dịch SePay và gửi yêu cầu trực tuyến.

## Đợt kiểm thử bổ sung ngày 19/12/2026

Mã nguồn và hai chương trình Windows giữ phiên bản 5.0.11. Bộ hồi quy trong solution có 96 ca gốc đã cập nhật theo quy tắc mới và 30 ca trong `BillingSafetyTests.cs`.

| Hạng mục | Kết quả quan sát |
|---|---|
| `npm.cmd run build` trong WebUI | TypeScript và Vite đạt. Tệp giao diện nhúng 630,87 kB. |
| `dotnet build DienChiNhanh.sln -c Release` với nguồn NuGet cục bộ, SDK 10.0.404 | Thành công. Lần build cuối 0 lỗi, 0 cảnh báo. Lần build trước dùng dữ liệu khôi phục cũ có cảnh báo NU1903 cho Microsoft.Bcl.Cryptography 10.0.2. Build ngoại tuyến không xác nhận cảnh báo đã được xử lý. |
| `dotnet test DienChiNhanh.sln -c Release --no-build` trên `.\SQLEXPRESS` | 126 đạt, 0 thất bại, 0 bỏ qua. Kết quả tại `N1/TestResults/regression.trx`. |
| Bộ độc lập `audit-2026-12-17/Audit.csproj` giữ nguyên | Lần chạy trong lúc sửa đạt 23/26. Ba ca cắt điện bị chặn ngay khi tạo đề xuất trên hóa đơn chưa quá hạn. Trong solution, dùng ngày đến hạn quá khứ, phê duyệt và thời điểm thông báo phù hợp để kiểm tra cả từ chối lẫn thực thi. |
| `dotnet publish` riêng Desktop và API | Self-contained win-x64, cả hai đạt FileVersion 5.0.11.0. SHA-256 trong `artifacts/release` khớp tệp publish. Không phát hành tệp cấu hình Local. |
| Chạy `artifacts/release/DienChiNhanh.Api.exe` trên loopback với CSDL tạm | Health báo kết nối SQL thành công. GET /portal trả 200. Đăng nhập tài khoản khách hàng, tra cứu đúng hộ và đăng xuất thành công. Sau khi dừng API còn 0 CSDL thử nghiệm. |
| Kiểm tra trực quan và kết nối bên ngoài | Chưa thao tác trực tiếp WPF/WebView2, in chứng từ hoặc chuyển tiền thật. Kiểm thử giao dịch dùng dữ liệu giả lập trong môi trường kiểm thử. |

Phạm vi sửa áp dụng cho nghiệp vụ xử lý từ bản này. Không tự sửa lại hóa đơn hoặc khoản thu lịch sử. Các khoản đã thu cần hoàn tiền hoặc thay đổi tổng tiền khi thay thế phải được đối soát riêng.
