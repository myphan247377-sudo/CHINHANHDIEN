# Nhật ký Tiến độ Triển khai – Điện Chi Nhánh

## Mốc M0 – Phân tích và Thiết kế
- **Trạng thái:** Hoàn thành
- **Quyết định kỹ thuật:**
  - Dùng ngôn ngữ tiếng Việt cho toàn bộ giao diện, thông báo lỗi, tài liệu phân tích/thiết kế; dùng tiếng Anh nhất quán cho tên lớp, thuộc tính, phương thức và test.
  - Ghi rõ giả định mô phỏng (không phỏng vấn chi nhánh thực tế; thuế 10% lưu theo basis points `1000/10000`; làm tròn `MidpointRounding.AwayFromZero`; một phiên bản biểu giá áp dụng trọn kỳ).
  - Thiết kế đầy đủ 9 thực thể (`Customer`, `Meter`, `BillingPeriod`, `MeterReading`, `TariffVersion`, `TariffTier`, `Invoice`, `InvoiceLine`, `Payment`) với khóa duy nhất và snapshot bất biến trên `Invoice` / `InvoiceLine`.
- **Tệp đã tạo:**
  - `docs/phan-tich.md`
  - `docs/thiet-ke.md`
- **Kiểm tra môi trường đầu phiên:**
  - Lệnh: `dotnet --list-sdks`, `dotnet new list wpf`, `dotnet tool list -g`
  - Kết quả: Máy có SDK `10.0.404` và `11.0.100`; mẫu `wpf` khả dụng; global `dotnet-ef` đang là `8.0.24` (sẽ cài local tool `dotnet-ef` nhánh `10.*` cùng `global.json` ở M1).
- **Bước tiếp theo:** Thực hiện M1 – Ghim SDK 10.0.404, tạo `DienChiNhanh.sln`, 4 project (`Core`, `Data`, `Desktop`, `Tests`), viết `TariffCalculator` và chạy unit test toàn bộ bảng chuẩn.

---

## Mốc M1 – Lõi có thể kiểm chứng
- **Trạng thái:** Hoàn thành
- **Quyết định kỹ thuật:**
  - Tạo `global.json` ghim `.NET SDK 10.0.404` (`rollForward: latestFeature`) và cài local tool `dotnet-ef` phiên bản `10.0.15` để đồng bộ nhánh EF Core 10.0.15 (`Microsoft.EntityFrameworkCore.Sqlite`, `Microsoft.EntityFrameworkCore.Design`).
  - Khởi tạo `DienChiNhanh.sln` (định dạng `.sln`) gồm 4 project: `DienChiNhanh.Core` (`net10.0`), `DienChiNhanh.Data` (`net10.0`), `DienChiNhanh.Desktop` (`net10.0-windows`, WPF + `CommunityToolkit.Mvvm` 8.4.2 + `Microsoft.Extensions.DependencyInjection`), `DienChiNhanh.Tests` (`net10.0`, xUnit).
  - `TariffCalculator.Calculate(int, TariffSpec)` là hàm thuần duy nhất, bỏ dòng 0 kWh, tính thuế một lần trên tổng trước thuế theo `MidpointRounding.AwayFromZero`.
- **Lệnh đã chạy và kết quả thực tế:**
  - `dotnet --version` → `10.0.404`
  - `dotnet tool install dotnet-ef --version 10.*` → Đã cài `dotnet-ef 10.0.15` vào `dotnet-tools.json`.
  - `dotnet build DienChiNhanh.sln` → `Build succeeded. 0 Warning(s), 0 Error(s)`.
  - `dotnet test DienChiNhanh.sln` → `Passed! - Failed: 0, Passed: 22, Skipped: 0, Total: 22` (gồm 9 ca `[Theory]` bảng chuẩn, kiểm tra chi tiết 125 kWh & 0 kWh, biểu giá lỗi, tiêu thụ âm và làm tròn `0,5`/`2,5` đồng).
- **Bước tiếp theo:** Thực hiện M2 – Hoàn thiện `AppDbContext`, chạy `dotnet ef migrations add InitialCreate`, viết `DatabaseInitializer` (seed biểu giá `01/01/2026` và `KH001` chưa có hóa đơn), viết `ReadingService` + `InvoiceService`, nối 2 màn hình WPF lõi (`Ghi điện`, `Hóa đơn & thu tiền`) và chạy test tích hợp SQLite thật.

---

## Mốc M2 – Một luồng chạy xuyên suốt
- **Trạng thái:** Hoàn thành
- **Quyết định kỹ thuật:**
  - Đường dẫn SQLite mặc định: `%LOCALAPPDATA%\DienChiNhanh\dien-chi-nhanh.db` (khởi tạo tự động ở lần chạy đầu qua `DatabaseInitializer.InitializeAsync`).
  - Migration `InitialCreate` lưu trong `src/DienChiNhanh.Data/Migrations`. Seed đúng một lần: biểu giá `01/01/2026` (`"Giá minh họa dùng cho đồ án"`, VAT `10%`), kỳ `01/2026` và 3 hộ (`KH001`, `KH002`, `KH003`) **chưa có chỉ số và hóa đơn** để demo `KH001`.
  - Mỗi thao tác service mở `AppDbContext` ngắn hạn qua `IDbContextFactory<AppDbContext>`. `InvoiceService.IssueAsync` chạy trong một transaction: ghi snapshot `Invoice` + `InvoiceLine` và khóa `MeterReading.Status = Issued`.
  - Màn hình `Ghi điện` và `Hóa đơn & thu tiền` dùng `CommunityToolkit.Mvvm`, hiển thị chỉ số cũ chỉ đọc bên cạnh ô chỉ số mới và kWh tính tức thời, chặn nhấn đôi khi `IsBusy = true`, yêu cầu xác nhận trước khi phát hành.
- **Lệnh đã chạy và kết quả thực tế:**
  - `dotnet ef migrations add InitialCreate --project src/DienChiNhanh.Data --startup-project src/DienChiNhanh.Data --output-dir Migrations` → Tạo migration thành công.
  - `dotnet build DienChiNhanh.sln` → `Build succeeded. 0 Warning(s), 0 Error(s)`.
  - `dotnet test DienChiNhanh.sln --no-build` → `Passed! - Failed: 0, Passed: 26, Skipped: 0, Total: 26` (gồm 22 unit test M1 + 4 test tích hợp SQLite thật M2 cho luồng `KH001`, phát hành trùng, rollback khi lỗi trước commit và seed idempotent).
  - Lệnh chạy app trên Windows: `dotnet run --project src/DienChiNhanh.Desktop`
- **Bước tiếp theo:** Thực hiện M3 – Viết `CustomerMeterService`, `TariffService`, `PaymentService`, `ReportService`; hoàn thiện 3 màn hình WPF còn lại + nút Thu tiền & Xem/In A4 (`PrintDialog`); bổ sung test tích hợp đầy đủ các ca biên.

---

## Mốc M3 – Hoàn thiện nghiệp vụ
- **Trạng thái:** Hoàn thành
- **Quyết định kỹ thuật:**
  - Bổ sung 4 use case service: `CustomerMeterService` (tìm kiếm, thêm/sửa, chặn trùng mã/sê-ri, ngừng sử dụng thay xóa), `TariffService` (tạo/sửa phiên bản biểu giá đầu tháng, khóa sửa khi đã có hóa đơn tham chiếu), `PaymentService` (thu đủ một lần kể cả `0 đ`, chặn thu trùng), `ReportService` (tổng hợp kWh, phải thu, đã thu, còn nợ và bộ lọc trạng thái).
  - Hoàn thiện cả 5 màn hình WPF (`Khách hàng & công tơ`, `Ghi điện`, `Biểu giá`, `Hóa đơn & thu tiền`, `Báo cáo`) và cửa sổ xem trước/in khổ A4 `InvoicePrintPreviewWindow` dùng `FlowDocument` + `PrintDialog`.
- **Lệnh đã chạy và kết quả thực tế:**
  - `dotnet build DienChiNhanh.sln` → `Build succeeded. 0 Warning(s), 0 Error(s)`.
  - `dotnet test DienChiNhanh.sln --no-build` → `Passed! - Failed: 0, Passed: 31, Skipped: 0, Total: 31` (22 unit test lõi tính tiền + 4 test tích hợp phát hành/snapshot/rollback + 5 test tích hợp thiếu kỳ, thiếu giá, thu trùng & 0 đ, đổi tên/biểu giá sau phát hành + 2 kỳ liên tiếp, báo cáo & ngừng sử dụng).
- **Bước tiếp theo:** Thực hiện M4 – Chạy restore/build/test cấu hình Release, publish `win-x64` self-contained vào `artifacts/publish`, soạn `README.md`, `docs/demo.md`, `docs/nghiem-thu.md` và tổng kết bàn giao.

---

## Mốc M4 – Bàn giao và Nghiệm thu
- **Trạng thái:** Hoàn thành (tự động build/test/publish đạt; thao tác GUI & in A4 tương tác được liệt kê rõ trong `docs/nghiem-thu.md` để kiểm tra thủ công trên Windows)
- **Lệnh đã chạy và kết quả thực tế:**
  - `dotnet restore DienChiNhanh.sln` → Thành công (exit code `0`)
  - `dotnet build DienChiNhanh.sln -c Release --no-restore` → `Build succeeded. 0 Warning(s), 0 Error(s)`
  - `dotnet test DienChiNhanh.sln -c Release --no-build --verbosity normal` → `Passed! - Failed: 0, Passed: 31, Skipped: 0, Total: 31` (`5,1757 s`)
  - `dotnet publish src/DienChiNhanh.Desktop/DienChiNhanh.Desktop.csproj -c Release -r win-x64 --self-contained true -o artifacts/publish` → Thành công, tạo `artifacts/publish/DienChiNhanh.Desktop.exe` (`162.304` bytes)
- **Tệp bàn giao đã tạo:**
  - `README.md`
  - `docs/demo.md` (kịch bản 5 phút, dàn ý 8 slide, phân công nhóm 4–6 người)
  - `docs/nghiem-thu.md` (truy vết yêu cầu → màn hình → test → kết quả + checklist thủ công Windows)
- **Bước tiếp theo:** Nhóm sinh viên chạy kiểm tra thủ công trực tiếp trên Windows theo 6 mục trong `docs/nghiem-thu.md` trước buổi bảo vệ.

---

## Sửa lỗi giao diện sau M4 – Màu chữ menu bên trái trùng nền
- **Vấn đề thực tế:** Khi chạy trên Windows, 5 nút điều hướng bên trái (trên nền `#0F172A`) không thấy chữ do implicit `<Style TargetType="TextBlock">` trong `App.xaml` đặt `Foreground="#0F172A"`, ghi đè `Foreground` của `TextBlock` sinh tự động bên trong `Button` (và ảnh hưởng tương tự tới `PrimaryButtonStyle`).
- **Cách khắc phục:**
  - Chuyển `Foreground="#0F172A"` và `FontSize="13"` lên `<Window>` trong [MainWindow.xaml](file:///e:/30.my/DienChiNhanh/src/DienChiNhanh.Desktop/MainWindow.xaml), bỏ implicit `<Style TargetType="TextBlock">` ở [App.xaml](file:///e:/30.my/DienChiNhanh/src/DienChiNhanh.Desktop/App.xaml) để chữ bên trong mọi `Button` kế thừa đúng `Foreground` của `Button`.
  - Bổ sung `ControlTemplate` cho `PrimaryButtonStyle`, `SecondaryButtonStyle` và `NavButtonStyle` (nền `#0F172A`, chữ `#F1F5F9`, hover `#1E293B`, mục đang chọn `#1D4ED8` + chữ trắng qua `EqualityMultiConverter`).
- **Lệnh đã chạy và kết quả thực tế:**
  - `dotnet build DienChiNhanh.sln -c Release` → `Build succeeded. 0 Warning(s), 0 Error(s)`
  - `dotnet test DienChiNhanh.sln -c Release --no-build` → `Passed! - Failed: 0, Passed: 31, Skipped: 0, Total: 31`
  - `dotnet publish src/DienChiNhanh.Desktop/DienChiNhanh.Desktop.csproj -c Release -r win-x64 --self-contained true -o artifacts/publish` → Cập nhật thành công `artifacts/publish/DienChiNhanh.Desktop.exe` (`162.304` bytes).


---

## Nâng cấp giao diện Lựa chọn B – WPF + WebView2 + React/Tailwind CSS & Single-File `.exe`
- **Trạng thái:** Hoàn thành
- **Quyết định kỹ thuật:**
  - Giữ nguyên toàn bộ `DienChiNhanh.Core`, `DienChiNhanh.Data`, `DienChiNhanh.Tests` (SQLite, nghiệp vụ, snapshot, in A4 `InvoicePrintPreviewWindow`) và thay lớp vỏ hiển thị bằng kiến trúc **WPF + Microsoft Edge WebView2 (`1.0.*`) + React 19 / TypeScript / Tailwind CSS v4** đóng gói tĩnh một tệp (`vite-plugin-singlefile`) nhúng trực tiếp làm `EmbeddedResource` (`DienChiNhanh.Desktop.Assets.webui.index.html`) bên trong tệp `.exe`.
  - Giao diện được thiết kế theo phong cách app hiện đại (Claude Desktop / Cursor): cửa sổ frameless (`WindowChrome`) có custom title bar kéo thả, nút thu gọn sidebar, `Ctrl+K` Command Palette, chuyển đổi Dark / Light Mode đồng bộ DWM Windows, bảng số liệu tabular-nums, toast notification và modal xác nhận thao tác.
  - Cầu nối JSON-RPC (`WebBridgeHandler` + `NativeWindowHelper`) giao tiếp qua `WebMessageReceived` / `PostWebMessageAsJson` và phục vụ tài nguyên nội bộ qua `https://app.dienchinhanh.local/*` (không mở cổng HTTP cục bộ).
  - Thêm biểu tượng ứng dụng `src/DienChiNhanh.Desktop/Assets/app.ico`, metadata sản phẩm trong `DienChiNhanh.Desktop.csproj`, xử lý ngoại lệ toàn cục ghi vào `%LOCALAPPDATA%\DienChiNhanh\logs\app.log`, và kịch bản đóng gói `build-exe.ps1` xuất duy nhất 1 tệp `artifacts/publish/DienChiNhanh.Desktop.exe` (`PublishSingleFile=true`, `IncludeNativeLibrariesForSelfExtract=true`, `EnableCompressionInSingleFile=true`).
- **Lệnh đã chạy và kết quả thực tế:**
  - `powershell -ExecutionPolicy Bypass -File ".\build-exe.ps1"` (bao gồm `tsc -b && vite build`, `dotnet build DienChiNhanh.sln -c Release`, `dotnet test DienChiNhanh.sln -c Release --no-build --verbosity normal`, và `dotnet publish ... -p:PublishSingleFile=true`)
    - WebUI: `../DienChiNhanh.Desktop/Assets/webui/index.html` (`358.21 kB`, `gzip: 97.31 kB`)
    - Build: `Build succeeded. 0 Warning(s), 0 Error(s)`
    - Test: `Total tests: 31, Passed: 31` (`2.9441 Seconds`)
    - Publish: Duy nhất `artifacts/publish/DienChiNhanh.Desktop.exe` (`68.851.002` bytes)
  - Khởi động thử `artifacts/publish/DienChiNhanh.Desktop.exe`: `ALIVE=True`, tạo được `MainWindowHandle` với tiêu đề `Điện Chi Nhánh – Quản lý & Tính tiền điện (Mô phỏng)` và không phát sinh lỗi trong `app.log`.


---

## Chuyển đổi cơ sở dữ liệu sang Microsoft SQL Server
- **Trạng thái:** Hoàn thành
- **Quyết định kỹ thuật:**
  - Thay `Microsoft.EntityFrameworkCore.Sqlite` bằng `Microsoft.EntityFrameworkCore.SqlServer` (`10.*`) trong `DienChiNhanh.Data.csproj`.
  - Tạo `DatabaseConfig` và `DynamicAppDbContextFactory` hỗ trợ nạp cấu hình theo thứ tự: biến môi trường `DIENCHINHANH_CONNECTION_STRING` → `%LOCALAPPDATA%\DienChiNhanh\db-config.json` → `appsettings.json` → mặc định `Server=.;Database=DienChiNhanh;Trusted_Connection=True;TrustServerCertificate=True;`.
  - Không bật `EnableRetryOnFailure()` vì `InvoiceService` và `PaymentService` dùng transaction tường minh (`BeginTransactionAsync`).
  - Xóa migration SQLite cũ, tạo lại migration SQL Server (`20261202014200_InitialCreate.cs`) và xuất tập lệnh idempotent `docs/sql-server-schema.sql`.
  - Chuyển `SqliteTestScope` thành `SqlServerTestScope` tạo DB tạm `DienChiNhanh_Test_*` trên SQL Server thật và dọn sạch bằng `EnsureDeletedAsync()` + `SqlConnection.ClearAllPools()`.
  - Bổ sung modal **Cấu hình SQL Server** (`DbSettingsModal.tsx` + RPC `db.getSettings`, `db.testConnection`, `db.saveSettings`) ngay trong ứng dụng để đổi máy chủ (`.\SQLEXPRESS`, `(localdb)\MSSQLLocalDB`, SQL Login) mà không cần biên dịch lại `.exe`.
- **Lệnh đã chạy và kết quả thực tế:**
  - `dotnet ef migrations add InitialCreate --project src/DienChiNhanh.Data --startup-project src/DienChiNhanh.Data --output-dir Migrations` → Tạo migration SQL Server thành công (`20261202014200_InitialCreate.cs`).
  - `dotnet ef migrations script --idempotent ... --output docs/sql-server-schema.sql` → Xuất kịch bản T-SQL thành công.
  - `powershell -ExecutionPolicy Bypass -File ".\build-exe.ps1"` →
    - WebUI: `../DienChiNhanh.Desktop/Assets/webui/index.html` (`369.08 kB`, `gzip: 99.18 kB`)
    - Build: `Build succeeded. 0 Warning(s), 0 Error(s)`
    - Test (SQL Server thật): `Total tests: 31, Passed: 31` (`4.9408 Seconds`)
    - Publish: Duy nhất `artifacts/publish/DienChiNhanh.Desktop.exe` (`72.125.683` bytes)
  - Khởi động thử `DienChiNhanh.Desktop.exe` và đối chiếu trực tiếp bằng `sqlcmd -S localhost -E -d DienChiNhanh`:
    - Ứng dụng chạy ổn định (`ALIVE=True`, không có lỗi trong `app.log`).
    - SQL Server tự tạo database `DienChiNhanh` với đủ 10 bảng (9 bảng nghiệp vụ + `__EFMigrationsHistory`), 3 hộ mẫu (`KH001`, `KH002`, `KH003`), 1 biểu giá (`2026-01-01`) và không còn database `DienChiNhanh_Test_*` tồn đọng.


---

## Tối ưu kết nối Cloud SQL Server (Azure SQL / Somee / VPS)
- **Trạng thái:** Hoàn thành
- **Quyết định kỹ thuật:**
  - Tăng `ConnectTimeout = 25` trong [DatabaseConfig.cs](file:///E:/30.my/DienChiNhanh/src/DienChiNhanh.Data/DatabaseConfig.cs) để tương thích độ trễ đánh thức máy chủ Cloud (Azure SQL Serverless / Somee).
  - Cập nhật `TestServerConnectionAsync` trong [DatabaseInitializer.cs](file:///E:/30.my/DienChiNhanh/src/DienChiNhanh.Data/DatabaseInitializer.cs): kết nối trực tiếp vào CSDL đích trước (không đòi hỏi quyền truy cập `master` trên các dịch vụ Cloud), chỉ lùi về `master` khi gặp mã lỗi `4060` (CSDL chưa tồn tại trên SQL Server tự quản lý).
  - Bổ sung RPC `db.parseConnectionString` trong [WebBridgeHandler.cs](file:///E:/30.my/DienChiNhanh/src/DienChiNhanh.Desktop/WebBridge/WebBridgeHandler.cs) và ô **Dán nhanh chuỗi kết nối** (`Điền tự động`) trong [DbSettingsModal.tsx](file:///E:/30.my/DienChiNhanh/src/DienChiNhanh.WebUI/src/components/DbSettingsModal.tsx).
- **Lệnh đã chạy và kết quả thực tế:**
  - `powershell -ExecutionPolicy Bypass -File ".\build-exe.ps1"` →
    - WebUI: `../DienChiNhanh.Desktop/Assets/webui/index.html` (`371.17 kB`, `gzip: 99.61 kB`)
    - Build: `Build succeeded. 0 Warning(s), 0 Error(s)`
    - Test: `Total tests: 31, Passed: 31` (`4.3409 Seconds`)
    - Publish: `artifacts/publish/DienChiNhanh.Desktop.exe` (`72.126.326` bytes)
  - Chạy thử `DienChiNhanh.Desktop.exe`: `ALIVE=True`, `NO_APP_LOG_ERRORS`.


---

## Nhúng sẵn cấu hình Cloud SQL Server vào tệp `.exe` (Zero-setup)
- **Trạng thái:** Hoàn thành
- **Quyết định kỹ thuật:**
  - Bổ sung mức dự phòng thứ 4 trong [DatabaseConfig.cs](file:///E:/30.my/DienChiNhanh/src/DienChiNhanh.Data/DatabaseConfig.cs): khi máy người dùng chưa có `DIENCHINHANH_CONNECTION_STRING`, `%LOCALAPPDATA%\DienChiNhanh\db-config.json` hay `appsettings.json`, ứng dụng tự đọc tài nguyên nhúng `DienChiNhanh.Desktop.Assets.default-db-config.json` bên trong tệp `.exe`.
  - Cập nhật [DienChiNhanh.Desktop.csproj](file:///E:/30.my/DienChiNhanh/src/DienChiNhanh.Desktop/DienChiNhanh.Desktop.csproj) và [build-exe.ps1](file:///E:/30.my/DienChiNhanh/build-exe.ps1) để tự động chép cấu hình hiện tại (`DienChiNhanh_Duong.mssql.somee.com / DienChiNhanh_Duong`) vào `src/DienChiNhanh.Desktop/Assets/default-db-config.json` khi build, đồng thời thêm [.gitignore](file:///E:/30.my/DienChiNhanh/.gitignore) tránh lộ thông tin đăng nhập nếu đưa mã nguồn lên Git.
- **Lệnh đã chạy và kết quả thực tế:**
  - `powershell -ExecutionPolicy Bypass -File ".\build-exe.ps1"` →
    - WebUI: `../DienChiNhanh.Desktop/Assets/webui/index.html` (`371.17 kB`)
    - Build: `Build succeeded. 0 Warning(s), 0 Error(s)`
    - Test: `Total tests: 31, Passed: 31` (`4.1890 Seconds`)
    - Publish: `artifacts/publish/DienChiNhanh.Desktop.exe` (`72.126.750` bytes) đã nhúng cấu hình `DienChiNhanh_Duong.mssql.somee.com / DienChiNhanh_Duong`.
  - Kiểm tra giả lập máy sạch (tạm dời `db-config.json` cục bộ rồi chạy `DienChiNhanh.Desktop.exe`): `ALIVE=True`, `HWND=658024`, tiêu đề `Điện Chi Nhánh – Quản lý & Tính tiền điện (Mô phỏng)`, `LOG_LINES_BEFORE=0 LOG_LINES_AFTER=0` (không phát sinh lỗi kết nối).


---

## Giai đoạn 1 – Tổng quan Dashboard, Thao tác hàng loạt, Khởi động tức thì & VietQR A4
- **Trạng thái:** Hoàn thành
- **Quyết định kỹ thuật:**
  - Thêm `DashboardService` + `DashboardDtos` (`GetOverviewAsync`) tổng hợp tiến độ ghi điện, 4 chỉ số KPI, xu hướng 6 kỳ gần nhất, Top 5 hộ tiêu thụ cao nhất và các cảnh báo thông minh (phát hiện tăng sản lượng > 50% so với kỳ trước, hộ chưa ghi, bản nháp chờ phát hành, công nợ chưa thu).
  - Thêm `InvoiceService.IssueAllDraftsInPeriodAsync` phát hành hàng loạt toàn bộ chỉ số nháp trong kỳ (vẫn giữ mỗi hóa đơn một transaction + snapshot độc lập).
  - Bổ sung RPC `dashboard.overview`, `invoices.issueAllDrafts`, `reports.exportCsv` (xuất CSV UTF-8 BOM mở trực tiếp trên Excel qua `SaveFileDialog`).
  - Nâng cấp khởi động tức thì trong [App.xaml.cs](file:///E:/30.my/DienChiNhanh/src/DienChiNhanh.Desktop/App.xaml.cs): hiển thị `MainWindow` ngay lập tức với màn hình chờ mượt và chạy `DatabaseInitializer.InitializeAsync` dưới nền, đẩy sự kiện `db.statusChanged` về WebUI khi hoàn tất.
  - Bổ sung khối **Thông tin thanh toán chuyển khoản (VietQR minh họa)** kèm ma trận QR vector 21×21 sắc nét (không phụ thuộc Internet) vào [InvoiceDocumentBuilder.cs](file:///E:/30.my/DienChiNhanh/src/DienChiNhanh.Desktop/Printing/InvoiceDocumentBuilder.cs).
  - Dọn bỏ mã WPF MVVM cũ không còn dùng (`ViewModels/`, `Converters/`, các `Views` cũ trừ `InvoicePrintPreviewWindow`, gói `CommunityToolkit.Mvvm`, `Class1.cs`) và đồng bộ [thiet-ke.md](file:///E:/30.my/DienChiNhanh/docs/thiet-ke.md), [nghiem-thu.md](file:///E:/30.my/DienChiNhanh/docs/nghiem-thu.md).
- **Lệnh đã chạy và kết quả thực tế:**
  - `powershell -ExecutionPolicy Bypass -File ".\build-exe.ps1"` →
    - WebUI: `../DienChiNhanh.Desktop/Assets/webui/index.html` (`393.74 kB`, `gzip: 103.49 kB`)
    - Build: `Build succeeded. 0 Warning(s), 0 Error(s)`
    - Test (SQL Server thật): `Total tests: 33, Passed: 33` (`7.2805 Seconds`, gồm 2 test tích hợp mới trong [Stage1FeatureTests.cs](file:///E:/30.my/DienChiNhanh/tests/DienChiNhanh.Tests/Stage1FeatureTests.cs))
    - Publish: `artifacts/publish/DienChiNhanh.Desktop.exe` (`72.028.876` bytes)
  - Kiểm tra giả lập máy sạch & khởi động tức thì: `INSTANT_BOOT_MS=4909 ALIVE=True HWND=983672`, `LOG_LINES_BEFORE=0 LOG_LINES_AFTER=0`.


---

## Giai đoạn 2 – Phân quyền RBAC, Audit Log, Nhóm Sinh hoạt/Kinh doanh, Đổi công tơ & Nhập CSV
- **Trạng thái:** Hoàn thành
- **Quyết định kỹ thuật:**
  - Bổ sung vào `DienChiNhanh.Core`: `UserRole` (`Admin`, `MeterReader`, `BillingClerk`, `Cashier`), `CustomerType` (`Household`, `Business`), `PaymentMethod` (`Cash`, `BankTransfer`, `EWallet`), `AppUser`, `AuditLog`, `MeterReplacement` và `PasswordHasher` (PBKDF2-SHA256 100.000 vòng + `FixedTimeEquals`).
  - Tạo migration bổ sung không mất dữ liệu [20261202053036_AddStage2EnterpriseFeatures.cs](file:///E:/30.my/DienChiNhanh/src/DienChiNhanh.Data/Migrations/20261202053036_AddStage2EnterpriseFeatures.cs) và cập nhật [sql-server-schema.sql](file:///E:/30.my/DienChiNhanh/docs/sql-server-schema.sql); seed sẵn 4 tài khoản mẫu (`admin`/`admin123`, `ghidien`/`123456`, `hoadon`/`123456`, `thungan`/`123456`).
  - Nâng cấp nghiệp vụ trong `DienChiNhanh.Data`:
    - `AuthService` & `AuditService` quản lý đăng nhập, chặn khóa/hạ quyền Admin cuối cùng và lưu vết mọi thao tác.
    - `CustomerMeterService.ReplaceMeterAsync`: chốt chỉ số cũ, ngừng công tơ cũ, tạo công tơ mới trong 1 transaction và tự động cộng dồn `CarryoverKwh` khi ghi/tính hóa đơn kỳ đổi trên `ReadingService` & `InvoiceService`.
    - `TariffService` & `InvoiceService`: tách biểu giá theo `(CustomerType, EffectiveFrom)` cho nhóm Sinh hoạt và Kinh doanh.
    - `ReadingService.ImportDraftReadingsAsync`: nhập chỉ số hàng loạt từ tệp CSV (hỗ trợ dấu `,` và `;`, UTF-8 BOM) kèm báo lỗi chi tiết theo từng dòng.
    - `PaymentService`: lưu `PaymentMethod` (`Tiền mặt`, `Chuyển khoản VietQR`, `Ví điện tử`) và hiển thị trên phiếu A4.
  - Kiểm tra phân quyền RBAC trên cả tầng giao diện (`LoginView`, `AdminView`, `Sidebar`) lẫn tầng RPC C# trong [WebBridgeHandler.cs](file:///E:/30.my/DienChiNhanh/src/DienChiNhanh.Desktop/WebBridge/WebBridgeHandler.cs).
- **Lệnh đã chạy và kết quả thực tế:**
  - `dotnet ef migrations add AddStage2EnterpriseFeatures ...` → Tạo migration thành công.
  - `powershell -ExecutionPolicy Bypass -File ".\build-exe.ps1"` →
    - WebUI: `../DienChiNhanh.Desktop/Assets/webui/index.html` (`438.07 kB`, `gzip: 111.75 kB`)
    - Build: `Build succeeded. 0 Warning(s), 0 Error(s)`
    - Test (SQL Server thật): `Total tests: 38, Passed: 38` (`6.7551 Seconds`, gồm 5 test tích hợp mới trong [Stage2FeatureTests.cs](file:///E:/30.my/DienChiNhanh/tests/DienChiNhanh.Tests/Stage2FeatureTests.cs))
    - Publish: `artifacts/publish/DienChiNhanh.Desktop.exe` (`72.071.286` bytes, nhúng sẵn cấu hình Somee)
  - Khởi động thử trên máy sạch (không có `db-config.json` cục bộ, áp migration Giai đoạn 2 trực tiếp lên Somee `DienChiNhanh_Duong`): `INSTANT_MS=5113 ALIVE=True HWND=656372`, `LOG_LINES_BEFORE=0 LOG_LINES_AFTER=0`.

- **2026-12-02 (Hoàn tất Giai đoạn 3 – Chống ghi đè RowVersion, Web API JWT + SignalR, Chế độ kép Client & Cổng tra cứu `/portal`):**
  - **1. Kiểm soát xung đột đồng thời (`RowVersion`):**
    - Bổ sung cột `byte[] RowVersion` (`.IsRowVersion()`) cho `Customer`, `MeterReading` và `TariffVersion` trong [AppDbContext.cs](file:///E:/30.my/DienChiNhanh/src/DienChiNhanh.Data/AppDbContext.cs); tạo [RowVersionHelper.cs](file:///E:/30.my/DienChiNhanh/src/DienChiNhanh.Data/RowVersionHelper.cs) và cập nhật [CustomerMeterService.cs](file:///E:/30.my/DienChiNhanh/src/DienChiNhanh.Data/Services/CustomerMeterService.cs), [ReadingService.cs](file:///E:/30.my/DienChiNhanh/src/DienChiNhanh.Data/Services/ReadingService.cs), [TariffService.cs](file:///E:/30.my/DienChiNhanh/src/DienChiNhanh.Data/Services/TariffService.cs) chặn lưu đè bản ghi cũ với thông báo lỗi rõ ràng.
    - Sinh EF Core migration `20261202054702_AddStage3ConcurrencyRowVersion` và cập nhật kịch bản idempotent [sql-server-schema.sql](file:///E:/30.my/DienChiNhanh/docs/sql-server-schema.sql).
  - **2. Máy chủ Web API, JWT Bearer, SignalR & Cổng tra cứu khách hàng:**
    - Tạo mới dự án [DienChiNhanh.Api.csproj](file:///E:/30.my/DienChiNhanh/src/DienChiNhanh.Api/DienChiNhanh.Api.csproj) (thêm vào [DienChiNhanh.sln](file:///E:/30.my/DienChiNhanh/DienChiNhanh.sln)) gồm [JwtTokenService.cs](file:///E:/30.my/DienChiNhanh/src/DienChiNhanh.Api/Security/JwtTokenService.cs), [BranchHub.cs](file:///E:/30.my/DienChiNhanh/src/DienChiNhanh.Api/Hubs/BranchHub.cs) (`/hubs/branch`), [PortalHtml.cs](file:///E:/30.my/DienChiNhanh/src/DienChiNhanh.Api/PortalHtml.cs) và [Program.cs](file:///E:/30.my/DienChiNhanh/src/DienChiNhanh.Api/Program.cs): toàn bộ REST endpoint tương ứng `WebBridgeHandler`, phân quyền RBAC + Audit Log, trả HTTP `409 Conflict` khi đụng `RowVersion`, đẩy sự kiện `BranchDataChanged` thời gian thực qua SignalR, cung cấp tra cứu hóa đơn công khai `GET /api/public/lookup` và trang web `/portal`.
  - **3. Desktop & WebUI chạy song song 2 chế độ (`DirectSql` / `ApiServer`):**
    - Mở rộng `DatabaseConnectionSettings` trong [DatabaseConfig.cs](file:///E:/30.my/DienChiNhanh/src/DienChiNhanh.Data/DatabaseConfig.cs) thêm `ConnectionMode` (`DirectSql` mặc định, tương thích ngược `db-config.json` cũ) và `ApiBaseUrl`.
    - Bổ sung [BranchApiClient.cs](file:///E:/30.my/DienChiNhanh/src/DienChiNhanh.Desktop/ApiClient/BranchApiClient.cs) (`Microsoft.AspNetCore.SignalR.Client`), cập nhật [App.xaml.cs](file:///E:/30.my/DienChiNhanh/src/DienChiNhanh.Desktop/App.xaml.cs) và [WebBridgeHandler.cs](file:///E:/30.my/DienChiNhanh/src/DienChiNhanh.Desktop/WebBridge/WebBridgeHandler.cs) hỗ trợ chọn chế độ không lưu mật khẩu SQL trên máy trạm và tự đồng bộ khi nhận `data.changed`.
    - Cập nhật WebUI ([DbSettingsModal.tsx](file:///E:/30.my/DienChiNhanh/src/DienChiNhanh.WebUI/src/components/DbSettingsModal.tsx), [Sidebar.tsx](file:///E:/30.my/DienChiNhanh/src/DienChiNhanh.WebUI/src/components/Sidebar.tsx), [App.tsx](file:///E:/30.my/DienChiNhanh/src/DienChiNhanh.WebUI/src/App.tsx), [CustomersView.tsx](file:///E:/30.my/DienChiNhanh/src/DienChiNhanh.WebUI/src/views/CustomersView.tsx), [ReadingsView.tsx](file:///E:/30.my/DienChiNhanh/src/DienChiNhanh.WebUI/src/views/ReadingsView.tsx), [TariffsView.tsx](file:///E:/30.my/DienChiNhanh/src/DienChiNhanh.WebUI/src/views/TariffsView.tsx)) và tạo [build-api.ps1](file:///E:/30.my/DienChiNhanh/build-api.ps1).
  - **4. Kiểm thử & nghiệm thu Giai đoạn 3:**
    - Bổ sung 5 kiểm thử Giai đoạn 3 trong [Stage3ApiAndConcurrencyTests.cs](file:///E:/30.my/DienChiNhanh/tests/DienChiNhanh.Tests/Stage3ApiAndConcurrencyTests.cs) (`RowVersion` customer/reading, JWT+RBAC 401/403, HTTP 409 + Public Lookup + `/portal`, SignalR `BranchDataChanged`).
    - Chạy `build-exe.ps1` và `build-api.ps1`:
      - WebUI: `../DienChiNhanh.Desktop/Assets/webui/index.html` (`442.55 kB`, `gzip: 112.77 kB`)
      - Build: `Build succeeded. 0 Warning(s), 0 Error(s)`
      - Test (SQL Server thật): `Total tests: 43, Passed: 43` (`6.8813 Seconds`)
      - Publish Desktop: `artifacts/publish/DienChiNhanh.Desktop.exe` (`72.334.224` bytes, nhúng sẵn cấu hình Somee)
      - Publish API: `artifacts/publish-api/DienChiNhanh.Api.exe` (`57.060.441` bytes)
    - Kiểm thử thực tế (`smoke test`):
      - Desktop `.exe` khởi động trên máy sạch và tự áp đủ 3 migration (`InitialCreate`, `AddStage2EnterpriseFeatures`, `AddStage3ConcurrencyRowVersion`) lên Somee `DienChiNhanh_Duong`: `INSTANT_MS=4630 ALIVE=True HWND=657054`, `LOG_LINES_BEFORE=0 LOG_LINES_AFTER=0`.
      - API `.exe` chạy độc lập tại cổng thử nghiệm: `GET /api/health` -> `OK=True DB_CONNECTED=True VERSION=3.0.0 SERVER=. DB=DienChiNhanh`, `GET /portal` -> `200`.

- **2026-12-02 (Hoàn tất Giai đoạn 4 – v4.0.0: Trợ lý AI Insights, OCR Công tơ, Cập nhật GitHub Releases + SHA-256, CI/CD & Đẩy lên GitHub):**
  - **1. Tầng dữ liệu AI, OCR & VersionHelper:**
    - Tạo [Stage4Dtos.cs](file:///E:/30.my/DienChiNhanh/src/DienChiNhanh.Data/Models/Stage4Dtos.cs), [GeminiApiHelper.cs](file:///E:/30.my/DienChiNhanh/src/DienChiNhanh.Data/Services/GeminiApiHelper.cs), [AiAssistantService.cs](file:///E:/30.my/DienChiNhanh/src/DienChiNhanh.Data/Services/AiAssistantService.cs) (7 intent tiếng Việt tự nhiên chạy SQL Server trực tiếp + tùy chọn Gemini API grounded), [MeterOcrService.cs](file:///E:/30.my/DienChiNhanh/src/DienChiNhanh.Data/Services/MeterOcrService.cs) (Gemini Vision / Offline Heuristic + phát hiện bất thường `< OldIndex`, tăng `> 2,5x`, `< 80%`) và [UpdateVersionHelper.cs](file:///E:/30.my/DienChiNhanh/src/DienChiNhanh.Data/UpdateVersionHelper.cs) (SemVer + `SHA256SUMS.txt`).
  - **2. Web API & Desktop `v4.0.0`:**
    - Nâng phiên bản `4.0.0` cho [DienChiNhanh.Api.csproj](file:///E:/30.my/DienChiNhanh/src/DienChiNhanh.Api/DienChiNhanh.Api.csproj) và [DienChiNhanh.Desktop.csproj](file:///E:/30.my/DienChiNhanh/src/DienChiNhanh.Desktop/DienChiNhanh.Desktop.csproj); bổ sung `/api/ai/ask` và `/api/ai/ocr-meter` trong [Program.cs](file:///E:/30.my/DienChiNhanh/src/DienChiNhanh.Api/Program.cs).
    - Tạo [AiSettingsStore.cs](file:///E:/30.my/DienChiNhanh/src/DienChiNhanh.Desktop/Services/AiSettingsStore.cs), [AppUpdateService.cs](file:///E:/30.my/DienChiNhanh/src/DienChiNhanh.Desktop/Services/AppUpdateService.cs), cập nhật [BranchApiClient.cs](file:///E:/30.my/DienChiNhanh/src/DienChiNhanh.Desktop/ApiClient/BranchApiClient.cs), [App.xaml.cs](file:///E:/30.my/DienChiNhanh/src/DienChiNhanh.Desktop/App.xaml.cs) và [WebBridgeHandler.cs](file:///E:/30.my/DienChiNhanh/src/DienChiNhanh.Desktop/WebBridge/WebBridgeHandler.cs).
  - **3. Giao diện WebUI & Bộ công cụ CI/CD Phát hành:**
    - Thêm [AiAssistantView.tsx](file:///E:/30.my/DienChiNhanh/src/DienChiNhanh.WebUI/src/views/AiAssistantView.tsx) (`07 · Trợ lý AI Insights`, `Ctrl+7`), [UpdateModal.tsx](file:///E:/30.my/DienChiNhanh/src/DienChiNhanh.WebUI/src/components/UpdateModal.tsx), tích hợp nút **Quét ảnh AI** tại [ReadingsView.tsx](file:///E:/30.my/DienChiNhanh/src/DienChiNhanh.WebUI/src/views/ReadingsView.tsx), cập nhật [Sidebar.tsx](file:///E:/30.my/DienChiNhanh/src/DienChiNhanh.WebUI/src/components/Sidebar.tsx), [CommandPalette.tsx](file:///E:/30.my/DienChiNhanh/src/DienChiNhanh.WebUI/src/components/CommandPalette.tsx) và [App.tsx](file:///E:/30.my/DienChiNhanh/src/DienChiNhanh.WebUI/src/App.tsx).
    - Tạo [.github/workflows/ci-release.yml](file:///E:/30.my/DienChiNhanh/.github/workflows/ci-release.yml), [build-release.ps1](file:///E:/30.my/DienChiNhanh/build-release.ps1) và [phat-hanh.md](file:///E:/30.my/DienChiNhanh/docs/phat-hanh.md); đồng bộ [thiet-ke.md](file:///E:/30.my/DienChiNhanh/docs/thiet-ke.md), [nghiem-thu.md](file:///E:/30.my/DienChiNhanh/docs/nghiem-thu.md) và [README.md](file:///E:/30.my/DienChiNhanh/README.md).
  - **4. Kiểm thử, đóng gói & smoke test `v4.0.0`:**
    - Bổ sung 6 test Giai đoạn 4 trong [Stage4AiAndUpdateTests.cs](file:///E:/30.my/DienChiNhanh/tests/DienChiNhanh.Tests/Stage4AiAndUpdateTests.cs).
    - Chạy `build-release.ps1`:
      - WebUI: `../DienChiNhanh.Desktop/Assets/webui/index.html` (`466.96 kB`, `gzip: 117.67 kB`)
      - Build: `Build succeeded. 0 Warning(s), 0 Error(s)`
      - Test (SQL Server thật): `Total tests: 49, Passed: 49` (`7.1169 Seconds`)
      - Release `artifacts/release/`: `DienChiNhanh.Desktop.exe` (`72.373.095` bytes, SHA-256 `d19d852b5bdb0fc2971bdd3d8349e009ecae06c3cf13c14e9d7997d0d3b88e94`), `DienChiNhanh.Api.exe` (`57.086.266` bytes, SHA-256 `6c4f4ce5c224c46861c352910071eea67c09de3ed5f9b33f03f62289b2cf663d`), `SHA256SUMS.txt`.
    - Smoke test `v4.0.0`:
      - `DienChiNhanh.Desktop.exe`: `INSTANT_MS=4539 ALIVE=True HWND=23594970 LOG_BEFORE=0 LOG_AFTER=0`.
      - `DienChiNhanh.Api.exe`: `OK=True DB_CONNECTED=True VERSION=4.0.0 PORTAL_STATUS=200`.

- **2026-12-02 (Nâng cấp giao diện Kính mờ Vàng-Xanh & Tùy chỉnh hình nền cho `DienChiNhanh.WebUI` / `DienChiNhanh.Desktop`):**
  - **1. Hệ thống theme & lưu trữ ảnh nền:**
    - Mở rộng `ThemeMode` (`cosmic` | `dark` | `light`) và thêm `ThemeConfig` trong [types.ts](file:///E:/30.my/DienChiNhanh/src/DienChiNhanh.WebUI/src/lib/types.ts).
    - Tạo [themeStorage.ts](file:///E:/30.my/DienChiNhanh/src/DienChiNhanh.WebUI/src/lib/themeStorage.ts) với 4 mẫu nền vũ trụ ngoại tuyến (`Ánh sao Vũ trụ`, `Hào quang Điện lực`, `Đêm Hoàng kim`, `Tinh vân Lam Ngọc`), tối ưu hóa ảnh tải lên tối đa 2K (`2560px`) bằng Canvas và lưu bền vững qua IndexedDB (`dcn_theme_assets_db`, kèm fallback `localStorage`).
  - **2. Glassmorphism, viền phát sáng Vàng-Xanh & Modal Studio:**
    - Bổ sung `[data-theme="cosmic"]`, lớp nền cố định `.dcn-wallpaper-bg` / `.dcn-wallpaper-scrim`, kính mờ `.dcn-glass-header` / `.dcn-glass-sidebar` / `.cosmic-panel`, khung viền gradient vàng-xanh `.cosmic-frame` và xử lý `<select option>` cho WebView2 trong [index.css](file:///E:/30.my/DienChiNhanh/src/DienChiNhanh.WebUI/src/index.css).
    - Tạo [ThemeSettingsModal.tsx](file:///E:/30.my/DienChiNhanh/src/DienChiNhanh.WebUI/src/components/ThemeSettingsModal.tsx) cho phép chọn 3 chế độ, kéo thả/chọn ảnh từ máy tính, dán URL, chọn 4 preset, chỉnh vị trí ảnh, thanh trượt độ tối lớp phủ / độ đục kính / độ mờ (`blur`) và bật/tắt viền phát sáng Vàng-Xanh.
    - Tích hợp vào [App.tsx](file:///E:/30.my/DienChiNhanh/src/DienChiNhanh.WebUI/src/App.tsx), [TitleBar.tsx](file:///E:/30.my/DienChiNhanh/src/DienChiNhanh.WebUI/src/components/TitleBar.tsx), [Sidebar.tsx](file:///E:/30.my/DienChiNhanh/src/DienChiNhanh.WebUI/src/components/Sidebar.tsx), [CommandPalette.tsx](file:///E:/30.my/DienChiNhanh/src/DienChiNhanh.WebUI/src/components/CommandPalette.tsx), [LoginView.tsx](file:///E:/30.my/DienChiNhanh/src/DienChiNhanh.WebUI/src/views/LoginView.tsx), [DashboardView.tsx](file:///E:/30.my/DienChiNhanh/src/DienChiNhanh.WebUI/src/views/DashboardView.tsx) và [AiAssistantView.tsx](file:///E:/30.my/DienChiNhanh/src/DienChiNhanh.WebUI/src/views/AiAssistantView.tsx).
    - Đồng bộ màu nền khởi tạo Cosmic Navy `#050A16` trong [MainWindow.xaml](file:///E:/30.my/DienChiNhanh/src/DienChiNhanh.Desktop/MainWindow.xaml), [MainWindow.xaml.cs](file:///E:/30.my/DienChiNhanh/src/DienChiNhanh.Desktop/MainWindow.xaml.cs) và [WebBridgeHandler.cs](file:///E:/30.my/DienChiNhanh/src/DienChiNhanh.Desktop/WebBridge/WebBridgeHandler.cs).
  - **3. Kiểm tra tự động sau chỉnh sửa:**
    - `npm run build` (`tsc -b && vite build`): đóng gói `src/DienChiNhanh.Desktop/Assets/webui/index.html` (`506.66 kB`, `gzip: 126.73 kB`).
    - `dotnet build DienChiNhanh.sln -c Release`: `Build succeeded. 0 Warning(s), 0 Error(s)`.
    - `dotnet test DienChiNhanh.sln -c Release --no-build --verbosity minimal`: `Passed: 49, Failed: 0, Skipped: 0, Total: 49`.
    - Thao tác cần thử thủ công trên Windows: mở ứng dụng `DienChiNhanh.Desktop` để quan sát trực quan hiệu ứng kính mờ, chọn ảnh nền từ máy tính và kiểm tra độ tương phản trên các màn hình nghiệp vụ.
  - **4. Tinh chỉnh giao diện & Phát hành `v4.1.0`:**
    - Sửa selector `html[data-theme="cosmic"]` trong [index.css](file:///E:/30.my/DienChiNhanh/src/DienChiNhanh.WebUI/src/index.css), tách `backgroundSize`/`backgroundRepeat` riêng cho 4 preset sao & lưới để giữ tỷ lệ sắc nét 1:1.
    - Thêm kiểm tra giao thức `http://`/`https://`, escape URL (`sanitizeWallpaperUrl`, `toSafeCssUrl`) và kiểm tra tải thử ảnh URL trong [themeStorage.ts](file:///E:/30.my/DienChiNhanh/src/DienChiNhanh.WebUI/src/lib/themeStorage.ts), [ThemeSettingsModal.tsx](file:///E:/30.my/DienChiNhanh/src/DienChiNhanh.WebUI/src/components/ThemeSettingsModal.tsx) và [App.tsx](file:///E:/30.my/DienChiNhanh/src/DienChiNhanh.WebUI/src/App.tsx).
    - Gắn `.cosmic-panel` đồng bộ cho 6 màn hình nghiệp vụ còn lại (`CustomersView`, `ReadingsView`, `TariffsView`, `InvoicesView`, `ReportsView`, `AdminView`) và nâng phiên bản lên `4.1.0`.
  - **5. Xóa công tơ, Hỗ trợ AI bên thứ 3 (OpenAI-Compatible) & Ẩn thông tin SQL trước đăng nhập:**
    - Bổ sung [DeleteMeterAsync](file:///E:/30.my/DienChiNhanh/src/DienChiNhanh.Data/Services/CustomerMeterService.cs) + `DELETE /api/meters/{meterId}` + nút **Xóa** công tơ trong [CustomersView.tsx](file:///E:/30.my/DienChiNhanh/src/DienChiNhanh.WebUI/src/views/CustomersView.tsx) (tự xóa hộ nếu không còn công tơ khác; chặn xóa nếu đã có lịch sử ghi điện/hóa đơn/đổi công tơ).
    - Mở rộng [GeminiApiHelper.cs](file:///E:/30.my/DienChiNhanh/src/DienChiNhanh.Data/Services/GeminiApiHelper.cs), [AiSettingsStore.cs](file:///E:/30.my/DienChiNhanh/src/DienChiNhanh.Desktop/Services/AiSettingsStore.cs), `POST /api/ai/models` và [AiAssistantView.tsx](file:///E:/30.my/DienChiNhanh/src/DienChiNhanh.WebUI/src/views/AiAssistantView.tsx) hỗ trợ **API bên thứ 3 chuẩn OpenAI** (như `https://api.xingchiapi.com`) và nút **Tải danh sách Model** (`/v1/models`) kèm bộ lọc chọn nhanh.
    - Ẩn hoàn toàn tên máy chủ / CSDL SQL Server trước khi đăng nhập ở [App.xaml.cs](file:///E:/30.my/DienChiNhanh/src/DienChiNhanh.Desktop/App.xaml.cs), [WebBridgeHandler.cs](file:///E:/30.my/DienChiNhanh/src/DienChiNhanh.Desktop/WebBridge/WebBridgeHandler.cs), [App.tsx](file:///E:/30.my/DienChiNhanh/src/DienChiNhanh.WebUI/src/App.tsx), [LoginView.tsx](file:///E:/30.my/DienChiNhanh/src/DienChiNhanh.WebUI/src/views/LoginView.tsx) và [DbSettingsModal.tsx](file:///E:/30.my/DienChiNhanh/src/DienChiNhanh.WebUI/src/components/DbSettingsModal.tsx).
    - Bổ sung 3 test trong [Stage4AiAndUpdateTests.cs](file:///E:/30.my/DienChiNhanh/tests/DienChiNhanh.Tests/Stage4AiAndUpdateTests.cs): `build-exe.ps1` + `build-api.ps1` đạt `0 Warning(s), 0 Error(s)`, **`Total tests: 52, Passed: 52`** (`7.4537 Seconds`), `DienChiNhanh.Desktop.exe` (`72.395.475` bytes), `DienChiNhanh.Api.exe` (`57.097.649` bytes).
  - **6. Khắc phục triệt để lỗi kết nối API bên thứ 3 (`api.xingchiapi.com` / Sub2API) & Google Gemini:**
    - Chẩn đoán nguyên nhân gốc:
      1. `https://api.xingchiapi.com` là gateway **Sub2API đa giao thức** (`/v1/chat/completions`, `/v1/responses`, `/v1/messages`, `/v1beta/models`), trước đây `GeminiApiHelper` chỉ gọi `/v1/chat/completions` kèm `temperature = 0.2`, thiếu `User-Agent`/`Accept`, timeout 25s, không đọc SSE (`data:`/`event:`) hay `models[].slug`, và không lấy `message` ở gốc JSON lỗi.
      2. [AiSettingsStore.cs](file:///E:/30.my/DienChiNhanh/src/DienChiNhanh.Desktop/Services/AiSettingsStore.cs) dùng chung 1 cặp `ApiKey`/`Model` cho cả 2 nhà cung cấp nên đổi tab làm ghi đè/trộn lẫn key và model (VD: `antigravity-preview-05-2026` bị giữ lại khi chuyển sang Gemini).
      3. Nút tải model cũ chọn phần tử đầu theo thứ tự bảng chữ cái (`antigravity-preview-05-2026` thay vì `gemini-2.5-flash`), và parser Gemini chỉ đọc `parts[0].text` (lỗi với model reasoning có `"thought": true`).
      4. Kiểm tra trực tiếp API Key Gemini hiện lưu trên máy (tiền tố `AQ.A...`): `GET /v1beta/models` trả 200 (49 models), nhưng mọi yêu cầu `POST :generateContent` đều bị Google từ chối `HTTP 403 PERMISSION_DENIED` vì *"The Gemini API free tier is not available for this project"* (dự án Google Cloud gắn với Key chưa bật thanh toán/Free Tier).
    - Nâng cấp đã triển khai:
      - [GeminiApiHelper.cs](file:///E:/30.my/DienChiNhanh/src/DienChiNhanh.Data/Services/GeminiApiHelper.cs): hỗ trợ đủ 4 giao thức (`OpenAiChat`, `OpenAiResponses` kèm tự retry `stream=true`, `AnthropicMessages`, `GeminiNative`) với chế độ `Auto` tự dò dự phòng, bỏ `temperature = 0.2`, thêm `User-Agent: DienChiNhanh/4.1.0`, timeout `90s`, đọc cả JSON lẫn SSE (`data:`/`event:`), bỏ qua block `"thought": true` của Gemini, ưu tiên chọn model ổn định (`PickRecommendedModel`), trích xuất lỗi từ `error.message` / `message` / `detail` / mảng lỗi + gợi ý tiếng Việt khi dính `403 free tier`.
      - [AiSettingsStore.cs](file:///E:/30.my/DienChiNhanh/src/DienChiNhanh.Desktop/Services/AiSettingsStore.cs) & [WebBridgeHandler.cs](file:///E:/30.my/DienChiNhanh/src/DienChiNhanh.Desktop/WebBridge/WebBridgeHandler.cs): tách hồ sơ độc lập `GeminiProfile` và `OpenAiProfile` (tự động di trú file `ai-config.json` cũ không mất key).
      - [Stage4Dtos.cs](file:///E:/30.my/DienChiNhanh/src/DienChiNhanh.Data/Models/Stage4Dtos.cs), [AiAssistantService.cs](file:///E:/30.my/DienChiNhanh/src/DienChiNhanh.Data/Services/AiAssistantService.cs), [MeterOcrService.cs](file:///E:/30.my/DienChiNhanh/src/DienChiNhanh.Data/Services/MeterOcrService.cs), [Program.cs](file:///E:/30.my/DienChiNhanh/src/DienChiNhanh.Api/Program.cs), [BranchApiClient.cs](file:///E:/30.my/DienChiNhanh/src/DienChiNhanh.Desktop/ApiClient/BranchApiClient.cs) & [AiAssistantView.tsx](file:///E:/30.my/DienChiNhanh/src/DienChiNhanh.WebUI/src/views/AiAssistantView.tsx): thêm `POST /api/ai/test` + RPC `ai.testConnection` và nút **Kiểm tra kết nối** hiển thị rõ giao thức, endpoint, độ trễ (ms) và thông báo lỗi gốc đầy đủ.
    - Kiểm thử & đóng gói sau sửa lỗi:
      - `build-exe.ps1` + `build-api.ps1`: WebUI `521.86 kB` (`0` lỗi TS/Vite), `.NET 10` `0 Warning(s), 0 Error(s)`, **`Total tests: 54, Passed: 54`** (`8.2268 Seconds` trên SQL Server thật, gồm 2 bài test mới trong [Stage4AiAndUpdateTests.cs](file:///E:/30.my/DienChiNhanh/tests/DienChiNhanh.Tests/Stage4AiAndUpdateTests.cs)), `DienChiNhanh.Desktop.exe` (`72.413.616` bytes), `DienChiNhanh.Api.exe` (`57.112.512` bytes), `0` CSDL `DienChiNhanh_Test_*` còn sót.
  - **7. Nút Cập nhật 1-Click, Tiến trình tải trực tiếp & Tự thay thế phiên bản mới tại chỗ:**
    - Bổ sung `AppUpdateProgressDto` và `DownloadSizeBytes` trong [Stage4Dtos.cs](file:///E:/30.my/DienChiNhanh/src/DienChiNhanh.Data/Models/Stage4Dtos.cs), thêm `ParseGitHubReleaseJson` + `BuildSelfUpdatePowerShellScript` trong [UpdateVersionHelper.cs](file:///E:/30.my/DienChiNhanh/src/DienChiNhanh.Data/UpdateVersionHelper.cs).
    - Nâng cấp [AppUpdateService.cs](file:///E:/30.my/DienChiNhanh/src/DienChiNhanh.Desktop/Services/AppUpdateService.cs) & [WebBridgeHandler.cs](file:///E:/30.my/DienChiNhanh/src/DienChiNhanh.Desktop/WebBridge/WebBridgeHandler.cs): tải theo luồng `.part`, phát sự kiện tiến trình `update.progress` (%, MB đã tải), xác thực `SHA256SUMS.txt`, và tự thay thế `DienChiNhanh.Desktop.exe` + khởi động lại ngay vào phiên bản mới (`WillRestart`, `SelfReplaceScheduled`).
    - Thêm nút **Cập nhật** trực tiếp trên thanh tiêu đề [TitleBar.tsx](file:///E:/30.my/DienChiNhanh/src/DienChiNhanh.WebUI/src/components/TitleBar.tsx) (hiển thị nổi bật `Cập nhật vX.Y.Z` khi phát hiện bản mới lúc khởi động tại [App.tsx](file:///E:/30.my/DienChiNhanh/src/DienChiNhanh.WebUI/src/App.tsx)), làm nổi bật trên [Sidebar.tsx](file:///E:/30.my/DienChiNhanh/src/DienChiNhanh.WebUI/src/components/Sidebar.tsx) và hỗ trợ tải ngay khi bấm 1 lần cùng thanh tiến trình trong [UpdateModal.tsx](file:///E:/30.my/DienChiNhanh/src/DienChiNhanh.WebUI/src/components/UpdateModal.tsx).
    - Kiểm thử & đóng gói:
      - Bổ sung 2 unit test cho `UpdateVersionHelper` (`ParseGitHubReleaseJson`, `BuildSelfUpdatePowerShellScript`) trong [Stage4AiAndUpdateTests.cs](file:///E:/30.my/DienChiNhanh/tests/DienChiNhanh.Tests/Stage4AiAndUpdateTests.cs).
      - `build-exe.ps1` + `build-api.ps1`: WebUI `528.75 kB` (`0` lỗi TS/Vite), `.NET 10` `0 Warning(s), 0 Error(s)`, **`Total tests: 56, Passed: 56`** (`7.7758 Seconds`), bộ lọc CI `--filter "TariffCalculatorTests|UpdateVersionHelper|MeterOcrService"` đạt **`Passed: 27, Total: 27`**, `DienChiNhanh.Desktop.exe` (`72.419.365` bytes), `DienChiNhanh.Api.exe` (`57.114.403` bytes), `0` CSDL `DienChiNhanh_Test_*` còn sót; đồng bộ phiên bản `4.2.0` và chuẩn bị phát hành tag `v4.2.0` lên GitHub.

---

## Kế hoạch Giai đoạn 5 – Đồng bộ dự án sang chuẩn báo cáo `N1.docx` (`Electricity bill ProMax` – `v5.0.0`)
- **Trạng thái:** **Hoàn thành (`GĐ5.0` → `GĐ5.6` – `v5.0.0`)**
- **Kết quả đối chiếu & cập nhật tài liệu:**
  - Đã đối chiếu toàn bộ mã nguồn `v4.2.0` với báo cáo `N1.docx` (Nhóm 1 – Lớp `D 12.48.02`, FBU, GVHD Vũ Bá Anh), xác định rõ các khoảng cách về CSDL (12 → 18+ bảng 3NF + `sp_PhatHienBatThuongChiSo`), biểu giá (`QĐ 2892/QĐ-BCT` 5 bậc + ngoài SH 3 giá, `QĐ 1279/QĐ-BCT` 6 bậc cũ, `QĐ 963/QĐ-BCT`, VAT `8%`), 5 tình huống đặc biệt, RBAC 6 vai trò, luồng phúc tra `±30%`, HĐĐT NĐ 123, VietQR Webhook HMAC-SHA256, nhắc nợ/cắt điện và 20 Test Cases (`TC01`–`TC20`).
  - Đã cập nhật đồng bộ 15 tệp `.md`: 4 skill trong `.agents/skills/*/SKILL.md`, 4 tệp hướng dẫn gốc (`AGENTS.md`, `BAT-DAU.md`, `PROMPT-TRIEN-KHAI.md`, `THAM-KHAO.md`), 5 tài liệu trong `docs/` (`phan-tich.md`, `thiet-ke.md`, `demo.md`, `nghiem-thu.md`, `phat-hanh.md`), `README.md` và `TIEN-DO.md` (giữ nguyên toàn bộ lịch sử `M0`–`M4` và `GĐ1`–`GĐ4`).
- **Lộ trình & kết quả triển khai thực tế (`GĐ5.0` → `GĐ5.6`):**
  - `GĐ5.0` (**Hoàn thành**): Cài `.NET 10.0.404 SDK` tại `%USERPROFILE%\.dotnet`, khôi phục `dotnet-ef 10.0.15`, xác nhận baseline `56/56` test trên `.\SQLEXPRESS`.
  - `GĐ5.1` (**Hoàn thành**): Mở rộng Domain Model (`DienChiNhanh.Core`) lên 21 thực thể 3NF (`Substation`, `ReadingRoute`, `TariffGroup`, `ElectricityContract`, `ContractPurpose`, `InspectionTicket`, `CutoffOrder`, `NotificationLog`, `CustomerRequest` cùng các enum/cột bổ sung); cập nhật `AppDbContext` (`UX_HoaDon_Goc`, `UX_HoaDon_Reading_Goc`, `UX_ThanhToan_Ref`, `CK_HoaDon_TongTien`, `IX_HoaDon_CongNo`); tạo migration `20261207211601_AddStage5ElectricityBillProMax.cs` kèm Stored Procedure `sp_PhatHienBatThuongChiSo` và xuất `docs/sql-server-schema.sql`; cập nhật `DatabaseInitializer` seed `1279/QĐ-BCT`, `2892/QĐ-BCT` (5 bậc + ngoài SH 3 giá, VAT `8%`), 6 vai trò (`E1`–`E6`), và hồ sơ chuẩn `PE01001289`..`PE01001296`.
  - `GĐ5.2` (**Hoàn thành**): Nâng cấp `TariffCalculator` (`AdvancedBillingModels.cs`, `CalculateConsumption` quay vòng $10^k$ + `HSN`, `CalculateResidentialTiered` đa hộ & Pro-rata, `CalculateThreeTimeSlot`, `CalculateFlatRate`, `CalculateAdvanced` tách kỳ đổi giá & phân bổ đa mục đích `100%`). Bổ sung `Stage5TariffAndSchemaTests.cs` (kiểm chứng đủ `VD1`–`VD5`, `TC03` Core, `TC05`, `TC08`–`TC14` và Stored Procedure `sp_PhatHienBatThuongChiSo` trên `.\SQLEXPRESS`), đạt `66/66 Passed`.
  - `GĐ5.3` (**Hoàn thành**): Bổ sung `HmacHelper`, `VietnameseNumberWords`, `Stage5Dtos.cs`, nâng cấp `AuditService.LogWithDiffAsync`, `AuthService` (khóa tạm 15 phút sau 5 lần sai + Refresh Token), `JwtTokenService` (6 vai trò + `customerId`), `InvoiceService` (chặn tính tiền khi chỉ số ở trạng thái `AnomalyWarning`), và 6 service nghiệp vụ (`ContractService`, `InspectionService`, `EInvoiceService`, `VietQrPaymentService`, `DebtCutoffService`, `CustomerPortalService`).
  - `GĐ5.4` (**Hoàn thành**): Cấu hình `Payment:WebhookSecret` trong `appsettings.json`; mở rộng `Program.cs` (policy RBAC 6 vai trò, HTTP `423 Locked`, audit login sai/khóa, trọn bộ nhóm endpoint `/api/v1/...` + `/api/v1/portal/...`); nâng cấp Cổng khách hàng `/portal` (`PortalHtml.cs`) màu EVN với tra cứu, biểu đồ sản lượng, nút PDF/XML, VietQR động + Webhook Sandbox, ước tính 5 bậc `2892/QĐ-BCT` và gửi yêu cầu trực tuyến; bổ sung `Stage5WorkflowAndApiTests.cs` (7 test end-to-end phủ `TC01`–`TC04`, `TC06`–`TC07`, `TC15`–`TC20` và `/portal`).
  - `GĐ5.5` (**Hoàn thành**): Mở rộng `InvoiceDetailDto`, nâng cấp `InvoiceDocumentBuilder.cs` theo mẫu NĐ 123/2020/NĐ-CP (`1C26TĐL`, `MaCQT`, số tiền bằng chữ, chữ ký số HSM Sandbox, VietQR), đăng ký 6 service mới trong `App.xaml.cs`, bổ sung đầy đủ API client + RPC handlers trong `BranchApiClient.cs` & `WebBridgeHandler.cs`; nâng cấp `DienChiNhanh.WebUI` (`EVN Chính thức`, 6 tài khoản/vai trò, màn hình mới `Stage5OperationsView.tsx`, báo cáo VAT & tuổi nợ trong `ReportsView.tsx`).
  - `GĐ5.6` (**Hoàn thành – `v5.0.0`**): Nâng phiên bản `5.0.0` cho `DienChiNhanh.Desktop`, `DienChiNhanh.Api` và `build-release.ps1`; chạy đóng gói toàn diện `build-release.ps1` trên `.NET 10.0.404` & `.\SQLEXPRESS`:
    - WebUI (`npm run build` – `tsc -b && vite build`): `../DienChiNhanh.Desktop/Assets/webui/index.html` (`565.39 kB`, `gzip: 138.78 kB`, `3.14s`).
    - Build Release (`dotnet build DienChiNhanh.sln -c Release`): `0 Warning(s), 0 Error(s)`.
    - Test SQL Server (`dotnet test DienChiNhanh.sln -c Release --no-build --verbosity normal`): **`Total tests: 73, Passed: 73, Failed: 0`** (`21.2719 Seconds`), `0` CSDL `DienChiNhanh_Test_*` còn sót.
    - Release `artifacts/release/`: `DienChiNhanh.Desktop.exe` (`72.566.365` bytes, SHA-256 `aff70dba2616bc78b09d509a008f6322910dbabd26252cee16f979ba4ea46311`), `DienChiNhanh.Api.exe` (`57.267.787` bytes, SHA-256 `573cceb5665ce6df68ed9ea72e0f70667e0bba22a3cf7fdab9d834f89d597ab6`), `SHA256SUMS.txt` (`180` bytes).
  - **`v5.0.1` (Kết nối CSDL mặc định & đồng bộ GitHub Releases `myphan247377-sudo/CHINHANHDIEN`):**
    - Cập nhật `DatabaseConnectionSettings` trong [DatabaseConfig.cs](file:///c:/Users/ACER/Downloads/N1/DienChiNhanh/src/DienChiNhanh.Data/DatabaseConfig.cs) trỏ mặc định sẵn tới SQL Server `xphanvanmy.mssql.somee.com / xphanvanmy` (`ConnectTimeout = 30`) để mọi bản Release Desktop/API khi chạy trên máy sạch kết nối ngay lập tức mà không cần cấu hình lại.
    - Cập nhật [AppUpdateService.cs](file:///c:/Users/ACER/Downloads/N1/DienChiNhanh/src/DienChiNhanh.Desktop/Services/AppUpdateService.cs), [UpdateModal.tsx](file:///c:/Users/ACER/Downloads/N1/DienChiNhanh/src/DienChiNhanh.WebUI/src/components/UpdateModal.tsx) và nâng phiên bản lên `5.0.1` (tag `v5.0.1` tự động build & xuất bản Release qua GitHub Actions).
  - **`v5.0.2` (Cho phép xóa vĩnh viễn khách hàng kèm dữ liệu liên quan):**
    - Mở rộng `CustomerMeterService.DeleteMeterAsync(meterId, forceCascade)` trong [CustomerMeterService.cs](file:///c:/Users/ACER/Downloads/N1/DienChiNhanh/src/DienChiNhanh.Data/Services/CustomerMeterService.cs), hỗ trợ tham số `?force=true` trên `DELETE /api/meters/{meterId}` ([Program.cs](file:///c:/Users/ACER/Downloads/N1/DienChiNhanh/src/DienChiNhanh.Api/Program.cs)), [BranchApiClient.cs](file:///c:/Users/ACER/Downloads/N1/DienChiNhanh/src/DienChiNhanh.Desktop/ApiClient/BranchApiClient.cs) và [WebBridgeHandler.cs](file:///c:/Users/ACER/Downloads/N1/DienChiNhanh/src/DienChiNhanh.Desktop/WebBridge/WebBridgeHandler.cs) để xóa an toàn cả khách hàng chưa phát sinh lẫn khách hàng đã có hợp đồng/chỉ số/hóa đơn/thanh toán/lệnh cắt.
    - Mở khóa nút **Xóa** trong [CustomersView.tsx](file:///c:/Users/ACER/Downloads/N1/DienChiNhanh/src/DienChiNhanh.WebUI/src/views/CustomersView.tsx) kèm hộp thoại cảnh báo rõ trước khi xóa toàn bộ dữ liệu liên quan; bổ sung test tích hợp trong [Stage4AiAndUpdateTests.cs](file:///c:/Users/ACER/Downloads/N1/DienChiNhanh/tests/DienChiNhanh.Tests/Stage4AiAndUpdateTests.cs).
  - **`v5.0.3` (Gắn kết 1-1 mỗi tài khoản Khách hàng với 1 hộ đang mua điện & cô lập dữ liệu):**
    - Mở rộng `UserDto` & `SaveUserRequest` trong [Stage2Dtos.cs](file:///c:/Users/ACER/Downloads/N1/DienChiNhanh/src/DienChiNhanh.Data/Models/Stage2Dtos.cs); ràng buộc trong [AuthService.cs](file:///c:/Users/ACER/Downloads/N1/DienChiNhanh/src/DienChiNhanh.Data/Services/AuthService.cs) buộc tài khoản `Customer` phải gắn với 1 hộ đang mua điện (`IsActive = true`), chặn trùng hộ 1-1, hỗ trợ `DeleteUserAsync` + `DELETE /api/users/{userId}` và vô hiệu hóa đăng nhập nếu hộ bị ngừng/xóa.
    - Lọc dữ liệu hóa đơn/bản in theo `onlyCustomerId` ở [InvoiceService.cs](file:///c:/Users/ACER/Downloads/N1/DienChiNhanh/src/DienChiNhanh.Data/Services/InvoiceService.cs), [Program.cs](file:///c:/Users/ACER/Downloads/N1/DienChiNhanh/src/DienChiNhanh.Api/Program.cs) và [WebBridgeHandler.cs](file:///c:/Users/ACER/Downloads/N1/DienChiNhanh/src/DienChiNhanh.Desktop/WebBridge/WebBridgeHandler.cs); bổ sung chọn khách hàng 1-1 & nút xóa tài khoản ở [AdminView.tsx](file:///c:/Users/ACER/Downloads/N1/DienChiNhanh/src/DienChiNhanh.WebUI/src/views/AdminView.tsx) và mặc định tab hóa đơn cá nhân cho vai trò `Customer` ([Sidebar.tsx](file:///c:/Users/ACER/Downloads/N1/DienChiNhanh/src/DienChiNhanh.WebUI/src/components/Sidebar.tsx), [App.tsx](file:///c:/Users/ACER/Downloads/N1/DienChiNhanh/src/DienChiNhanh.WebUI/src/App.tsx), [InvoicesView.tsx](file:///c:/Users/ACER/Downloads/N1/DienChiNhanh/src/DienChiNhanh.WebUI/src/views/InvoicesView.tsx)).
  - **`v5.0.4` (Tạo tài khoản khách hàng đồng bộ khi thêm hộ mới, sửa lỗi logic & đồng bộ UI/RBAC):**
    - Bắt buộc nhập và tạo đồng bộ tài khoản đăng nhập khách hàng (`UserRole.Customer`, gắn 1-1 trong transaction) ngay trong form **Thêm hộ & công tơ mới** ([ManagementDtos.cs](file:///c:/Users/ACER/Downloads/N1/DienChiNhanh/src/DienChiNhanh.Data/Models/ManagementDtos.cs), [CustomerMeterService.cs](file:///c:/Users/ACER/Downloads/N1/DienChiNhanh/src/DienChiNhanh.Data/Services/CustomerMeterService.cs), [CustomersView.tsx](file:///c:/Users/ACER/Downloads/N1/DienChiNhanh/src/DienChiNhanh.WebUI/src/views/CustomersView.tsx)), hiển thị `@username` trên danh sách hộ và hỗ trợ đăng nhập xem hóa đơn cá nhân ngay lập tức.
    - Sửa các lỗi logic & đồng bộ UI/RBAC: loại trừ hóa đơn `Draft`/`PendingTaxCode`/`Adjusted` khỏi [ReportService.cs](file:///c:/Users/ACER/Downloads/N1/DienChiNhanh/src/DienChiNhanh.Data/Services/ReportService.cs), [DashboardService.cs](file:///c:/Users/ACER/Downloads/N1/DienChiNhanh/src/DienChiNhanh.Data/Services/DashboardService.cs) và [CustomerPortalService.cs](file:///c:/Users/ACER/Downloads/N1/DienChiNhanh/src/DienChiNhanh.Data/Services/CustomerPortalService.cs); bảo toàn `ContractId` & metadata Stage 5 khi đổi công tơ; sửa mã cảnh báo AI `SpikeAnomaly`; bảo toàn nhóm giá khác khi sửa biểu giá; hủy lệnh cắt & tái lập khi thu quầy; đồng bộ RBAC 3 tầng và kỳ mặc định `11/2026`.
    - Kết quả kiểm thử sau nâng phiên bản: `Build succeeded` (`0 Error(s)`, có cảnh báo NuGet `NU1903` ở gói trung gian `Microsoft.Bcl.Cryptography 10.0.2`) và **`82/82` tests** xanh trên SQL Server `.\SQLEXPRESS`.
  - **`v5.0.5` (Thanh toán online VietQR TPBank `10007032005`, thương hiệu `Electricity bill ProMax`, bỏ Trợ lý AI & khóa cấu hình SQL cho Admin):**
    - Hỗ trợ tài khoản `Customer` thanh toán hóa đơn trực tuyến bằng **VietQR động TPBank (`10007032005`)** với đúng số tiền hóa đơn, nội dung chuyển khoản tự động, nút chép nhanh và xác nhận gạch nợ ngay trên giao diện [InvoicesView.tsx](file:///c:/Users/ACER/Downloads/N1/DienChiNhanh/src/DienChiNhanh.WebUI/src/views/InvoicesView.tsx) (kèm đồng bộ mẫu in A4 [InvoiceDocumentBuilder.cs](file:///c:/Users/ACER/Downloads/N1/DienChiNhanh/src/DienChiNhanh.Desktop/Printing/InvoiceDocumentBuilder.cs), `/portal` [PortalHtml.cs](file:///c:/Users/ACER/Downloads/N1/DienChiNhanh/src/DienChiNhanh.Api/PortalHtml.cs) và ràng buộc cô lập `onlyCustomerId` ở [VietQrPaymentService.cs](file:///c:/Users/ACER/Downloads/N1/DienChiNhanh/src/DienChiNhanh.Data/Services/VietQrPaymentService.cs) / [Program.cs](file:///c:/Users/ACER/Downloads/N1/DienChiNhanh/src/DienChiNhanh.Api/Program.cs)).
    - Xóa hoàn toàn chức năng Trợ lý AI Insights (`AiAssistantView.tsx`, `AiAssistantService.cs`, endpoint `/api/ai/{ask,models,test}` và RPC `ai.*`, giữ nguyên OCR công tơ `MeterOcrService`); đổi tên hiển thị sang **Electricity bill ProMax** và xóa toàn bộ chữ `Mô phỏng`.
    - Giới hạn quyền xem thông tin máy chủ và chỉnh **Cấu hình kết nối SQL Server** chỉ dành riêng cho tài khoản `Admin` ở cả tầng WebUI ([Sidebar.tsx](file:///c:/Users/ACER/Downloads/N1/DienChiNhanh/src/DienChiNhanh.WebUI/src/components/Sidebar.tsx), [LoginView.tsx](file:///c:/Users/ACER/Downloads/N1/DienChiNhanh/src/DienChiNhanh.WebUI/src/views/LoginView.tsx), [CommandPalette.tsx](file:///c:/Users/ACER/Downloads/N1/DienChiNhanh/src/DienChiNhanh.WebUI/src/components/CommandPalette.tsx), [App.tsx](file:///c:/Users/ACER/Downloads/N1/DienChiNhanh/src/DienChiNhanh.WebUI/src/App.tsx)) lẫn RPC [WebBridgeHandler.cs](file:///c:/Users/ACER/Downloads/N1/DienChiNhanh/src/DienChiNhanh.Desktop/WebBridge/WebBridgeHandler.cs).
    - Kết quả kiểm thử sau nâng phiên bản `v5.0.5`: `Build succeeded` (`0 Error(s)`, cảnh báo NuGet `NU1903` ở gói trung gian `Microsoft.Bcl.Cryptography 10.0.2`) và **`79/79` tests** xanh trên SQL Server `.\SQLEXPRESS`.
  - **`v5.0.6` (Tích hợp tự động xác thực giao dịch TPBank qua SePay):**
    - Thêm cấu hình cục bộ bảo mật [SePayConfig.cs](file:///c:/Users/ACER/Downloads/N1/DienChiNhanh/src/DienChiNhanh.Data/SePayConfig.cs) (lưu API Token cục bộ ở `%LOCALAPPDATA%\DienChiNhanh\sepay-config.json` / `appsettings.Local.json`, không track Git) và dịch vụ [SePayVerificationService.cs](file:///c:/Users/ACER/Downloads/N1/DienChiNhanh/src/DienChiNhanh.Data/Services/SePayVerificationService.cs) hỗ trợ cả **SePay User API v1/v2 polling** lẫn **SePay Webhook** (`POST /api/v1/payments/sepay-webhook`, header `Authorization: Apikey ...`), chuẩn hóa nội dung chuyển khoản bỏ dấu gạch ngang, đối chiếu đủ tiền, gạch nợ idempotent (`SEPAY-...`), tự hủy lệnh cắt điện/tái lập cấp điện và ghi `NotificationLog`.
    - Nối endpoints API trong [Program.cs](file:///c:/Users/ACER/Downloads/N1/DienChiNhanh/src/DienChiNhanh.Api/Program.cs), [BranchApiClient.cs](file:///c:/Users/ACER/Downloads/N1/DienChiNhanh/src/DienChiNhanh.Desktop/ApiClient/BranchApiClient.cs), [WebBridgeHandler.cs](file:///c:/Users/ACER/Downloads/N1/DienChiNhanh/src/DienChiNhanh.Desktop/WebBridge/WebBridgeHandler.cs); nâng cấp modal VietQR trong [InvoicesView.tsx](file:///c:/Users/ACER/Downloads/N1/DienChiNhanh/src/DienChiNhanh.WebUI/src/views/InvoicesView.tsx) tự động kiểm tra giao dịch mỗi 5 giây + nút **Kiểm tra giao dịch ngay**, và bổ sung tab **Cấu hình SePay** cho Admin trong [AdminView.tsx](file:///c:/Users/ACER/Downloads/N1/DienChiNhanh/src/DienChiNhanh.WebUI/src/views/AdminView.tsx).
    - Bổ sung test tự động trong [Stage5WorkflowAndApiTests.cs](file:///c:/Users/ACER/Downloads/N1/DienChiNhanh/tests/DienChiNhanh.Tests/Stage5WorkflowAndApiTests.cs); kết quả kiểm thử `v5.0.6`: `Build succeeded` (`0 Error(s)`) và **`81/81` tests** xanh trên SQL Server `.\SQLEXPRESS`.
  - **`v5.0.7` (Đồng bộ tài liệu, chuỗi phiên bản & phát hành bản cập nhật `v5.0.7`):**
    - Đồng bộ toàn bộ tài liệu dự án (`README.md`, `AGENTS.md`, `BAT-DAU.md`, `PROMPT-TRIEN-KHAI.md`, `docs/*.md`, `.agents/skills/wpf-desktop/SKILL.md`), cập nhật thông báo OCR trong [MeterOcrService.cs](file:///c:/Users/ACER/Downloads/N1/DienChiNhanh/src/DienChiNhanh.Data/Services/MeterOcrService.cs) và nâng số phiên bản lên `5.0.7` ở các `.csproj`, `Program.cs`, `GeminiApiHelper.cs`, `AppUpdateService.cs`, `WebBridgeHandler.cs`, `Sidebar.tsx`, `TitleBar.tsx`, `build-release.ps1`.
    - Kiểm chứng thực tế: `npm run build` sinh `Assets/webui/index.html` (`573.48 kB`, `gzip: 140.24 kB`, `3.60 s`); `dotnet build DienChiNhanh.sln -c Release` (`0 Error(s)`, `15.88 s`); `dotnet test DienChiNhanh.sln -c Release --no-build` đạt **`81/81` Passed** (`32 s`) trên SQL Server `.\SQLEXPRESS` với `0` CSDL test tạm còn sót.
  - **`v5.0.8` (Bỏ điền nhanh tài khoản mẫu, thêm hotline hỗ trợ `0346 902 527`, Admin xem & đổi mật khẩu mọi tài khoản):**
    - Bổ sung [PasswordProtector.cs](file:///c:/Users/ACER/Downloads/N1/DienChiNhanh/src/DienChiNhanh.Core/Security/PasswordProtector.cs) (AES-256-GCM) và cột `EncryptedPassword` trên [AppUser.cs](file:///c:/Users/ACER/Downloads/N1/DienChiNhanh/src/DienChiNhanh.Core/Entities/AppUser.cs) kèm EF Core migration `AddEncryptedPasswordToAppUser` và cập nhật `docs/sql-server-schema.sql`; cập nhật [DatabaseInitializer.cs](file:///c:/Users/ACER/Downloads/N1/DienChiNhanh/src/DienChiNhanh.Data/DatabaseInitializer.cs) (seed + backfill không ghi đè mật khẩu đã đổi), [CustomerMeterService.cs](file:///c:/Users/ACER/Downloads/N1/DienChiNhanh/src/DienChiNhanh.Data/Services/CustomerMeterService.cs) và [AuthService.cs](file:///c:/Users/ACER/Downloads/N1/DienChiNhanh/src/DienChiNhanh.Data/Services/AuthService.cs) (`GetUserByCustomerIdAsync`, `ChangeUserPasswordAsync`, chỉ giải mã `CurrentPassword` cho API/RPC `AdminOnly`).
    - Mở rộng [Program.cs](file:///c:/Users/ACER/Downloads/N1/DienChiNhanh/src/DienChiNhanh.Api/Program.cs) (`GET /api/users/by-customer/{customerId}`, `POST /api/users/{userId}/password`), [BranchApiClient.cs](file:///c:/Users/ACER/Downloads/N1/DienChiNhanh/src/DienChiNhanh.Desktop/ApiClient/BranchApiClient.cs), [WebBridgeHandler.cs](file:///c:/Users/ACER/Downloads/N1/DienChiNhanh/src/DienChiNhanh.Desktop/WebBridge/WebBridgeHandler.cs) (`users.getByCustomer`, `users.changePassword`) và cập nhật hotline `0346 902 527` trên [PortalHtml.cs](file:///c:/Users/ACER/Downloads/N1/DienChiNhanh/src/DienChiNhanh.Api/PortalHtml.cs).
    - Nâng cấp WebUI: bỏ khối điền nhanh tài khoản mẫu & thêm khối **Liên hệ hỗ trợ khách hàng (`0346 902 527`)** trong [LoginView.tsx](file:///c:/Users/ACER/Downloads/N1/DienChiNhanh/src/DienChiNhanh.WebUI/src/views/LoginView.tsx) và [Sidebar.tsx](file:///c:/Users/ACER/Downloads/N1/DienChiNhanh/src/DienChiNhanh.WebUI/src/components/Sidebar.tsx); thêm xem/ẩn/sao chép & đổi mật khẩu cho Admin trên cả [AdminView.tsx](file:///c:/Users/ACER/Downloads/N1/DienChiNhanh/src/DienChiNhanh.WebUI/src/views/AdminView.tsx) lẫn [CustomersView.tsx](file:///c:/Users/ACER/Downloads/N1/DienChiNhanh/src/DienChiNhanh.WebUI/src/views/CustomersView.tsx).
    - Nâng phiên bản `5.0.8` và bổ sung 3 kiểm thử mới trong [Stage5WorkflowAndApiTests.cs](file:///c:/Users/ACER/Downloads/N1/DienChiNhanh/tests/DienChiNhanh.Tests/Stage5WorkflowAndApiTests.cs); kết quả chạy thật: `npm run build` (`586.30 kB`, `3.22 s`), `dotnet build DienChiNhanh.sln -c Release` (`0 Error(s)`, `13.72 s`), **`dotnet test` đạt `84/84` Passed** (`38 s`) trên SQL Server `.\SQLEXPRESS`, `0` CSDL test tạm còn sót.
  - **`v5.0.9` (2026-12-12 – Tự động lập & xuất Hợp đồng mua bán điện `.docx`/`.doc`, `.pdf` và Hợp đồng điện tử `.html`/`.xml` khi đăng ký khách hàng mới):**
    - **Lõi tạo tài liệu thuần .NET (`DienChiNhanh.Core`):** Tạo [ContractDocumentData.cs](file:///c:/Users/ACER/Downloads/N1/DienChiNhanh/src/DienChiNhanh.Core/Contracts/ContractDocumentData.cs) và [ContractDocumentGenerator.cs](file:///c:/Users/ACER/Downloads/N1/DienChiNhanh/src/DienChiNhanh.Core/Contracts/ContractDocumentGenerator.cs) sinh file Word `.docx` (OOXML `ZipArchive`), `.doc` (HTML Word), bản thể hiện Hợp đồng điện tử khổ A4 `.html` (kèm chữ ký số SHA-256, mã HĐĐT `EHD-...`, QR SVG nội tuyến, hotline `0346 902 527`) và tệp dữ liệu `.xml` (`<HopDongDienTu>`).
    - **Data & API (`DienChiNhanh.Data`, `DienChiNhanh.Api`):** Mở rộng [ManagementDtos.cs](file:///c:/Users/ACER/Downloads/N1/DienChiNhanh/src/DienChiNhanh.Data/Models/ManagementDtos.cs), [Stage5Dtos.cs](file:///c:/Users/ACER/Downloads/N1/DienChiNhanh/src/DienChiNhanh.Data/Models/Stage5Dtos.cs), [CustomerMeterService.cs](file:///c:/Users/ACER/Downloads/N1/DienChiNhanh/src/DienChiNhanh.Data/Services/CustomerMeterService.cs) (tự động tạo `ElectricityContract` + `ContractPurpose = 100%` gắn công tơ khi tạo khách hàng mới, lưu `CccdMst`/`Phone`/`Email`/`HouseholdCount`) và [ContractService.cs](file:///c:/Users/ACER/Downloads/N1/DienChiNhanh/src/DienChiNhanh.Data/Services/ContractService.cs) (`GetContractDocumentAsync`); bổ sung 5 endpoint `/api/v1/contracts/{customerId}/{document,docx,doc,electronic-html,electronic-xml}` kèm cô lập khách hàng (`403 Forbidden`) trong [Program.cs](file:///c:/Users/ACER/Downloads/N1/DienChiNhanh/src/DienChiNhanh.Api/Program.cs).
    - **Desktop & WebUI (`DienChiNhanh.Desktop`, `DienChiNhanh.WebUI`):** Tạo [ContractDocumentBuilder.cs](file:///c:/Users/ACER/Downloads/N1/DienChiNhanh/src/DienChiNhanh.Desktop/Printing/ContractDocumentBuilder.cs), [ContractPdfExporter.cs](file:///c:/Users/ACER/Downloads/N1/DienChiNhanh/src/DienChiNhanh.Desktop/Printing/ContractPdfExporter.cs) (`WebView2 PrintToPdfAsync` khổ A4) và [ContractPrintPreviewWindow.xaml](file:///c:/Users/ACER/Downloads/N1/DienChiNhanh/src/DienChiNhanh.Desktop/Views/ContractPrintPreviewWindow.xaml); bổ sung 6 RPC `contracts.*` trong [WebBridgeHandler.cs](file:///c:/Users/ACER/Downloads/N1/DienChiNhanh/src/DienChiNhanh.Desktop/WebBridge/WebBridgeHandler.cs) và [BranchApiClient.cs](file:///c:/Users/ACER/Downloads/N1/DienChiNhanh/src/DienChiNhanh.Desktop/ApiClient/BranchApiClient.cs); tạo [ContractExportModal.tsx](file:///c:/Users/ACER/Downloads/N1/DienChiNhanh/src/DienChiNhanh.WebUI/src/components/ContractExportModal.tsx) tự động bật ngay sau khi đăng ký khách hàng mới ở [CustomersView.tsx](file:///c:/Users/ACER/Downloads/N1/DienChiNhanh/src/DienChiNhanh.WebUI/src/views/CustomersView.tsx), đồng thời tích hợp vào [Stage5OperationsView.tsx](file:///c:/Users/ACER/Downloads/N1/DienChiNhanh/src/DienChiNhanh.WebUI/src/views/Stage5OperationsView.tsx) và nút **Hợp đồng của tôi** ở [InvoicesView.tsx](file:///c:/Users/ACER/Downloads/N1/DienChiNhanh/src/DienChiNhanh.WebUI/src/views/InvoicesView.tsx).
    - **Kiểm thử thực tế:** Bổ sung 4 kiểm thử mới trong [ContractExportTests.cs](file:///c:/Users/ACER/Downloads/N1/DienChiNhanh/tests/DienChiNhanh.Tests/ContractExportTests.cs). Kết quả chạy thật: `npm run build` sinh `Assets/webui/index.html` (`605.97 kB`, `gzip: 146.14 kB`, `3.11s`); `dotnet build DienChiNhanh.sln -c Release` đạt `0 Error(s)` (`4.76s`); `dotnet test DienChiNhanh.sln -c Release --no-build --verbosity minimal` trên `.\SQLEXPRESS` đạt **`88/88` Passed** (`Failed: 0, Skipped: 0`, `35s`) và `0` CSDL `DienChiNhanh_Test_*` còn sót. *(Lưu ý: Xuất PDF trực tiếp qua `WebView2.PrintToPdfAsync` và mở hộp thoại lưu tệp cần kiểm tra trực quan khi chạy `DienChiNhanh.Desktop` trên Windows.)*
  - **2026-12-12 (Sửa triệt để 4 lỗi logic nghiệp vụ sau rà soát toàn dự án):**
    - **Lỗi 1 (`InvoiceService`):** Nâng cấp `PreviewByReadingAsync` và `IssueInternalAsync` dùng chung `CalculateForReadingAsync` qua `TariffCalculator.CalculateAdvanced` để tính đúng `HouseholdCount` ($N_{\text{hộ}}$), phân bổ đa mục đích (`%`) và 3 khung giờ (`BT/CĐ/TĐ`) (vẫn tương thích ngược biểu giá Kinh doanh bậc thang tự tạo).
    - **Lỗi 2 (`ReadingService`):** Nâng cấp `SaveDraftReadingAsync` tính sản lượng qua `TariffCalculator.CalculateConsumption` (áp dụng `Multiplier` `HSN`) và tự động đánh giá cảnh báo `±30%` / `0 kWh` qua `InspectionService.EvaluateAnomaly` (gắn `AnomalyWarning`, `DeviationPercent`, `AnomalyReason`); đồng bộ 2 ca test M3 (`0 kWh` và `60 kWh`) trong [WorkflowIntegrationTests.cs](file:///c:/Users/ACER/Downloads/N1/DienChiNhanh/tests/DienChiNhanh.Tests/WorkflowIntegrationTests.cs) qua bước duyệt phúc tra.
    - **Lỗi 3 (`CustomerPortalService` & `/api/public/lookup`):** Loại trừ hóa đơn `Draft`, `PendingTaxCode` (`CHO_CAP_MA`) và `Adjusted` khỏi [CustomerPortalService.cs](file:///c:/Users/ACER/Downloads/N1/DienChiNhanh/src/DienChiNhanh.Data/Services/CustomerPortalService.cs) và `GET /api/public/lookup` trong [Program.cs](file:///c:/Users/ACER/Downloads/N1/DienChiNhanh/src/DienChiNhanh.Api/Program.cs), hiển thị đúng hóa đơn thay thế khi hóa đơn gốc bị `Adjusted`.
    - **Lỗi 4 (`InvoiceService` – Cô lập khách hàng):** Chặn vai trò `Customer` (`onlyCustomerId`) thấy chỉ số/hóa đơn `Draft` hoặc `PendingTaxCode`/`Adjusted` trong `GetItemsByPeriodAsync`, `GetDetailAsync` và `PreviewByReadingAsync`.
    - **Kiểm thử hồi quy thực tế:** Bổ sung 4 test tích hợp trong [LogicFixesRegressionTests.cs](file:///c:/Users/ACER/Downloads/N1/DienChiNhanh/tests/DienChiNhanh.Tests/LogicFixesRegressionTests.cs); `dotnet build DienChiNhanh.sln -c Release` (`0 Error(s)`, `8.76s`), `dotnet test DienChiNhanh.sln -c Release --no-build --verbosity minimal` trên `.\SQLEXPRESS` đạt **`92/92` Passed** (`Failed: 0, Skipped: 0`, `35s`), `0` CSDL `DienChiNhanh_Test_*` còn sót.
  - **`v5.0.10` (2026-12-12 – Giới hạn SĐT 10 số, xem & xuất Hợp đồng đã ký tại Mục 5, Admin xóa tài khoản dưới quyền tại Mục 07, Pop-up thanh toán thành công + Lịch sử & PDF xác nhận thanh toán cho Khách hàng):**
    - **Giới hạn `Số điện thoại` tối đa 10 chữ số:** Chặn nhập ký tự không phải số và cắt tối đa 10 chữ số trên [CustomersView.tsx](file:///c:/Users/ACER/Downloads/N1/DienChiNhanh/src/DienChiNhanh.WebUI/src/views/CustomersView.tsx) (kèm bộ đếm `x/10`) và [PortalHtml.cs](file:///c:/Users/ACER/Downloads/N1/DienChiNhanh/src/DienChiNhanh.Api/PortalHtml.cs); đồng thời kiểm tra nghiêm ngặt ở tầng dịch vụ trong [CustomerMeterService.cs](file:///c:/Users/ACER/Downloads/N1/DienChiNhanh/src/DienChiNhanh.Data/Services/CustomerMeterService.cs) (`SaveAsync`) và [CustomerPortalService.cs](file:///c:/Users/ACER/Downloads/N1/DienChiNhanh/src/DienChiNhanh.Data/Services/CustomerPortalService.cs) (`SubmitRequestAsync`).
    - **Mục 5 (`Nghiệp vụ Electricity bill ProMax`) – Xem & xuất Hợp đồng đã ký:** Cập nhật [ContractDocumentGenerator.cs](file:///c:/Users/ACER/Downloads/N1/DienChiNhanh/src/DienChiNhanh.Core/Contracts/ContractDocumentGenerator.cs) và [ContractExportModal.tsx](file:///c:/Users/ACER/Downloads/N1/DienChiNhanh/src/DienChiNhanh.WebUI/src/components/ContractExportModal.tsx) hiển thị rõ huy hiệu **`ĐÃ KÝ XÁC THỰC`** kèm ngày ký; nâng cấp bảng hợp đồng & thêm khung **"Hợp đồng đã ký đang chọn"** trong [Stage5OperationsView.tsx](file:///c:/Users/ACER/Downloads/N1/DienChiNhanh/src/DienChiNhanh.WebUI/src/views/Stage5OperationsView.tsx) cho phép chọn dòng, xem chi tiết và xuất trực tiếp `.docx`, `.doc`, `.pdf` đã ký.
    - **Mục 07 (`Quản trị tài khoản & Nhật ký thao tác`) – Admin xóa tài khoản dưới quyền:** Bổ sung cột **Thao tác** với nút **Xóa** trực tiếp trên từng dòng tài khoản dưới quyền trong [AdminView.tsx](file:///c:/Users/ACER/Downloads/N1/DienChiNhanh/src/DienChiNhanh.WebUI/src/views/AdminView.tsx) cùng hộp thoại `ConfirmModal` xác nhận đích danh (`@username`, họ tên, vai trò), đồng bộ chặn tự xóa chính mình & Admin hoạt động cuối cùng qua [AuthService.cs](file:///c:/Users/ACER/Downloads/N1/DienChiNhanh/src/DienChiNhanh.Data/Services/AuthService.cs).
    - **Quyền Khách hàng – Pop-up thanh toán thành công (chỉ tắt khi bấm `OK`), Lịch sử đã thanh toán & Giấy xác nhận thanh toán PDF:** Tạo [PaymentReceiptGenerator.cs](file:///c:/Users/ACER/Downloads/N1/DienChiNhanh/src/DienChiNhanh.Core/Billing/PaymentReceiptGenerator.cs) (A4 **GIẤY XÁC NHẬN THANH TOÁN TIỀN ĐIỆN**, huy hiệu `ĐÃ THANH TOÁN ĐỦ`, số tiền bằng chữ, QR SVG + SHA-256); mở rộng [BillingDtos.cs](file:///c:/Users/ACER/Downloads/N1/DienChiNhanh/src/DienChiNhanh.Data/Models/BillingDtos.cs) (`PaidInvoiceHistoryItemDto`, `BankReferenceCode`, `ToPaymentReceiptData`) và [InvoiceService.cs](file:///c:/Users/ACER/Downloads/N1/DienChiNhanh/src/DienChiNhanh.Data/Services/InvoiceService.cs) (`GetPaidHistoryAsync` qua mọi kỳ, cô lập `onlyCustomerId`); bổ sung `GET /api/invoices/paid-history` & `GET /api/v1/payments/{id}/receipt-html` trong [Program.cs](file:///c:/Users/ACER/Downloads/N1/DienChiNhanh/src/DienChiNhanh.Api/Program.cs), [BranchApiClient.cs](file:///c:/Users/ACER/Downloads/N1/DienChiNhanh/src/DienChiNhanh.Desktop/ApiClient/BranchApiClient.cs), RPC `invoices.paidHistory` & `payments.exportReceiptPdf` trong [WebBridgeHandler.cs](file:///c:/Users/ACER/Downloads/N1/DienChiNhanh/src/DienChiNhanh.Desktop/WebBridge/WebBridgeHandler.cs); nâng cấp [InvoicesView.tsx](file:///c:/Users/ACER/Downloads/N1/DienChiNhanh/src/DienChiNhanh.WebUI/src/views/InvoicesView.tsx) với pop-up **`Thanh toán thành công!`** (chỉ đóng khi nhấn `OK`), tab **Lịch sử đã thanh toán** và nút xuất PDF xác nhận thanh toán.
    - **Kiểm thử thực tế:** Bổ sung 4 kiểm thử mới trong [V5010FeatureTests.cs](file:///c:/Users/ACER/Downloads/N1/DienChiNhanh/tests/DienChiNhanh.Tests/V5010FeatureTests.cs). Kết quả chạy thật: `npm run build` sinh `Assets/webui/index.html` (`630.28 kB`, `gzip: 150.60 kB`, `3.22s`); `dotnet build DienChiNhanh.sln -c Release` đạt `0 Error(s)` (`5.87s`); `dotnet test DienChiNhanh.sln -c Release --no-build --verbosity minimal` trên `.\SQLEXPRESS` đạt **`96/96` Passed** (`Failed: 0, Skipped: 0`, `37s`), `0` CSDL `DienChiNhanh_Test_*` còn sót. *(Lưu ý: Thao tác hộp thoại lưu tệp `SaveFileDialog` và mở file `.pdf` thật trên `WebView2.PrintToPdfAsync` cần kiểm tra trực quan khi chạy ứng dụng Desktop trên Windows.)*
  - **`v5.0.11` (2026-12-12 – Đồng bộ địa chỉ chi nhánh / phần mềm thành `FBU Hà Nội-31-DVH`):**
    - **Chứng từ PDF/Word/XML/HĐĐT & giao diện:** Cập nhật địa chỉ đơn vị bán điện mặc định thành **`FBU Hà Nội-31-DVH`** trong [PaymentReceiptGenerator.cs](file:///c:/Users/ACER/Downloads/N1/DienChiNhanh/src/DienChiNhanh.Core/Billing/PaymentReceiptGenerator.cs) (Giấy xác nhận thanh toán PDF) và [ContractDocumentData.cs](file:///c:/Users/ACER/Downloads/N1/DienChiNhanh/src/DienChiNhanh.Core/Contracts/ContractDocumentData.cs) (tự động đồng bộ sang Hợp đồng `.docx`, `.doc`, `.html`/`.pdf`, `.xml` qua [ContractDocumentGenerator.cs](file:///c:/Users/ACER/Downloads/N1/DienChiNhanh/src/DienChiNhanh.Core/Contracts/ContractDocumentGenerator.cs) và [ContractDocumentBuilder.cs](file:///c:/Users/ACER/Downloads/N1/DienChiNhanh/src/DienChiNhanh.Desktop/Printing/ContractDocumentBuilder.cs)); bổ sung hiển thị `FBU Hà Nội-31-DVH` vào HTML & XML `<NBan>` của HĐĐT trong [EInvoiceService.cs](file:///c:/Users/ACER/Downloads/N1/DienChiNhanh/src/DienChiNhanh.Data/Services/EInvoiceService.cs), bản in A4 [InvoiceDocumentBuilder.cs](file:///c:/Users/ACER/Downloads/N1/DienChiNhanh/src/DienChiNhanh.Desktop/Printing/InvoiceDocumentBuilder.cs), Cổng khách hàng [PortalHtml.cs](file:///c:/Users/ACER/Downloads/N1/DienChiNhanh/src/DienChiNhanh.Api/PortalHtml.cs) và chân thanh bên [Sidebar.tsx](file:///c:/Users/ACER/Downloads/N1/DienChiNhanh/src/DienChiNhanh.WebUI/src/components/Sidebar.tsx).
    - **Kiểm thử thực tế (`v5.0.11`):** Bổ sung kiểm tra `FBU Hà Nội-31-DVH` trong [ContractExportTests.cs](file:///c:/Users/ACER/Downloads/N1/DienChiNhanh/tests/DienChiNhanh.Tests/ContractExportTests.cs) và [V5010FeatureTests.cs](file:///c:/Users/ACER/Downloads/N1/DienChiNhanh/tests/DienChiNhanh.Tests/V5010FeatureTests.cs). Kết quả chạy thật: `npm run build` sinh `Assets/webui/index.html` (`630.43 kB`, `gzip: 150.63 kB`, `3.42s`); `dotnet build DienChiNhanh.sln -c Release` đạt `0 Error(s)` (`17.49s`); `dotnet test DienChiNhanh.sln -c Release --no-build --verbosity minimal` trên `.\SQLEXPRESS` đạt **`96/96` Passed** (`Failed: 0, Skipped: 0`, `57s`), `0` CSDL `DienChiNhanh_Test_*` còn sót.

## 19/12/2026 – Sửa nghiệp vụ và đóng gói lại v5.0.11

- Chuyển xem trước, phát hành và tính nháp HĐĐT sang `PeriodBilling` và `TariffCalculator`. Tách giá theo ngày và nhóm sử dụng. Phân bổ các thanh ghi ba giờ theo kWh còn lại và giữ đủ ba chỉ số sau phúc tra. Tính lại nháp giữ nguyên ID. Chặn phát hành nháp khi chỉ số đã thay đổi.
- Loại bỏ thao tác gạch nợ mô phỏng trên giao diện và Bridge. Chặn dùng thu tại quầy để xác nhận chuyển khoản. Kiểm tra trạng thái được thu, xác thực webhook, tài khoản nhận SePay, mã giao dịch, mã hóa đơn và số tiền. Tập trung kiểm tra nợ và lập lệnh tái cấp trong cùng giao dịch thu tiền.
- Giới hạn dữ liệu theo tài khoản, bảo vệ cổng tra cứu, chứng từ và API nội bộ. SignalR dành cho nhân viên. Thu hồi phiên cũ và bỏ khóa JWT, khóa webhook, mật khẩu kết nối SQL mặc định trong gói.
- Kiểm tra hạn nợ, phê duyệt, thời gian báo trước 24 giờ, mã niêm và loại lệnh. Chỉ xác nhận tái cấp sau khi kiểm tra lại nợ. Bảo toàn số dư khi điều chỉnh và khoản đã thu khi thay thế cùng tổng tiền.
- Đã build WebUI, build .NET, chạy 126/126 ca đạt trên `.\SQLEXPRESS`, publish Desktop và API win-x64, đối chiếu SHA-256, thử API từ bản phát hành và dọn CSDL tạm. Chi tiết trong [biên bản nghiệm thu](docs/nghiem-thu.md) và [hướng dẫn cấu hình](docs/phat-hanh.md).

## 19/12/2026 – Chuẩn bị phát hành v5.0.12

- Đồng bộ phiên bản API, Desktop, WebUI và script đóng gói. Bản này bao gồm các sửa lỗi ngày 19/12 ở trên. Giữ lịch sử v5.0.11.
- Build lại WebUI và solution Release thành công. Chạy 126/126 ca kiểm thử đạt trên SQL Server Express. Xem [biên bản kiểm thử](docs/nghiem-thu.md).
- Khi cập nhật từ bản cũ, kiểm tra cấu hình SQL cục bộ và khóa webhook riêng theo [hướng dẫn phát hành](docs/phat-hanh.md).
