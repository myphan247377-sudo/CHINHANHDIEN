using DienChiNhanh.Core.Entities;
using DienChiNhanh.Core.Security;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace DienChiNhanh.Data;

public sealed record SqlServerTestResult(string ServerVersion, bool DatabaseExists);

/// <summary>
/// Khởi tạo cơ sở dữ liệu Microsoft SQL Server, áp EF migrations, Stored Procedure và nạp dữ liệu chuẩn N1.docx đúng một lần.
/// </summary>
public static class DatabaseInitializer
{
    public static async Task InitializeAsync(
        IDbContextFactory<AppDbContext> contextFactory,
        CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        await db.Database.MigrateAsync(cancellationToken);
        await SeedDemoDataIfEmptyAsync(db, cancellationToken);
    }

    public static async Task<SqlServerTestResult> TestServerConnectionAsync(
        DatabaseConnectionSettings settings,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var targetConnStr = DatabaseConfig.BuildConnectionString(settings, connectToMaster: false);
            var version = await QueryServerVersionAsync(targetConnStr, cancellationToken);
            return new SqlServerTestResult(version, DatabaseExists: true);
        }
        catch (SqlException ex) when (ex.Number == 4060)
        {
            var masterConnStr = DatabaseConfig.BuildConnectionString(settings, connectToMaster: true);
            var version = await QueryServerVersionAsync(masterConnStr, cancellationToken);
            return new SqlServerTestResult(version, DatabaseExists: false);
        }
    }

    private static async Task<string> QueryServerVersionAsync(
        string connectionString,
        CancellationToken cancellationToken)
    {
        await using var conn = new SqlConnection(connectionString);
        await conn.OpenAsync(cancellationToken);

        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT CAST(@@VERSION AS nvarchar(200))";

        var raw = await cmd.ExecuteScalarAsync(cancellationToken) as string;
        if (string.IsNullOrWhiteSpace(raw))
        {
            return "Microsoft SQL Server";
        }

        return raw.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.Trim()
            ?? "Microsoft SQL Server";
    }

    private static async Task SeedDemoDataIfEmptyAsync(AppDbContext db, CancellationToken cancellationToken)
    {
        // 1. Trạm biến áp & Tuyến ghi
        if (!await db.Substations.AnyAsync(cancellationToken))
        {
            var tba = new Substation
            {
                Code = "TBA-Q1-01",
                Name = "Trạm biến áp phân phối Quận 1 - 01",
                Area = "Phường Bến Nghé – Đa Kao, Quận 1",
                CapacityKva = 630,
                IsActive = true,
                Routes =
                [
                    new ReadingRoute
                    {
                        Code = "TG-Q1-01",
                        Name = "Tuyến ghi 01 – Khu dân cư trung tâm",
                        AssignedReaderUsername = "ghidien",
                        StandardReadingDay = 15,
                        IsActive = true
                    },
                    new ReadingRoute
                    {
                        Code = "TG-Q1-02",
                        Name = "Tuyến ghi 02 – Thương mại & Dịch vụ",
                        AssignedReaderUsername = "ghidien",
                        StandardReadingDay = 15,
                        IsActive = true
                    }
                ]
            };
            db.Substations.Add(tba);
            await db.SaveChangesAsync(cancellationToken);
        }

        // 2. Nhóm giá điện (7 nhóm chuẩn N1.docx)
        if (!await db.TariffGroups.AnyAsync(cancellationToken))
        {
            db.TariffGroups.AddRange(
                new TariffGroup { Code = "SH", Name = "Sinh hoạt bậc thang", PricingMode = TariffPricingMode.Tiered, LegacyCustomerType = CustomerType.Household },
                new TariffGroup { Code = "SX", Name = "Sản xuất", PricingMode = TariffPricingMode.ThreeTimeSlot, LegacyCustomerType = CustomerType.Business },
                new TariffGroup { Code = "KD_LUUTRU", Name = "Kinh doanh – Lưu trú du lịch", PricingMode = TariffPricingMode.ThreeTimeSlot, LegacyCustomerType = CustomerType.Business },
                new TariffGroup { Code = "KD_TRAMSAC", Name = "Kinh doanh – Trạm sạc xe điện", PricingMode = TariffPricingMode.ThreeTimeSlot, LegacyCustomerType = CustomerType.Business },
                new TariffGroup { Code = "KD_KHAC", Name = "Kinh doanh khác (TM, DV, NH...)", PricingMode = TariffPricingMode.ThreeTimeSlot, LegacyCustomerType = CustomerType.Business },
                new TariffGroup { Code = "HCSN_YT", Name = "HCSN – Bệnh viện, trường học", PricingMode = TariffPricingMode.Flat, LegacyCustomerType = CustomerType.Business },
                new TariffGroup { Code = "HCSN_CS", Name = "HCSN – Chiếu sáng công cộng, CQ", PricingMode = TariffPricingMode.Flat, LegacyCustomerType = CustomerType.Business });
            await db.SaveChangesAsync(cancellationToken);
        }

        var groups = await db.TariffGroups.ToDictionaryAsync(g => g.Code, cancellationToken);

        // 3. Phiên bản biểu giá: QĐ 1279/QĐ-BCT (cũ 6 bậc) & QĐ 2892/QĐ-BCT (mới 5 bậc + ngoài SH 3 giá, VAT 8%)
        if (!await db.TariffVersions.AnyAsync(cancellationToken))
        {
            var shId = groups["SH"].Id;
            var sxId = groups["SX"].Id;
            var luuTruId = groups["KD_LUUTRU"].Id;
            var tramSacId = groups["KD_TRAMSAC"].Id;
            var kdKhacId = groups["KD_KHAC"].Id;
            var hcsnYtId = groups["HCSN_YT"].Id;
            var hcsnCsId = groups["HCSN_CS"].Id;

            var qd1279 = new TariffVersion
            {
                CustomerType = CustomerType.Household,
                DecisionNumber = "1279/QĐ-BCT",
                EffectiveFrom = new DateOnly(2025, 5, 10),
                EffectiveTo = new DateOnly(2026, 10, 31),
                SourceLabel = "QĐ 1279/QĐ-BCT (Sinh hoạt 6 bậc cũ – VAT 8%)",
                VatBasisPoints = 800,
                IsActive = false,
                ApprovedBy = "giamdoc",
                ApprovedAt = new DateTime(2025, 5, 10, 8, 0, 0, DateTimeKind.Utc),
                CreatedAt = DateTime.UtcNow,
                Tiers =
                [
                    CreateTier(shId, VoltageLevel.Low, TariffTimeSlot.TieredOrFlat, 1, 0, 50, 1984),
                    CreateTier(shId, VoltageLevel.Low, TariffTimeSlot.TieredOrFlat, 2, 51, 100, 2050),
                    CreateTier(shId, VoltageLevel.Low, TariffTimeSlot.TieredOrFlat, 3, 101, 200, 2380),
                    CreateTier(shId, VoltageLevel.Low, TariffTimeSlot.TieredOrFlat, 4, 201, 300, 2998),
                    CreateTier(shId, VoltageLevel.Low, TariffTimeSlot.TieredOrFlat, 5, 301, 400, 3350),
                    CreateTier(shId, VoltageLevel.Low, TariffTimeSlot.TieredOrFlat, 6, 401, null, 3460)
                ]
            };

            var qd2892 = new TariffVersion
            {
                CustomerType = CustomerType.Household,
                DecisionNumber = "2892/QĐ-BCT",
                EffectiveFrom = new DateOnly(2026, 11, 1),
                EffectiveTo = null,
                SourceLabel = "QĐ 2892/QĐ-BCT (Sinh hoạt 5 bậc & Ngoài SH – VAT 8%)",
                VatBasisPoints = 800,
                IsActive = true,
                ApprovedBy = "giamdoc",
                ApprovedAt = new DateTime(2026, 10, 31, 9, 0, 0, DateTimeKind.Utc),
                CreatedAt = DateTime.UtcNow,
                Tiers =
                [
                    // Sinh hoạt 5 bậc
                    CreateTier(shId, VoltageLevel.Low, TariffTimeSlot.TieredOrFlat, 1, 0, 100, 1901),
                    CreateTier(shId, VoltageLevel.Low, TariffTimeSlot.TieredOrFlat, 2, 101, 200, 2289),
                    CreateTier(shId, VoltageLevel.Low, TariffTimeSlot.TieredOrFlat, 3, 201, 400, 2894),
                    CreateTier(shId, VoltageLevel.Low, TariffTimeSlot.TieredOrFlat, 4, 401, 700, 3456),
                    CreateTier(shId, VoltageLevel.Low, TariffTimeSlot.TieredOrFlat, 5, 701, null, 3844),

                    // Sản xuất (4 cấp điện áp × 3 khung giờ)
                    CreateSlot(sxId, VoltageLevel.ExtraHigh, TariffTimeSlot.Normal, 1771),
                    CreateSlot(sxId, VoltageLevel.ExtraHigh, TariffTimeSlot.OffPeak, 1101),
                    CreateSlot(sxId, VoltageLevel.ExtraHigh, TariffTimeSlot.Peak, 3110),
                    CreateSlot(sxId, VoltageLevel.High, TariffTimeSlot.Normal, 1792),
                    CreateSlot(sxId, VoltageLevel.High, TariffTimeSlot.OffPeak, 1123),
                    CreateSlot(sxId, VoltageLevel.High, TariffTimeSlot.Peak, 3218),
                    CreateSlot(sxId, VoltageLevel.Medium, TariffTimeSlot.Normal, 1814),
                    CreateSlot(sxId, VoltageLevel.Medium, TariffTimeSlot.OffPeak, 1166),
                    CreateSlot(sxId, VoltageLevel.Medium, TariffTimeSlot.Peak, 3348),
                    CreateSlot(sxId, VoltageLevel.Low, TariffTimeSlot.Normal, 1966),
                    CreateSlot(sxId, VoltageLevel.Low, TariffTimeSlot.OffPeak, 1274),
                    CreateSlot(sxId, VoltageLevel.Low, TariffTimeSlot.Peak, 3586),

                    // Kinh doanh - Lưu trú du lịch
                    CreateSlot(luuTruId, VoltageLevel.Medium, TariffTimeSlot.Normal, 1814),
                    CreateSlot(luuTruId, VoltageLevel.Medium, TariffTimeSlot.OffPeak, 1166),
                    CreateSlot(luuTruId, VoltageLevel.Medium, TariffTimeSlot.Peak, 3348),
                    CreateSlot(luuTruId, VoltageLevel.Low, TariffTimeSlot.Normal, 1966),
                    CreateSlot(luuTruId, VoltageLevel.Low, TariffTimeSlot.OffPeak, 1274),
                    CreateSlot(luuTruId, VoltageLevel.Low, TariffTimeSlot.Peak, 3586),

                    // Kinh doanh - Trạm sạc xe điện
                    CreateSlot(tramSacId, VoltageLevel.Medium, TariffTimeSlot.Normal, 2549),
                    CreateSlot(tramSacId, VoltageLevel.Medium, TariffTimeSlot.OffPeak, 1534),
                    CreateSlot(tramSacId, VoltageLevel.Medium, TariffTimeSlot.Peak, 3758),
                    CreateSlot(tramSacId, VoltageLevel.Low, TariffTimeSlot.Normal, 2700),
                    CreateSlot(tramSacId, VoltageLevel.Low, TariffTimeSlot.OffPeak, 1620),
                    CreateSlot(tramSacId, VoltageLevel.Low, TariffTimeSlot.Peak, 4212),

                    // Kinh doanh khác (hạ áp < 1kV)
                    CreateSlot(kdKhacId, VoltageLevel.Low, TariffTimeSlot.Normal, 3089),
                    CreateSlot(kdKhacId, VoltageLevel.Low, TariffTimeSlot.OffPeak, 1880),
                    CreateSlot(kdKhacId, VoltageLevel.Low, TariffTimeSlot.Peak, 5313),

                    // HCSN phẳng
                    CreateTier(hcsnYtId, VoltageLevel.Low, TariffTimeSlot.TieredOrFlat, 1, 0, null, 2030),
                    CreateTier(hcsnCsId, VoltageLevel.Low, TariffTimeSlot.TieredOrFlat, 1, 0, null, 2181)
                ]
            };

            db.TariffVersions.AddRange(qd1279, qd2892);
            await db.SaveChangesAsync(cancellationToken);
        }

        // 4. Kỳ hóa đơn chuẩn (10/2026 và 11/2026)
        if (!await db.BillingPeriods.AnyAsync(p => p.Year == 2026 && p.Month == 10, cancellationToken))
        {
            db.BillingPeriods.Add(new BillingPeriod
            {
                Year = 2026,
                Month = 10,
                FromDate = new DateOnly(2026, 10, 1),
                ToDate = new DateOnly(2026, 10, 31)
            });
        }

        if (!await db.BillingPeriods.AnyAsync(p => p.Year == 2026 && p.Month == 11, cancellationToken))
        {
            db.BillingPeriods.Add(new BillingPeriod
            {
                Year = 2026,
                Month = 11,
                FromDate = new DateOnly(2026, 11, 1),
                ToDate = new DateOnly(2026, 11, 30)
            });
        }

        // 5. Hồ sơ khách hàng, hợp đồng & công tơ mẫu chuẩn N1.docx
        if (!await db.Customers.AnyAsync(cancellationToken))
        {
            var route1 = await db.ReadingRoutes.FirstAsync(r => r.Code == "TG-Q1-01", cancellationToken);
            var route2 = await db.ReadingRoutes.FirstAsync(r => r.Code == "TG-Q1-02", cancellationToken);

            var pe1289 = CreateSampleCustomer(
                code: "PE01001289",
                fullName: "Nguyễn Hoàng Nam",
                cccdMst: "001095012345",
                phone: "0912345678",
                email: "nam.nguyen@example.com",
                address: "123 Đường Lê Lợi, Phường Bến Nghé, Quận 1",
                category: CustomerCategory.Individual,
                customerType: CustomerType.Household,
                contractNumber: "2026/HD-Q1-01289",
                routeId: route1.Id,
                householdCount: 1,
                voltage: VoltageLevel.Low,
                tariffGroupId: groups["SH"].Id,
                serialNumber: "CT-2026-1289",
                startYear: 2026,
                startMonth: 11,
                initialIndex: 12450,
                dialDigits: 5,
                isAmr: false,
                phaseType: 1,
                sealCode: "NC-1289");

            var pe1290 = CreateSampleCustomer(
                code: "PE01001290",
                fullName: "Phạm Thu Hà",
                cccdMst: "001196054321",
                phone: "0987654321",
                email: "ha.pham@example.com",
                address: "45 Đường Nguyễn Huệ, Phường Bến Nghé, Quận 1",
                category: CustomerCategory.Individual,
                customerType: CustomerType.Household,
                contractNumber: "2026/HD-Q1-01290",
                routeId: route1.Id,
                householdCount: 2,
                voltage: VoltageLevel.Low,
                tariffGroupId: groups["SH"].Id,
                serialNumber: "CT-2026-1290",
                startYear: 2026,
                startMonth: 11,
                initialIndex: 5000,
                dialDigits: 5,
                isAmr: false,
                phaseType: 1,
                sealCode: "NC-1290");

            var pe1295 = CreateSampleCustomer(
                code: "PE01001295",
                fullName: "Cửa hàng An Phú",
                cccdMst: "0312345678",
                phone: "0903111222",
                email: "anphu.store@example.com",
                address: "78 Đường Hai Bà Trưng, Phường Đa Kao, Quận 1",
                category: CustomerCategory.HouseholdBusiness,
                customerType: CustomerType.Business,
                contractNumber: "2026/HD-Q1-01295",
                routeId: route2.Id,
                householdCount: 1,
                voltage: VoltageLevel.Low,
                tariffGroupId: groups["KD_KHAC"].Id,
                serialNumber: "CT-2026-1295",
                startYear: 2026,
                startMonth: 11,
                initialIndex: 2000,
                dialDigits: 6,
                isAmr: true,
                phaseType: 3,
                sealCode: "NC-1295");

            var pe1296 = CreateSampleCustomer(
                code: "PE01001296",
                fullName: "Lê Minh Quân",
                cccdMst: "001092099887",
                phone: "0909888777",
                email: "quan.le@example.com",
                address: "16 Đường Pasteur, Phường Nguyễn Thái Bình, Quận 1",
                category: CustomerCategory.Individual,
                customerType: CustomerType.Household,
                contractNumber: "2026/HD-Q1-01296",
                routeId: route1.Id,
                householdCount: 1,
                voltage: VoltageLevel.Low,
                tariffGroupId: groups["SH"].Id,
                serialNumber: "CT-2026-1296",
                startYear: 2026,
                startMonth: 11,
                initialIndex: 99850,
                dialDigits: 5,
                isAmr: false,
                phaseType: 1,
                sealCode: "NC-1296");

            db.Customers.AddRange(pe1289, pe1290, pe1295, pe1296);
            await db.SaveChangesAsync(cancellationToken);

            // Gắn ContractId cho công tơ tương ứng
            foreach (var c in new[] { pe1289, pe1290, pe1295, pe1296 })
            {
                var contract = c.Contracts.First();
                foreach (var m in c.Meters)
                {
                    m.ContractId = contract.Id;
                }
            }

            await db.SaveChangesAsync(cancellationToken);
        }

        // 6. Seed đủ 6 vai trò RBAC (E1 - E6)
        if (!await db.AppUsers.AnyAsync(cancellationToken))
        {
            var firstCustomer = await db.Customers
                .AsNoTracking()
                .FirstOrDefaultAsync(c => c.Code == "PE01001289", cancellationToken);

            db.AppUsers.AddRange(
                new AppUser
                {
                    Username = "admin",
                    FullName = "Quản trị viên hệ thống",
                    PasswordHash = PasswordHasher.HashPassword("admin123"),
                    EncryptedPassword = PasswordProtector.Protect("admin123"),
                    Role = UserRole.Admin,
                    IsActive = true,
                    CreatedAt = DateTime.UtcNow
                },
                new AppUser
                {
                    Username = "giamdoc",
                    FullName = "Phạm Văn Giám Đốc",
                    PasswordHash = PasswordHasher.HashPassword("123456"),
                    EncryptedPassword = PasswordProtector.Protect("123456"),
                    Role = UserRole.BranchDirector,
                    IsActive = true,
                    CreatedAt = DateTime.UtcNow
                },
                new AppUser
                {
                    Username = "nvkd01",
                    FullName = "Trần Thị Kinh Doanh",
                    PasswordHash = PasswordHasher.HashPassword("123456"),
                    EncryptedPassword = PasswordProtector.Protect("123456"),
                    Role = UserRole.BillingClerk,
                    IsActive = true,
                    CreatedAt = DateTime.UtcNow
                },
                new AppUser
                {
                    Username = "ghidien",
                    FullName = "Nguyễn Văn Đo Đếm",
                    PasswordHash = PasswordHasher.HashPassword("123456"),
                    EncryptedPassword = PasswordProtector.Protect("123456"),
                    Role = UserRole.MeterReader,
                    IsActive = true,
                    CreatedAt = DateTime.UtcNow
                },
                new AppUser
                {
                    Username = "thungan",
                    FullName = "Lê Minh Thu Ngân",
                    PasswordHash = PasswordHasher.HashPassword("123456"),
                    EncryptedPassword = PasswordProtector.Protect("123456"),
                    Role = UserRole.Cashier,
                    IsActive = true,
                    CreatedAt = DateTime.UtcNow
                },
                new AppUser
                {
                    Username = "khachhang",
                    FullName = "Nguyễn Hoàng Nam",
                    PasswordHash = PasswordHasher.HashPassword("123456"),
                    EncryptedPassword = PasswordProtector.Protect("123456"),
                    Role = UserRole.Customer,
                    CustomerId = firstCustomer?.Id,
                    IsActive = true,
                    CreatedAt = DateTime.UtcNow
                });
        }
        else
        {
            var seedDefaultPasswords = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["admin"] = "admin123",
                ["giamdoc"] = "123456",
                ["nvkd01"] = "123456",
                ["ghidien"] = "123456",
                ["thungan"] = "123456",
                ["khachhang"] = "123456"
            };

            var missingEncrypted = await db.AppUsers
                .Where(u => u.EncryptedPassword == null || u.EncryptedPassword == string.Empty)
                .ToListAsync(cancellationToken);

            foreach (var existingUser in missingEncrypted)
            {
                if (seedDefaultPasswords.TryGetValue(existingUser.Username, out var defaultPwd) &&
                    PasswordHasher.VerifyPassword(defaultPwd, existingUser.PasswordHash))
                {
                    existingUser.EncryptedPassword = PasswordProtector.Protect(defaultPwd);
                }
            }
        }

        if (db.ChangeTracker.HasChanges())
        {
            await db.SaveChangesAsync(cancellationToken);
        }
    }

    private static TariffTier CreateTier(
        int tariffGroupId,
        VoltageLevel voltage,
        TariffTimeSlot slot,
        int order,
        int fromKwh,
        int? upperBoundKwh,
        long unitPriceVnd) =>
        new()
        {
            TariffGroupId = tariffGroupId,
            VoltageLevel = voltage,
            TimeSlot = slot,
            TierOrder = order,
            FromKwh = fromKwh,
            UpperBoundKwh = upperBoundKwh,
            UnitPriceVnd = unitPriceVnd,
            UnitPriceDecimal = unitPriceVnd
        };

    private static TariffTier CreateSlot(
        int tariffGroupId,
        VoltageLevel voltage,
        TariffTimeSlot slot,
        long unitPriceVnd) =>
        CreateTier(tariffGroupId, voltage, slot, (int)slot, 0, null, unitPriceVnd);

    private static Customer CreateSampleCustomer(
        string code,
        string fullName,
        string cccdMst,
        string phone,
        string email,
        string address,
        CustomerCategory category,
        CustomerType customerType,
        string contractNumber,
        int routeId,
        int householdCount,
        VoltageLevel voltage,
        int tariffGroupId,
        string serialNumber,
        int startYear,
        int startMonth,
        int initialIndex,
        byte dialDigits,
        bool isAmr,
        byte phaseType,
        string sealCode)
    {
        var customer = new Customer
        {
            Code = code,
            FullName = fullName,
            CccdMst = cccdMst,
            Phone = phone,
            Email = email,
            Address = address,
            CustomerCategory = category,
            CustomerType = customerType,
            IsActive = true,
            CreatedAt = DateTime.UtcNow
        };

        var contract = new ElectricityContract
        {
            ContractNumber = contractNumber,
            ReadingRouteId = routeId,
            HouseholdCount = householdCount,
            VoltageLevel = voltage,
            Status = ContractStatus.Active,
            SignedDate = new DateOnly(startYear, startMonth, 1),
            ServiceAddress = address,
            Purposes =
            [
                new ContractPurpose
                {
                    TariffGroupId = tariffGroupId,
                    Percentage = 100m
                }
            ]
        };

        var meter = new Meter
        {
            SerialNumber = serialNumber,
            StartYear = startYear,
            StartMonth = startMonth,
            InitialIndex = initialIndex,
            Multiplier = 1.00m,
            DialDigits = dialDigits,
            IsAmr = isAmr,
            CalibrationDueDate = new DateOnly(2028, 12, 31),
            SealCode = sealCode,
            PhaseType = phaseType,
            IsActive = true
        };

        customer.Contracts.Add(contract);
        customer.Meters.Add(meter);
        return customer;
    }
}
