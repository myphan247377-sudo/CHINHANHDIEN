using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DienChiNhanh.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddStage5ElectricityBillProMax : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_TariffTiers_TariffVersionId_TierOrder",
                table: "TariffTiers");

            migrationBuilder.DropIndex(
                name: "IX_MeterReadings_BillingPeriodId",
                table: "MeterReadings");

            migrationBuilder.DropIndex(
                name: "IX_Invoices_MeterId_BillingPeriodId",
                table: "Invoices");

            migrationBuilder.DropIndex(
                name: "IX_Invoices_MeterReadingId",
                table: "Invoices");

            migrationBuilder.AddColumn<DateTime>(
                name: "ApprovedAt",
                table: "TariffVersions",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ApprovedBy",
                table: "TariffVersions",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "DecisionNumber",
                table: "TariffVersions",
                type: "nvarchar(40)",
                maxLength: 40,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateOnly>(
                name: "EffectiveTo",
                table: "TariffVersions",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsActive",
                table: "TariffVersions",
                type: "bit",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<int>(
                name: "FromKwh",
                table: "TariffTiers",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "TariffGroupId",
                table: "TariffTiers",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "TimeSlot",
                table: "TariffTiers",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<decimal>(
                name: "UnitPriceDecimal",
                table: "TariffTiers",
                type: "decimal(12,2)",
                precision: 12,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<int>(
                name: "VoltageLevel",
                table: "TariffTiers",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "BankReferenceCode",
                table: "Payments",
                type: "nvarchar(60)",
                maxLength: 60,
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "CalibrationDueDate",
                table: "Meters",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ContractId",
                table: "Meters",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<byte>(
                name: "DialDigits",
                table: "Meters",
                type: "tinyint",
                nullable: false,
                defaultValue: (byte)5);

            migrationBuilder.AddColumn<bool>(
                name: "IsAmr",
                table: "Meters",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<decimal>(
                name: "Multiplier",
                table: "Meters",
                type: "decimal(8,2)",
                precision: 8,
                scale: 2,
                nullable: false,
                defaultValue: 1.00m);

            migrationBuilder.AddColumn<byte>(
                name: "PhaseType",
                table: "Meters",
                type: "tinyint",
                nullable: false,
                defaultValue: (byte)1);

            migrationBuilder.AddColumn<string>(
                name: "SealCode",
                table: "Meters",
                type: "nvarchar(40)",
                maxLength: 40,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateOnly>(
                name: "NewCalibrationDueDate",
                table: "MeterReplacements",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "NewSealCode",
                table: "MeterReplacements",
                type: "nvarchar(40)",
                maxLength: 40,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<byte>(
                name: "OldMeterDialDigits",
                table: "MeterReplacements",
                type: "tinyint",
                nullable: false,
                defaultValue: (byte)5);

            migrationBuilder.AddColumn<bool>(
                name: "OldMeterIsRollover",
                table: "MeterReplacements",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<decimal>(
                name: "OldMeterMultiplier",
                table: "MeterReplacements",
                type: "decimal(8,2)",
                precision: 8,
                scale: 2,
                nullable: false,
                defaultValue: 1.00m);

            migrationBuilder.AddColumn<string>(
                name: "OldSealCode",
                table: "MeterReplacements",
                type: "nvarchar(40)",
                maxLength: 40,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "AnomalyReason",
                table: "MeterReadings",
                type: "nvarchar(300)",
                maxLength: 300,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<int>(
                name: "ApprovalStatus",
                table: "MeterReadings",
                type: "int",
                nullable: false,
                defaultValue: 2);

            migrationBuilder.AddColumn<DateTime>(
                name: "ApprovedAt",
                table: "MeterReadings",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ApprovedBy",
                table: "MeterReadings",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<decimal>(
                name: "DeviationPercent",
                table: "MeterReadings",
                type: "decimal(8,2)",
                precision: 8,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsRollover",
                table: "MeterReadings",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "NewIndexCd",
                table: "MeterReadings",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "NewIndexTd",
                table: "MeterReadings",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "OldIndexCd",
                table: "MeterReadings",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "OldIndexTd",
                table: "MeterReadings",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PhotoUrl",
                table: "MeterReadings",
                type: "nvarchar(300)",
                maxLength: 300,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<int>(
                name: "ContractId",
                table: "Invoices",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "DueDate",
                table: "Invoices",
                type: "date",
                nullable: false,
                defaultValue: new DateOnly(1, 1, 1));

            migrationBuilder.AddColumn<int>(
                name: "HouseholdCountSnapshot",
                table: "Invoices",
                type: "int",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<int>(
                name: "InvoiceKind",
                table: "Invoices",
                type: "int",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<int>(
                name: "InvoiceStatus",
                table: "Invoices",
                type: "int",
                nullable: false,
                defaultValue: 2);

            migrationBuilder.AddColumn<string>(
                name: "LastTaxError",
                table: "Invoices",
                type: "nvarchar(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "OriginalInvoiceId",
                table: "Invoices",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "RefundVnd",
                table: "Invoices",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<int>(
                name: "RetryCount",
                table: "Invoices",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "SeriesSymbol",
                table: "Invoices",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "1C26TĐL");

            migrationBuilder.AddColumn<DateTime>(
                name: "SignedAt",
                table: "Invoices",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "SurchargeVnd",
                table: "Invoices",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<string>(
                name: "TaxAuthorityCode",
                table: "Invoices",
                type: "nvarchar(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "XmlPayload",
                table: "Invoices",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SegmentLabel",
                table: "InvoiceLines",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<int>(
                name: "TimeSlot",
                table: "InvoiceLines",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<decimal>(
                name: "UnitPriceDecimal",
                table: "InvoiceLines",
                type: "decimal(12,2)",
                precision: 12,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "CccdMst",
                table: "Customers",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<int>(
                name: "CustomerCategory",
                table: "Customers",
                type: "int",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<string>(
                name: "Email",
                table: "Customers",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "Phone",
                table: "Customers",
                type: "nvarchar(15)",
                maxLength: 15,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateOnly>(
                name: "FromDate",
                table: "BillingPeriods",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsClosed",
                table: "BillingPeriods",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateOnly>(
                name: "ToDate",
                table: "BillingPeriods",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "NewDataJson",
                table: "AuditLogs",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "OldDataJson",
                table: "AuditLogs",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "CustomerId",
                table: "AppUsers",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "FailedLoginCount",
                table: "AppUsers",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateTime>(
                name: "LockoutEndUtc",
                table: "AppUsers",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RefreshToken",
                table: "AppUsers",
                type: "nvarchar(128)",
                maxLength: 128,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "RefreshTokenExpiryUtc",
                table: "AppUsers",
                type: "datetime2",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "CustomerRequests",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    CustomerId = table.Column<int>(type: "int", nullable: true),
                    RequestCode = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    RequestType = table.Column<int>(type: "int", nullable: false),
                    ApplicantName = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    Phone = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Address = table.Column<string>(type: "nvarchar(250)", maxLength: 250, nullable: false),
                    Description = table.Column<string>(type: "nvarchar(600)", maxLength: 600, nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    ResponseNote = table.Column<string>(type: "nvarchar(400)", maxLength: 400, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ResolvedAt = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CustomerRequests", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CustomerRequests_Customers_CustomerId",
                        column: x => x.CustomerId,
                        principalTable: "Customers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "InspectionTickets",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    MeterReadingId = table.Column<int>(type: "int", nullable: false),
                    TicketCode = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    AssignedTo = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    FieldFindings = table.Column<string>(type: "nvarchar(400)", maxLength: 400, nullable: false),
                    ConfirmedIndex = table.Column<int>(type: "int", nullable: true),
                    EvidencePhotoUrl = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ResolvedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ResolvedBy = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_InspectionTickets", x => x.Id);
                    table.ForeignKey(
                        name: "FK_InspectionTickets_MeterReadings_MeterReadingId",
                        column: x => x.MeterReadingId,
                        principalTable: "MeterReadings",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "NotificationLogs",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    CustomerId = table.Column<int>(type: "int", nullable: false),
                    InvoiceId = table.Column<int>(type: "int", nullable: true),
                    Channel = table.Column<int>(type: "int", nullable: false),
                    NotificationType = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    Recipient = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    Title = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Content = table.Column<string>(type: "nvarchar(600)", maxLength: 600, nullable: false),
                    Status = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    SentAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_NotificationLogs", x => x.Id);
                    table.ForeignKey(
                        name: "FK_NotificationLogs_Customers_CustomerId",
                        column: x => x.CustomerId,
                        principalTable: "Customers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_NotificationLogs_Invoices_InvoiceId",
                        column: x => x.InvoiceId,
                        principalTable: "Invoices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Substations",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Code = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    Name = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    Area = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    CapacityKva = table.Column<int>(type: "int", nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Substations", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "TariffGroups",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Code = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    Name = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    PricingMode = table.Column<int>(type: "int", nullable: false),
                    LegacyCustomerType = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TariffGroups", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ReadingRoutes",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Code = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    Name = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    SubstationId = table.Column<int>(type: "int", nullable: false),
                    AssignedReaderUsername = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    StandardReadingDay = table.Column<int>(type: "int", nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ReadingRoutes", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ReadingRoutes_Substations_SubstationId",
                        column: x => x.SubstationId,
                        principalTable: "Substations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ElectricityContracts",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    CustomerId = table.Column<int>(type: "int", nullable: false),
                    ContractNumber = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    ReadingRouteId = table.Column<int>(type: "int", nullable: true),
                    HouseholdCount = table.Column<int>(type: "int", nullable: false),
                    VoltageLevel = table.Column<int>(type: "int", nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    SignedDate = table.Column<DateOnly>(type: "date", nullable: false),
                    ServiceAddress = table.Column<string>(type: "nvarchar(250)", maxLength: 250, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ElectricityContracts", x => x.Id);
                    table.CheckConstraint("CK_ElectricityContracts_HouseholdCount", "[HouseholdCount] >= 1");
                    table.ForeignKey(
                        name: "FK_ElectricityContracts_Customers_CustomerId",
                        column: x => x.CustomerId,
                        principalTable: "Customers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ElectricityContracts_ReadingRoutes_ReadingRouteId",
                        column: x => x.ReadingRouteId,
                        principalTable: "ReadingRoutes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ContractPurposes",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ContractId = table.Column<int>(type: "int", nullable: false),
                    TariffGroupId = table.Column<int>(type: "int", nullable: false),
                    Percentage = table.Column<decimal>(type: "decimal(5,2)", precision: 5, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ContractPurposes", x => x.Id);
                    table.CheckConstraint("CK_ContractPurposes_Percentage", "[Percentage] > 0 AND [Percentage] <= 100");
                    table.ForeignKey(
                        name: "FK_ContractPurposes_ElectricityContracts_ContractId",
                        column: x => x.ContractId,
                        principalTable: "ElectricityContracts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ContractPurposes_TariffGroups_TariffGroupId",
                        column: x => x.TariffGroupId,
                        principalTable: "TariffGroups",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "CutoffOrders",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    InvoiceId = table.Column<int>(type: "int", nullable: false),
                    ContractId = table.Column<int>(type: "int", nullable: true),
                    OrderCode = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    OrderType = table.Column<int>(type: "int", nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    Reminder1SentAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    Reminder2SentAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ProposedBy = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    ApprovedBy = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    ApprovedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ExecutedBy = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    ExecutedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    SealCode = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    Note = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CutoffOrders", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CutoffOrders_ElectricityContracts_ContractId",
                        column: x => x.ContractId,
                        principalTable: "ElectricityContracts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CutoffOrders_Invoices_InvoiceId",
                        column: x => x.InvoiceId,
                        principalTable: "Invoices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_TariffTiers_TariffGroupId",
                table: "TariffTiers",
                column: "TariffGroupId");

            migrationBuilder.CreateIndex(
                name: "IX_TariffTiers_TariffVersionId_TariffGroupId_VoltageLevel_TimeSlot_TierOrder",
                table: "TariffTiers",
                columns: new[] { "TariffVersionId", "TariffGroupId", "VoltageLevel", "TimeSlot", "TierOrder" },
                unique: true,
                filter: "[TariffGroupId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "UX_ThanhToan_Ref",
                table: "Payments",
                column: "BankReferenceCode",
                unique: true,
                filter: "[BankReferenceCode] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Meters_ContractId",
                table: "Meters",
                column: "ContractId");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Meters_Multiplier",
                table: "Meters",
                sql: "[Multiplier] > 0");

            migrationBuilder.CreateIndex(
                name: "IX_MeterReadings_BillingPeriodId_ApprovalStatus",
                table: "MeterReadings",
                columns: new[] { "BillingPeriodId", "ApprovalStatus" });

            migrationBuilder.CreateIndex(
                name: "IX_HoaDon_CongNo",
                table: "Invoices",
                columns: new[] { "InvoiceStatus", "DueDate" });

            migrationBuilder.CreateIndex(
                name: "IX_Invoices_ContractId",
                table: "Invoices",
                column: "ContractId");

            migrationBuilder.CreateIndex(
                name: "IX_Invoices_OriginalInvoiceId",
                table: "Invoices",
                column: "OriginalInvoiceId");

            migrationBuilder.CreateIndex(
                name: "UX_HoaDon_Goc",
                table: "Invoices",
                columns: new[] { "MeterId", "BillingPeriodId" },
                unique: true,
                filter: "[InvoiceKind] = 1");

            migrationBuilder.CreateIndex(
                name: "UX_HoaDon_Reading_Goc",
                table: "Invoices",
                column: "MeterReadingId",
                unique: true,
                filter: "[InvoiceKind] = 1");

            migrationBuilder.AddCheckConstraint(
                name: "CK_HoaDon_TongTien",
                table: "Invoices",
                sql: "[TotalVnd] = [SubtotalVnd] + [SurchargeVnd] - [RefundVnd] + [VatAmountVnd]");

            migrationBuilder.CreateIndex(
                name: "IX_Customers_CccdMst",
                table: "Customers",
                column: "CccdMst");

            migrationBuilder.CreateIndex(
                name: "IX_Customers_Phone",
                table: "Customers",
                column: "Phone");

            migrationBuilder.CreateIndex(
                name: "IX_AppUsers_CustomerId",
                table: "AppUsers",
                column: "CustomerId");

            migrationBuilder.CreateIndex(
                name: "IX_ContractPurposes_ContractId_TariffGroupId",
                table: "ContractPurposes",
                columns: new[] { "ContractId", "TariffGroupId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ContractPurposes_TariffGroupId",
                table: "ContractPurposes",
                column: "TariffGroupId");

            migrationBuilder.CreateIndex(
                name: "IX_CustomerRequests_CustomerId",
                table: "CustomerRequests",
                column: "CustomerId");

            migrationBuilder.CreateIndex(
                name: "IX_CustomerRequests_RequestCode",
                table: "CustomerRequests",
                column: "RequestCode",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CutoffOrders_ContractId",
                table: "CutoffOrders",
                column: "ContractId");

            migrationBuilder.CreateIndex(
                name: "IX_CutoffOrders_InvoiceId",
                table: "CutoffOrders",
                column: "InvoiceId");

            migrationBuilder.CreateIndex(
                name: "IX_CutoffOrders_OrderCode",
                table: "CutoffOrders",
                column: "OrderCode",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ElectricityContracts_ContractNumber",
                table: "ElectricityContracts",
                column: "ContractNumber",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ElectricityContracts_CustomerId",
                table: "ElectricityContracts",
                column: "CustomerId");

            migrationBuilder.CreateIndex(
                name: "IX_ElectricityContracts_ReadingRouteId",
                table: "ElectricityContracts",
                column: "ReadingRouteId");

            migrationBuilder.CreateIndex(
                name: "IX_InspectionTickets_MeterReadingId",
                table: "InspectionTickets",
                column: "MeterReadingId");

            migrationBuilder.CreateIndex(
                name: "IX_InspectionTickets_TicketCode",
                table: "InspectionTickets",
                column: "TicketCode",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_NotificationLogs_CustomerId",
                table: "NotificationLogs",
                column: "CustomerId");

            migrationBuilder.CreateIndex(
                name: "IX_NotificationLogs_InvoiceId",
                table: "NotificationLogs",
                column: "InvoiceId");

            migrationBuilder.CreateIndex(
                name: "IX_NotificationLogs_SentAt",
                table: "NotificationLogs",
                column: "SentAt");

            migrationBuilder.CreateIndex(
                name: "IX_ReadingRoutes_Code",
                table: "ReadingRoutes",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ReadingRoutes_SubstationId",
                table: "ReadingRoutes",
                column: "SubstationId");

            migrationBuilder.CreateIndex(
                name: "IX_Substations_Code",
                table: "Substations",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_TariffGroups_Code",
                table: "TariffGroups",
                column: "Code",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_AppUsers_Customers_CustomerId",
                table: "AppUsers",
                column: "CustomerId",
                principalTable: "Customers",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Invoices_ElectricityContracts_ContractId",
                table: "Invoices",
                column: "ContractId",
                principalTable: "ElectricityContracts",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Invoices_Invoices_OriginalInvoiceId",
                table: "Invoices",
                column: "OriginalInvoiceId",
                principalTable: "Invoices",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Meters_ElectricityContracts_ContractId",
                table: "Meters",
                column: "ContractId",
                principalTable: "ElectricityContracts",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_TariffTiers_TariffGroups_TariffGroupId",
                table: "TariffTiers",
                column: "TariffGroupId",
                principalTable: "TariffGroups",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.Sql("""
                CREATE OR ALTER PROCEDURE dbo.sp_PhatHienBatThuongChiSo
                    @KyId INT,
                    @NguongPhanTram DECIMAL(5,2) = 30.00
                AS
                BEGIN
                    SET NOCOUNT ON;

                    DECLARE @PrevKyId INT;
                    SELECT TOP (1) @PrevKyId = pPrev.Id
                    FROM dbo.BillingPeriods pCur
                    INNER JOIN dbo.BillingPeriods pPrev
                        ON (pPrev.Year * 12 + pPrev.Month) = (pCur.Year * 12 + pCur.Month - 1)
                    WHERE pCur.Id = @KyId;

                    ;WITH KyTruoc AS (
                        SELECT MeterId, ConsumptionKwh AS SL_Truoc
                        FROM dbo.MeterReadings
                        WHERE BillingPeriodId = @PrevKyId AND (Status = 1 OR ApprovalStatus = 2)
                    )
                    UPDATE cs
                    SET cs.ApprovalStatus = CASE
                            WHEN cs.ConsumptionKwh = 0 THEN 1
                            WHEN cs.NewIndex < cs.OldIndex AND cs.IsRollover = 0 THEN 1
                            WHEN kt.SL_Truoc > 0 AND
                                 ABS(CAST(cs.ConsumptionKwh - kt.SL_Truoc AS DECIMAL(18,2))) * 100.0 / kt.SL_Truoc >= @NguongPhanTram
                                 THEN 1
                            ELSE cs.ApprovalStatus
                        END,
                        cs.DeviationPercent = CASE
                            WHEN kt.SL_Truoc > 0 THEN CAST((cs.ConsumptionKwh - kt.SL_Truoc) * 100.0 / kt.SL_Truoc AS DECIMAL(8,2))
                            ELSE NULL
                        END
                    FROM dbo.MeterReadings cs
                    LEFT JOIN KyTruoc kt ON kt.MeterId = cs.MeterId
                    WHERE cs.BillingPeriodId = @KyId AND cs.ApprovalStatus = 0;

                    SELECT COUNT(*) AS SoCaCanPhucTra
                    FROM dbo.MeterReadings
                    WHERE BillingPeriodId = @KyId AND ApprovalStatus = 1;
                END;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP PROCEDURE IF EXISTS dbo.sp_PhatHienBatThuongChiSo;");
            migrationBuilder.DropForeignKey(
                name: "FK_AppUsers_Customers_CustomerId",
                table: "AppUsers");

            migrationBuilder.DropForeignKey(
                name: "FK_Invoices_ElectricityContracts_ContractId",
                table: "Invoices");

            migrationBuilder.DropForeignKey(
                name: "FK_Invoices_Invoices_OriginalInvoiceId",
                table: "Invoices");

            migrationBuilder.DropForeignKey(
                name: "FK_Meters_ElectricityContracts_ContractId",
                table: "Meters");

            migrationBuilder.DropForeignKey(
                name: "FK_TariffTiers_TariffGroups_TariffGroupId",
                table: "TariffTiers");

            migrationBuilder.DropTable(
                name: "ContractPurposes");

            migrationBuilder.DropTable(
                name: "CustomerRequests");

            migrationBuilder.DropTable(
                name: "CutoffOrders");

            migrationBuilder.DropTable(
                name: "InspectionTickets");

            migrationBuilder.DropTable(
                name: "NotificationLogs");

            migrationBuilder.DropTable(
                name: "TariffGroups");

            migrationBuilder.DropTable(
                name: "ElectricityContracts");

            migrationBuilder.DropTable(
                name: "ReadingRoutes");

            migrationBuilder.DropTable(
                name: "Substations");

            migrationBuilder.DropIndex(
                name: "IX_TariffTiers_TariffGroupId",
                table: "TariffTiers");

            migrationBuilder.DropIndex(
                name: "IX_TariffTiers_TariffVersionId_TariffGroupId_VoltageLevel_TimeSlot_TierOrder",
                table: "TariffTiers");

            migrationBuilder.DropIndex(
                name: "UX_ThanhToan_Ref",
                table: "Payments");

            migrationBuilder.DropIndex(
                name: "IX_Meters_ContractId",
                table: "Meters");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Meters_Multiplier",
                table: "Meters");

            migrationBuilder.DropIndex(
                name: "IX_MeterReadings_BillingPeriodId_ApprovalStatus",
                table: "MeterReadings");

            migrationBuilder.DropIndex(
                name: "IX_HoaDon_CongNo",
                table: "Invoices");

            migrationBuilder.DropIndex(
                name: "IX_Invoices_ContractId",
                table: "Invoices");

            migrationBuilder.DropIndex(
                name: "IX_Invoices_OriginalInvoiceId",
                table: "Invoices");

            migrationBuilder.DropIndex(
                name: "UX_HoaDon_Goc",
                table: "Invoices");

            migrationBuilder.DropIndex(
                name: "UX_HoaDon_Reading_Goc",
                table: "Invoices");

            migrationBuilder.DropCheckConstraint(
                name: "CK_HoaDon_TongTien",
                table: "Invoices");

            migrationBuilder.DropIndex(
                name: "IX_Customers_CccdMst",
                table: "Customers");

            migrationBuilder.DropIndex(
                name: "IX_Customers_Phone",
                table: "Customers");

            migrationBuilder.DropIndex(
                name: "IX_AppUsers_CustomerId",
                table: "AppUsers");

            migrationBuilder.DropColumn(
                name: "ApprovedAt",
                table: "TariffVersions");

            migrationBuilder.DropColumn(
                name: "ApprovedBy",
                table: "TariffVersions");

            migrationBuilder.DropColumn(
                name: "DecisionNumber",
                table: "TariffVersions");

            migrationBuilder.DropColumn(
                name: "EffectiveTo",
                table: "TariffVersions");

            migrationBuilder.DropColumn(
                name: "IsActive",
                table: "TariffVersions");

            migrationBuilder.DropColumn(
                name: "FromKwh",
                table: "TariffTiers");

            migrationBuilder.DropColumn(
                name: "TariffGroupId",
                table: "TariffTiers");

            migrationBuilder.DropColumn(
                name: "TimeSlot",
                table: "TariffTiers");

            migrationBuilder.DropColumn(
                name: "UnitPriceDecimal",
                table: "TariffTiers");

            migrationBuilder.DropColumn(
                name: "VoltageLevel",
                table: "TariffTiers");

            migrationBuilder.DropColumn(
                name: "BankReferenceCode",
                table: "Payments");

            migrationBuilder.DropColumn(
                name: "CalibrationDueDate",
                table: "Meters");

            migrationBuilder.DropColumn(
                name: "ContractId",
                table: "Meters");

            migrationBuilder.DropColumn(
                name: "DialDigits",
                table: "Meters");

            migrationBuilder.DropColumn(
                name: "IsAmr",
                table: "Meters");

            migrationBuilder.DropColumn(
                name: "Multiplier",
                table: "Meters");

            migrationBuilder.DropColumn(
                name: "PhaseType",
                table: "Meters");

            migrationBuilder.DropColumn(
                name: "SealCode",
                table: "Meters");

            migrationBuilder.DropColumn(
                name: "NewCalibrationDueDate",
                table: "MeterReplacements");

            migrationBuilder.DropColumn(
                name: "NewSealCode",
                table: "MeterReplacements");

            migrationBuilder.DropColumn(
                name: "OldMeterDialDigits",
                table: "MeterReplacements");

            migrationBuilder.DropColumn(
                name: "OldMeterIsRollover",
                table: "MeterReplacements");

            migrationBuilder.DropColumn(
                name: "OldMeterMultiplier",
                table: "MeterReplacements");

            migrationBuilder.DropColumn(
                name: "OldSealCode",
                table: "MeterReplacements");

            migrationBuilder.DropColumn(
                name: "AnomalyReason",
                table: "MeterReadings");

            migrationBuilder.DropColumn(
                name: "ApprovalStatus",
                table: "MeterReadings");

            migrationBuilder.DropColumn(
                name: "ApprovedAt",
                table: "MeterReadings");

            migrationBuilder.DropColumn(
                name: "ApprovedBy",
                table: "MeterReadings");

            migrationBuilder.DropColumn(
                name: "DeviationPercent",
                table: "MeterReadings");

            migrationBuilder.DropColumn(
                name: "IsRollover",
                table: "MeterReadings");

            migrationBuilder.DropColumn(
                name: "NewIndexCd",
                table: "MeterReadings");

            migrationBuilder.DropColumn(
                name: "NewIndexTd",
                table: "MeterReadings");

            migrationBuilder.DropColumn(
                name: "OldIndexCd",
                table: "MeterReadings");

            migrationBuilder.DropColumn(
                name: "OldIndexTd",
                table: "MeterReadings");

            migrationBuilder.DropColumn(
                name: "PhotoUrl",
                table: "MeterReadings");

            migrationBuilder.DropColumn(
                name: "ContractId",
                table: "Invoices");

            migrationBuilder.DropColumn(
                name: "DueDate",
                table: "Invoices");

            migrationBuilder.DropColumn(
                name: "HouseholdCountSnapshot",
                table: "Invoices");

            migrationBuilder.DropColumn(
                name: "InvoiceKind",
                table: "Invoices");

            migrationBuilder.DropColumn(
                name: "InvoiceStatus",
                table: "Invoices");

            migrationBuilder.DropColumn(
                name: "LastTaxError",
                table: "Invoices");

            migrationBuilder.DropColumn(
                name: "OriginalInvoiceId",
                table: "Invoices");

            migrationBuilder.DropColumn(
                name: "RefundVnd",
                table: "Invoices");

            migrationBuilder.DropColumn(
                name: "RetryCount",
                table: "Invoices");

            migrationBuilder.DropColumn(
                name: "SeriesSymbol",
                table: "Invoices");

            migrationBuilder.DropColumn(
                name: "SignedAt",
                table: "Invoices");

            migrationBuilder.DropColumn(
                name: "SurchargeVnd",
                table: "Invoices");

            migrationBuilder.DropColumn(
                name: "TaxAuthorityCode",
                table: "Invoices");

            migrationBuilder.DropColumn(
                name: "XmlPayload",
                table: "Invoices");

            migrationBuilder.DropColumn(
                name: "SegmentLabel",
                table: "InvoiceLines");

            migrationBuilder.DropColumn(
                name: "TimeSlot",
                table: "InvoiceLines");

            migrationBuilder.DropColumn(
                name: "UnitPriceDecimal",
                table: "InvoiceLines");

            migrationBuilder.DropColumn(
                name: "CccdMst",
                table: "Customers");

            migrationBuilder.DropColumn(
                name: "CustomerCategory",
                table: "Customers");

            migrationBuilder.DropColumn(
                name: "Email",
                table: "Customers");

            migrationBuilder.DropColumn(
                name: "Phone",
                table: "Customers");

            migrationBuilder.DropColumn(
                name: "FromDate",
                table: "BillingPeriods");

            migrationBuilder.DropColumn(
                name: "IsClosed",
                table: "BillingPeriods");

            migrationBuilder.DropColumn(
                name: "ToDate",
                table: "BillingPeriods");

            migrationBuilder.DropColumn(
                name: "NewDataJson",
                table: "AuditLogs");

            migrationBuilder.DropColumn(
                name: "OldDataJson",
                table: "AuditLogs");

            migrationBuilder.DropColumn(
                name: "CustomerId",
                table: "AppUsers");

            migrationBuilder.DropColumn(
                name: "FailedLoginCount",
                table: "AppUsers");

            migrationBuilder.DropColumn(
                name: "LockoutEndUtc",
                table: "AppUsers");

            migrationBuilder.DropColumn(
                name: "RefreshToken",
                table: "AppUsers");

            migrationBuilder.DropColumn(
                name: "RefreshTokenExpiryUtc",
                table: "AppUsers");

            migrationBuilder.CreateIndex(
                name: "IX_TariffTiers_TariffVersionId_TierOrder",
                table: "TariffTiers",
                columns: new[] { "TariffVersionId", "TierOrder" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_MeterReadings_BillingPeriodId",
                table: "MeterReadings",
                column: "BillingPeriodId");

            migrationBuilder.CreateIndex(
                name: "IX_Invoices_MeterId_BillingPeriodId",
                table: "Invoices",
                columns: new[] { "MeterId", "BillingPeriodId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Invoices_MeterReadingId",
                table: "Invoices",
                column: "MeterReadingId",
                unique: true);
        }
    }
}
