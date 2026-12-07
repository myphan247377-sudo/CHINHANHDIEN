using DienChiNhanh.Core.Billing;
using DienChiNhanh.Core.Entities;
using DienChiNhanh.Data.Services;
using Microsoft.EntityFrameworkCore;

namespace DienChiNhanh.Tests;

public class Stage5TariffAndSchemaTests
{
    private static readonly IReadOnlyList<TierRuleSpec> Qd2892ResidentialTiers =
    [
        new(1, 100, 1901m, "Bậc 1: 0–100 kWh (QĐ 2892)"),
        new(2, 100, 2289m, "Bậc 2: 101–200 kWh (QĐ 2892)"),
        new(3, 200, 2894m, "Bậc 3: 201–400 kWh (QĐ 2892)"),
        new(4, 300, 3456m, "Bậc 4: 401–700 kWh (QĐ 2892)"),
        new(5, null, 3844m, "Bậc 5: Từ 701 kWh trở lên (QĐ 2892)")
    ];

    private static readonly IReadOnlyList<TierRuleSpec> Qd1279ResidentialTiers =
    [
        new(1, 50, 1984m, "Bậc 1: 0–50 kWh (QĐ 1279)"),
        new(2, 50, 2050m, "Bậc 2: 51–100 kWh (QĐ 1279)"),
        new(3, 100, 2380m, "Bậc 3: 101–200 kWh (QĐ 1279)"),
        new(4, 100, 2998m, "Bậc 4: 201–300 kWh (QĐ 1279)"),
        new(5, 100, 3350m, "Bậc 5: 301–400 kWh (QĐ 1279)"),
        new(6, null, 3460m, "Bậc 6: Từ 401 kWh trở lên (QĐ 1279)")
    ];

    [Fact]
    public void TC08_VD1_Residential5Tier_1Household_350Kwh_Matches921348()
    {
        var result = TariffCalculator.CalculateResidentialTiered(
            consumptionKwh: 350,
            tiers: Qd2892ResidentialTiers,
            householdCount: 1,
            dayRatio: 1.0m,
            vatPercent: 8.0m);

        Assert.Equal(350, result.ConsumptionKwh);
        Assert.Equal(853_100, result.SubtotalVnd);
        Assert.Equal(68_248, result.VatAmountVnd);
        Assert.Equal(921_348, result.TotalVnd);
        Assert.Equal(3, result.Lines.Count);
    }

    [Fact]
    public void TC09_VD2_Residential5Tier_2Households_480Kwh_Matches1155082()
    {
        var result = TariffCalculator.CalculateResidentialTiered(
            consumptionKwh: 480,
            tiers: Qd2892ResidentialTiers,
            householdCount: 2,
            dayRatio: 1.0m,
            vatPercent: 8.0m);

        Assert.Equal(480, result.ConsumptionKwh);
        Assert.Equal(1_069_520, result.SubtotalVnd);
        Assert.Equal(85_562, result.VatAmountVnd);
        Assert.Equal(1_155_082, result.TotalVnd);
        Assert.Equal(200, result.Lines[0].Kwh);
        Assert.Equal(200, result.Lines[1].Kwh);
        Assert.Equal(80, result.Lines[2].Kwh);
    }

    [Fact]
    public void TC10_ResidentialProRata_15Of30Days_210Kwh_Matches576137()
    {
        var result = TariffCalculator.CalculateResidentialTiered(
            consumptionKwh: 210,
            tiers: Qd2892ResidentialTiers,
            householdCount: 1,
            dayRatio: 0.5m,
            vatPercent: 8.0m);

        Assert.Equal(210, result.ConsumptionKwh);
        Assert.Equal(533_460, result.SubtotalVnd);
        Assert.Equal(42_677, result.VatAmountVnd);
        Assert.Equal(576_137, result.TotalVnd);
    }

    [Fact]
    public void TC11_ResidentialZeroKwh_ReturnsZeroWithoutError()
    {
        var consumption = TariffCalculator.CalculateConsumption(4200, 4200);
        Assert.Equal(0, consumption);

        var result = TariffCalculator.CalculateResidentialTiered(
            consumptionKwh: consumption,
            tiers: Qd2892ResidentialTiers,
            householdCount: 1,
            dayRatio: 1.0m,
            vatPercent: 8.0m);

        Assert.Empty(result.Lines);
        Assert.Equal(0, result.SubtotalVnd);
        Assert.Equal(0, result.VatAmountVnd);
        Assert.Equal(0, result.TotalVnd);
    }

    [Fact]
    public void TC12_VD4_Rollover5DigitsPlusMeterReplacement_450Kwh_Matches1264248()
    {
        var request = new AdvancedBillingRequest(
            MeterSegments:
            [
                new MeterReadingSegment(OldIndex: 99850, NewIndex: 120, DialDigits: 5, Multiplier: 1.0m, IsRollover: true),
                new MeterReadingSegment(OldIndex: 0, NewIndex: 180, DialDigits: 5, Multiplier: 1.0m, IsRollover: false)
            ],
            TariffSegments:
            [
                new TariffPeriodSegment(
                    DecisionNumber: "2892/QĐ-BCT",
                    FromDate: new DateOnly(2026, 11, 1),
                    ToDate: new DateOnly(2026, 11, 30),
                    StandardMonthDays: 30,
                    VatPercent: 8.0m,
                    Allocations:
                    [
                        new PurposeTariffAllocation("SH", "Sinh hoạt", TariffPricingMode.Tiered, 100m, Tiers: Qd2892ResidentialTiers)
                    ])
            ]);

        var result = TariffCalculator.CalculateAdvanced(request);
        Assert.Equal(450, result.ConsumptionKwh);
        Assert.Equal(1_170_600, result.SubtotalVnd);
        Assert.Equal(93_648, result.VatAmountVnd);
        Assert.Equal(1_264_248, result.TotalVnd);
    }

    [Fact]
    public void TC13_VD5_MidPeriodTariffSplit_Qd1279ToQd2892_465Kwh_Matches1355141()
    {
        var request = new AdvancedBillingRequest(
            MeterSegments:
            [
                new MeterReadingSegment(OldIndex: 1000, NewIndex: 1465, DialDigits: 5, Multiplier: 1.0m, IsRollover: false)
            ],
            TariffSegments:
            [
                new TariffPeriodSegment(
                    DecisionNumber: "1279/QĐ-BCT",
                    FromDate: new DateOnly(2026, 10, 16),
                    ToDate: new DateOnly(2026, 10, 31),
                    StandardMonthDays: 31,
                    VatPercent: 8.0m,
                    Allocations:
                    [
                        new PurposeTariffAllocation("SH", "Sinh hoạt", TariffPricingMode.Tiered, 100m, Tiers: Qd1279ResidentialTiers)
                    ]),
                new TariffPeriodSegment(
                    DecisionNumber: "2892/QĐ-BCT",
                    FromDate: new DateOnly(2026, 11, 1),
                    ToDate: new DateOnly(2026, 11, 15),
                    StandardMonthDays: 30,
                    VatPercent: 8.0m,
                    Allocations:
                    [
                        new PurposeTariffAllocation("SH", "Sinh hoạt", TariffPricingMode.Tiered, 100m, Tiers: Qd2892ResidentialTiers)
                    ])
            ]);

        var result = TariffCalculator.CalculateAdvanced(request);
        Assert.Equal(465, result.ConsumptionKwh);
        Assert.Equal(1_254_760, result.SubtotalVnd);
        Assert.Equal(100_381, result.VatAmountVnd);
        Assert.Equal(1_355_141, result.TotalVnd);
    }

    [Fact]
    public void TC14_VD3_BusinessLowVoltageThreeTimeSlots_Matches6443496()
    {
        var result = TariffCalculator.CalculateThreeTimeSlot(
            normalKwh: 1000,
            offPeakKwh: 400,
            peakKwh: 400,
            normalPrice: 3089m,
            offPeakPrice: 1880m,
            peakPrice: 5313m,
            vatPercent: 8.0m);

        Assert.Equal(1800, result.ConsumptionKwh);
        Assert.Equal(5_966_200, result.SubtotalVnd);
        Assert.Equal(477_296, result.VatAmountVnd);
        Assert.Equal(6_443_496, result.TotalVnd);
    }

    [Fact]
    public void TC05_DecreasingIndexWithoutRollover_ThrowsDomainValidation()
    {
        var ex = Assert.Throws<DomainValidationException>(() =>
            TariffCalculator.CalculateConsumption(oldIndex: 1500, newIndex: 1450, dialDigits: 5, multiplier: 1.0m, isRollover: false));
        Assert.Equal("NewIndex", ex.FieldName);
    }

    [Fact]
    public void TC03_Core_MultiPurposeNotEqual100Percent_ThrowsAnd100PercentSplitsCorrectly()
    {
        var invalidRequest = new AdvancedBillingRequest(
            MeterSegments: [new MeterReadingSegment(0, 500)],
            TariffSegments:
            [
                new TariffPeriodSegment(
                    "2892/QĐ-BCT",
                    new DateOnly(2026, 11, 1),
                    new DateOnly(2026, 11, 30),
                    30,
                    8.0m,
                    [
                        new PurposeTariffAllocation("SH", "Sinh hoạt", TariffPricingMode.Tiered, 60m, Tiers: Qd2892ResidentialTiers),
                        new PurposeTariffAllocation("KD_KHAC", "Kinh doanh", TariffPricingMode.Flat, 30m, FlatPrice: 3089m)
                    ])
            ]);

        var ex = Assert.Throws<DomainValidationException>(() => TariffCalculator.CalculateAdvanced(invalidRequest));
        Assert.Equal("Purposes", ex.FieldName);

        var validRequest = new AdvancedBillingRequest(
            MeterSegments: [new MeterReadingSegment(0, 500)],
            TariffSegments:
            [
                new TariffPeriodSegment(
                    "2892/QĐ-BCT",
                    new DateOnly(2026, 11, 1),
                    new DateOnly(2026, 11, 30),
                    30,
                    8.0m,
                    [
                        new PurposeTariffAllocation("SH", "Sinh hoạt", TariffPricingMode.Tiered, 60m, Tiers: Qd2892ResidentialTiers),
                        new PurposeTariffAllocation("KD_KHAC", "Kinh doanh", TariffPricingMode.Flat, 40m, FlatPrice: 3089m)
                    ])
            ]);

        var result = TariffCalculator.CalculateAdvanced(validRequest);
        Assert.Equal(500, result.ConsumptionKwh);
        Assert.Equal(500, result.Lines.Sum(l => l.Kwh));
    }

    [Fact]
    public async Task Stage5SchemaAndSeed_InitializesAllTablesAndAnomalyStoredProcedureOnSqlServer()
    {
        await using var scope = await SqlServerTestScope.CreateInitializedAsync();
        await using var db = await scope.ContextFactory.CreateDbContextAsync();

        // Kiểm tra dữ liệu seed chuẩn N1.docx
        Assert.Equal(6, await db.AppUsers.CountAsync());
        Assert.Equal(7, await db.TariffGroups.CountAsync());
        Assert.Equal(2, await db.TariffVersions.CountAsync());
        Assert.Equal(4, await db.Customers.CountAsync());
        Assert.Equal(4, await db.ElectricityContracts.CountAsync());
        Assert.True(await db.Substations.AnyAsync(s => s.Code == "TBA-Q1-01"));
        Assert.True(await db.ReadingRoutes.AnyAsync(r => r.Code == "TG-Q1-01"));

        // Kiểm tra Stored Procedure sp_PhatHienBatThuongChiSo hoạt động trên SQL Server thật
        var pe1289 = await db.Customers.Include(c => c.Meters).FirstAsync(c => c.Code == "PE01001289");
        var pe1290 = await db.Customers.Include(c => c.Meters).FirstAsync(c => c.Code == "PE01001290");
        var octPeriod = await db.BillingPeriods.FirstAsync(p => p.Year == 2026 && p.Month == 10);
        var novPeriod = await db.BillingPeriods.FirstAsync(p => p.Year == 2026 && p.Month == 11);

        var octReading = new MeterReading
        {
            MeterId = pe1289.Meters.First().Id,
            BillingPeriodId = octPeriod.Id,
            OldIndex = 12150,
            NewIndex = 12450,
            ConsumptionKwh = 300,
            Status = ReadingStatus.Issued,
            ApprovalStatus = ReadingApprovalStatus.Approved
        };
        var novSpikeReading = new MeterReading
        {
            MeterId = pe1289.Meters.First().Id,
            BillingPeriodId = novPeriod.Id,
            OldIndex = 12450,
            NewIndex = 12900,
            ConsumptionKwh = 450, // +50% >= +30% -> phải gắn cờ cảnh báo
            Status = ReadingStatus.Draft,
            ApprovalStatus = ReadingApprovalStatus.New
        };
        var novZeroReading = new MeterReading
        {
            MeterId = pe1290.Meters.First().Id,
            BillingPeriodId = novPeriod.Id,
            OldIndex = 5000,
            NewIndex = 5000,
            ConsumptionKwh = 0, // SL = 0 -> phải gắn cờ cảnh báo
            Status = ReadingStatus.Draft,
            ApprovalStatus = ReadingApprovalStatus.New
        };

        db.MeterReadings.AddRange(octReading, novSpikeReading, novZeroReading);
        await db.SaveChangesAsync();

        await db.Database.ExecuteSqlInterpolatedAsync($"EXEC dbo.sp_PhatHienBatThuongChiSo @KyId = {novPeriod.Id}, @NguongPhanTram = 30.00");

        var reloadedSpike = await db.MeterReadings.AsNoTracking().FirstAsync(r => r.Id == novSpikeReading.Id);
        var reloadedZero = await db.MeterReadings.AsNoTracking().FirstAsync(r => r.Id == novZeroReading.Id);

        Assert.Equal(ReadingApprovalStatus.AnomalyWarning, reloadedSpike.ApprovalStatus);
        Assert.Equal(50.00m, reloadedSpike.DeviationPercent);
        Assert.Equal(ReadingApprovalStatus.AnomalyWarning, reloadedZero.ApprovalStatus);
    }
}
