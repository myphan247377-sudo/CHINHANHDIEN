# Biên bản Nghiệm thu & Truy vết Yêu cầu – Electricity bill ProMax (`DienChiNhanh v5.0.0`)

> **Nguyên tắc trung thực:** Tài liệu này ghi nhận kết quả kiểm thử tự động & đóng gói thực tế chạy sau khi hoàn tất trọn vẹn Giai đoạn 5 (`GĐ5.0` → `GĐ5.6` – `v5.0.0`) trên SQL Server `.\SQLEXPRESS`. Phần 3 là checklist thao tác UI thủ công dành cho người dùng kiểm tra trực quan trên Windows.

---

## Phần 1. Kết quả kiểm thử & đóng gói đã quan sát (`v5.0.0`)

| Lệnh đã chạy (`.NET 10.0.404` + Node `v24.15.0` + `.\SQLEXPRESS`) | Kết quả quan sát thực tế |
|---|---|
| `npm run build` (`tsc -b && vite build` trong `build-release.ps1`) | Thoát mã `0`, sinh `src/DienChiNhanh.Desktop/Assets/webui/index.html` (`565.39 kB`, `gzip: 138.78 kB`) |
| `dotnet build DienChiNhanh.sln -c Release` | `Build succeeded. 0 Warning(s), 0 Error(s)` |
| `dotnet test DienChiNhanh.sln -c Release --no-build --verbosity normal` | **`Total: 73, Passed: 73, Failed: 0, Skipped: 0`** (`21.2719 Seconds`) |
| `build-release.ps1` (`artifacts/release/`) | `DienChiNhanh.Desktop.exe` (`72.566.365` bytes, SHA-256 `aff70dba2616bc78b09d509a008f6322910dbabd26252cee16f979ba4ea46311`), `DienChiNhanh.Api.exe` (`57.267.787` bytes, SHA-256 `573cceb5665ce6df68ed9ea72e0f70667e0bba22a3cf7fdab9d834f89d597ab6`), `SHA256SUMS.txt` (`180` bytes) |
| Kiểm tra CSDL test tạm sau chạy (`sqlcmd`) | `(0 rows affected)` – không còn tồn đọng `DienChiNhanh_Test_*` |

---

## Phần 2. Ma trận Truy vết & Nghiệm thu theo `N1.docx` (Giai đoạn 5)

### 2.1. Truy vết 18 Yêu cầu chức năng (`FR-01` → `FR-18`)
| Mã FR | Tên yêu cầu | Hiện thực kỹ thuật `v5.0.0` | Trạng thái |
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
| Mã TC | UC | Kịch bản kiểm thử | Kiểm thử tự động xác nhận (`v5.0.0`) | Trạng thái |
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

## Phần 3. Checklist kiểm tra trực quan thủ công trên Windows (`v5.0.0`)
1. Khởi chạy `artifacts/release/DienChiNhanh.Desktop.exe` ở cả chế độ `DirectSql` và `ApiServer + SignalR` (khi chạy `DienChiNhanh.Api.exe`).
2. Đăng nhập thử cả 6 vai trò (`admin`, `giamdoc`, `nvkd01`, `ghidien`, `thungan`, `khachhang`), thử chủ đề **EVN Chính thức** và khóa tạm sau 5 lần nhập sai mật khẩu.
3. Trong tab **Nghiệp vụ ProMax**, kiểm tra tạo hợp đồng đa mục đích (100%), đồng bộ AMR, phúc tra chỉ số bất thường `±30%`, phát hành HĐĐT NĐ 123 (thử giả lập CQT timeout -> Retry) và quét/phê duyệt lệnh cắt điện.
4. Mở cửa sổ xem trước & in HĐĐT A4 (`1C26TĐL`, `Mã CQT`, số tiền bằng chữ, chữ ký số, VietQR) bằng `Microsoft Print to PDF`.
5. Truy cập `http://localhost:5088/portal`: tra cứu `PE01001289`, xem biểu đồ sản lượng, ước tính 5 bậc `2892/QĐ-BCT`, tải XML/bản thể hiện A4, giả lập thanh toán VietQR Webhook và gửi yêu cầu trực tuyến.
