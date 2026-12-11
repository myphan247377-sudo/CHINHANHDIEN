IF OBJECT_ID(N'[__EFMigrationsHistory]') IS NULL
BEGIN
    CREATE TABLE [__EFMigrationsHistory] (
        [MigrationId] nvarchar(150) NOT NULL,
        [ProductVersion] nvarchar(32) NOT NULL,
        CONSTRAINT [PK___EFMigrationsHistory] PRIMARY KEY ([MigrationId])
    );
END;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261202014200_InitialCreate'
)
BEGIN
    CREATE TABLE [BillingPeriods] (
        [Id] int NOT NULL IDENTITY,
        [Year] int NOT NULL,
        [Month] int NOT NULL,
        CONSTRAINT [PK_BillingPeriods] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261202014200_InitialCreate'
)
BEGIN
    CREATE TABLE [Customers] (
        [Id] int NOT NULL IDENTITY,
        [Code] nvarchar(32) NOT NULL,
        [FullName] nvarchar(120) NOT NULL,
        [Address] nvarchar(250) NOT NULL,
        [IsActive] bit NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_Customers] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261202014200_InitialCreate'
)
BEGIN
    CREATE TABLE [TariffVersions] (
        [Id] int NOT NULL IDENTITY,
        [EffectiveFrom] date NOT NULL,
        [SourceLabel] nvarchar(150) NOT NULL,
        [VatBasisPoints] int NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_TariffVersions] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261202014200_InitialCreate'
)
BEGIN
    CREATE TABLE [Meters] (
        [Id] int NOT NULL IDENTITY,
        [CustomerId] int NOT NULL,
        [SerialNumber] nvarchar(50) NOT NULL,
        [StartYear] int NOT NULL,
        [StartMonth] int NOT NULL,
        [InitialIndex] int NOT NULL,
        [IsActive] bit NOT NULL,
        CONSTRAINT [PK_Meters] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_Meters_Customers_CustomerId] FOREIGN KEY ([CustomerId]) REFERENCES [Customers] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261202014200_InitialCreate'
)
BEGIN
    CREATE TABLE [TariffTiers] (
        [Id] int NOT NULL IDENTITY,
        [TariffVersionId] int NOT NULL,
        [TierOrder] int NOT NULL,
        [UpperBoundKwh] int NULL,
        [UnitPriceVnd] bigint NOT NULL,
        CONSTRAINT [PK_TariffTiers] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_TariffTiers_TariffVersions_TariffVersionId] FOREIGN KEY ([TariffVersionId]) REFERENCES [TariffVersions] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261202014200_InitialCreate'
)
BEGIN
    CREATE TABLE [MeterReadings] (
        [Id] int NOT NULL IDENTITY,
        [MeterId] int NOT NULL,
        [BillingPeriodId] int NOT NULL,
        [OldIndex] int NOT NULL,
        [NewIndex] int NOT NULL,
        [ConsumptionKwh] int NOT NULL,
        [Status] int NOT NULL,
        [UpdatedAt] datetime2 NOT NULL,
        [IssuedAt] datetime2 NULL,
        CONSTRAINT [PK_MeterReadings] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_MeterReadings_BillingPeriods_BillingPeriodId] FOREIGN KEY ([BillingPeriodId]) REFERENCES [BillingPeriods] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_MeterReadings_Meters_MeterId] FOREIGN KEY ([MeterId]) REFERENCES [Meters] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261202014200_InitialCreate'
)
BEGIN
    CREATE TABLE [Invoices] (
        [Id] int NOT NULL IDENTITY,
        [InvoiceNumber] nvarchar(40) NOT NULL,
        [MeterReadingId] int NOT NULL,
        [MeterId] int NOT NULL,
        [BillingPeriodId] int NOT NULL,
        [TariffVersionId] int NOT NULL,
        [CustomerCodeSnapshot] nvarchar(32) NOT NULL,
        [CustomerNameSnapshot] nvarchar(120) NOT NULL,
        [CustomerAddressSnapshot] nvarchar(250) NOT NULL,
        [MeterSerialSnapshot] nvarchar(50) NOT NULL,
        [TariffSourceSnapshot] nvarchar(150) NOT NULL,
        [PeriodYear] int NOT NULL,
        [PeriodMonth] int NOT NULL,
        [OldIndex] int NOT NULL,
        [NewIndex] int NOT NULL,
        [ConsumptionKwh] int NOT NULL,
        [SubtotalVnd] bigint NOT NULL,
        [VatBasisPoints] int NOT NULL,
        [VatAmountVnd] bigint NOT NULL,
        [TotalVnd] bigint NOT NULL,
        [IssuedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_Invoices] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_Invoices_BillingPeriods_BillingPeriodId] FOREIGN KEY ([BillingPeriodId]) REFERENCES [BillingPeriods] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_Invoices_MeterReadings_MeterReadingId] FOREIGN KEY ([MeterReadingId]) REFERENCES [MeterReadings] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_Invoices_Meters_MeterId] FOREIGN KEY ([MeterId]) REFERENCES [Meters] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_Invoices_TariffVersions_TariffVersionId] FOREIGN KEY ([TariffVersionId]) REFERENCES [TariffVersions] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261202014200_InitialCreate'
)
BEGIN
    CREATE TABLE [InvoiceLines] (
        [Id] int NOT NULL IDENTITY,
        [InvoiceId] int NOT NULL,
        [TierOrder] int NOT NULL,
        [TierDescription] nvarchar(120) NOT NULL,
        [FromKwh] int NOT NULL,
        [ToKwh] int NULL,
        [Kwh] int NOT NULL,
        [UnitPriceVnd] bigint NOT NULL,
        [LineAmountVnd] bigint NOT NULL,
        CONSTRAINT [PK_InvoiceLines] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_InvoiceLines_Invoices_InvoiceId] FOREIGN KEY ([InvoiceId]) REFERENCES [Invoices] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261202014200_InitialCreate'
)
BEGIN
    CREATE TABLE [Payments] (
        [Id] int NOT NULL IDENTITY,
        [InvoiceId] int NOT NULL,
        [AmountVnd] bigint NOT NULL,
        [PaidAt] datetime2 NOT NULL,
        [Note] nvarchar(250) NOT NULL,
        CONSTRAINT [PK_Payments] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_Payments_Invoices_InvoiceId] FOREIGN KEY ([InvoiceId]) REFERENCES [Invoices] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261202014200_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_BillingPeriods_Year_Month] ON [BillingPeriods] ([Year], [Month]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261202014200_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Customers_Code] ON [Customers] ([Code]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261202014200_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_InvoiceLines_InvoiceId_TierOrder] ON [InvoiceLines] ([InvoiceId], [TierOrder]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261202014200_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Invoices_BillingPeriodId] ON [Invoices] ([BillingPeriodId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261202014200_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Invoices_InvoiceNumber] ON [Invoices] ([InvoiceNumber]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261202014200_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Invoices_MeterId_BillingPeriodId] ON [Invoices] ([MeterId], [BillingPeriodId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261202014200_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Invoices_MeterReadingId] ON [Invoices] ([MeterReadingId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261202014200_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Invoices_TariffVersionId] ON [Invoices] ([TariffVersionId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261202014200_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_MeterReadings_BillingPeriodId] ON [MeterReadings] ([BillingPeriodId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261202014200_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_MeterReadings_MeterId_BillingPeriodId] ON [MeterReadings] ([MeterId], [BillingPeriodId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261202014200_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Meters_CustomerId] ON [Meters] ([CustomerId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261202014200_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Meters_SerialNumber] ON [Meters] ([SerialNumber]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261202014200_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Payments_InvoiceId] ON [Payments] ([InvoiceId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261202014200_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_TariffTiers_TariffVersionId_TierOrder] ON [TariffTiers] ([TariffVersionId], [TierOrder]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261202014200_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_TariffVersions_EffectiveFrom] ON [TariffVersions] ([EffectiveFrom]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261202014200_InitialCreate'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261202014200_InitialCreate', N'10.0.15');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261202053036_AddStage2EnterpriseFeatures'
)
BEGIN
    DROP INDEX [IX_TariffVersions_EffectiveFrom] ON [TariffVersions];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261202053036_AddStage2EnterpriseFeatures'
)
BEGIN
    ALTER TABLE [TariffVersions] ADD [CustomerType] int NOT NULL DEFAULT 0;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261202053036_AddStage2EnterpriseFeatures'
)
BEGIN
    ALTER TABLE [Payments] ADD [PaymentMethod] int NOT NULL DEFAULT 0;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261202053036_AddStage2EnterpriseFeatures'
)
BEGIN
    ALTER TABLE [MeterReadings] ADD [CarryoverKwh] int NOT NULL DEFAULT 0;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261202053036_AddStage2EnterpriseFeatures'
)
BEGIN
    ALTER TABLE [Invoices] ADD [CarryoverKwh] int NOT NULL DEFAULT 0;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261202053036_AddStage2EnterpriseFeatures'
)
BEGIN
    ALTER TABLE [Invoices] ADD [CustomerTypeSnapshot] int NOT NULL DEFAULT 0;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261202053036_AddStage2EnterpriseFeatures'
)
BEGIN
    ALTER TABLE [Customers] ADD [CustomerType] int NOT NULL DEFAULT 0;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261202053036_AddStage2EnterpriseFeatures'
)
BEGIN
    CREATE TABLE [AppUsers] (
        [Id] int NOT NULL IDENTITY,
        [Username] nvarchar(50) NOT NULL,
        [FullName] nvarchar(120) NOT NULL,
        [PasswordHash] nvarchar(200) NOT NULL,
        [Role] int NOT NULL,
        [IsActive] bit NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_AppUsers] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261202053036_AddStage2EnterpriseFeatures'
)
BEGIN
    CREATE TABLE [AuditLogs] (
        [Id] int NOT NULL IDENTITY,
        [Timestamp] datetime2 NOT NULL,
        [Username] nvarchar(50) NOT NULL,
        [ActorFullName] nvarchar(120) NOT NULL,
        [ActorRole] nvarchar(40) NOT NULL,
        [Action] nvarchar(80) NOT NULL,
        [EntityType] nvarchar(50) NOT NULL,
        [EntityKey] nvarchar(80) NOT NULL,
        [Summary] nvarchar(400) NOT NULL,
        CONSTRAINT [PK_AuditLogs] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261202053036_AddStage2EnterpriseFeatures'
)
BEGIN
    CREATE TABLE [MeterReplacements] (
        [Id] int NOT NULL IDENTITY,
        [CustomerId] int NOT NULL,
        [OldMeterId] int NOT NULL,
        [NewMeterId] int NOT NULL,
        [PeriodYear] int NOT NULL,
        [PeriodMonth] int NOT NULL,
        [OldMeterStartIndex] int NOT NULL,
        [OldMeterFinalIndex] int NOT NULL,
        [OldMeterKwh] int NOT NULL,
        [NewMeterInitialIndex] int NOT NULL,
        [Reason] nvarchar(250) NOT NULL,
        [ReplacedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_MeterReplacements] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_MeterReplacements_Customers_CustomerId] FOREIGN KEY ([CustomerId]) REFERENCES [Customers] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_MeterReplacements_Meters_NewMeterId] FOREIGN KEY ([NewMeterId]) REFERENCES [Meters] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_MeterReplacements_Meters_OldMeterId] FOREIGN KEY ([OldMeterId]) REFERENCES [Meters] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261202053036_AddStage2EnterpriseFeatures'
)
BEGIN
    CREATE UNIQUE INDEX [IX_TariffVersions_CustomerType_EffectiveFrom] ON [TariffVersions] ([CustomerType], [EffectiveFrom]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261202053036_AddStage2EnterpriseFeatures'
)
BEGIN
    CREATE UNIQUE INDEX [IX_AppUsers_Username] ON [AppUsers] ([Username]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261202053036_AddStage2EnterpriseFeatures'
)
BEGIN
    CREATE INDEX [IX_AuditLogs_Timestamp] ON [AuditLogs] ([Timestamp]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261202053036_AddStage2EnterpriseFeatures'
)
BEGIN
    CREATE INDEX [IX_MeterReplacements_CustomerId_ReplacedAt] ON [MeterReplacements] ([CustomerId], [ReplacedAt]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261202053036_AddStage2EnterpriseFeatures'
)
BEGIN
    CREATE UNIQUE INDEX [IX_MeterReplacements_NewMeterId] ON [MeterReplacements] ([NewMeterId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261202053036_AddStage2EnterpriseFeatures'
)
BEGIN
    CREATE INDEX [IX_MeterReplacements_OldMeterId] ON [MeterReplacements] ([OldMeterId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261202053036_AddStage2EnterpriseFeatures'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261202053036_AddStage2EnterpriseFeatures', N'10.0.15');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261202054702_AddStage3ConcurrencyRowVersion'
)
BEGIN
    ALTER TABLE [TariffVersions] ADD [RowVersion] rowversion NOT NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261202054702_AddStage3ConcurrencyRowVersion'
)
BEGIN
    ALTER TABLE [MeterReadings] ADD [RowVersion] rowversion NOT NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261202054702_AddStage3ConcurrencyRowVersion'
)
BEGIN
    ALTER TABLE [Customers] ADD [RowVersion] rowversion NOT NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261202054702_AddStage3ConcurrencyRowVersion'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261202054702_AddStage3ConcurrencyRowVersion', N'10.0.15');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
    DROP INDEX [IX_TariffTiers_TariffVersionId_TierOrder] ON [TariffTiers];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
    DROP INDEX [IX_MeterReadings_BillingPeriodId] ON [MeterReadings];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
    DROP INDEX [IX_Invoices_MeterId_BillingPeriodId] ON [Invoices];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
    DROP INDEX [IX_Invoices_MeterReadingId] ON [Invoices];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
    ALTER TABLE [TariffVersions] ADD [ApprovedAt] datetime2 NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
    ALTER TABLE [TariffVersions] ADD [ApprovedBy] nvarchar(50) NOT NULL DEFAULT N'';
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
    ALTER TABLE [TariffVersions] ADD [DecisionNumber] nvarchar(40) NOT NULL DEFAULT N'';
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
    ALTER TABLE [TariffVersions] ADD [EffectiveTo] date NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
    ALTER TABLE [TariffVersions] ADD [IsActive] bit NOT NULL DEFAULT CAST(1 AS bit);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
    ALTER TABLE [TariffTiers] ADD [FromKwh] int NOT NULL DEFAULT 0;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
    ALTER TABLE [TariffTiers] ADD [TariffGroupId] int NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
    ALTER TABLE [TariffTiers] ADD [TimeSlot] int NOT NULL DEFAULT 0;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
    ALTER TABLE [TariffTiers] ADD [UnitPriceDecimal] decimal(12,2) NOT NULL DEFAULT 0.0;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
    ALTER TABLE [TariffTiers] ADD [VoltageLevel] int NOT NULL DEFAULT 0;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
    ALTER TABLE [Payments] ADD [BankReferenceCode] nvarchar(60) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
    ALTER TABLE [Meters] ADD [CalibrationDueDate] date NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
    ALTER TABLE [Meters] ADD [ContractId] int NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
    ALTER TABLE [Meters] ADD [DialDigits] tinyint NOT NULL DEFAULT CAST(5 AS tinyint);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
    ALTER TABLE [Meters] ADD [IsAmr] bit NOT NULL DEFAULT CAST(0 AS bit);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
    ALTER TABLE [Meters] ADD [Multiplier] decimal(8,2) NOT NULL DEFAULT 1.0;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
    ALTER TABLE [Meters] ADD [PhaseType] tinyint NOT NULL DEFAULT CAST(1 AS tinyint);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
    ALTER TABLE [Meters] ADD [SealCode] nvarchar(40) NOT NULL DEFAULT N'';
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
    ALTER TABLE [MeterReplacements] ADD [NewCalibrationDueDate] date NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
    ALTER TABLE [MeterReplacements] ADD [NewSealCode] nvarchar(40) NOT NULL DEFAULT N'';
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
    ALTER TABLE [MeterReplacements] ADD [OldMeterDialDigits] tinyint NOT NULL DEFAULT CAST(5 AS tinyint);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
    ALTER TABLE [MeterReplacements] ADD [OldMeterIsRollover] bit NOT NULL DEFAULT CAST(0 AS bit);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
    ALTER TABLE [MeterReplacements] ADD [OldMeterMultiplier] decimal(8,2) NOT NULL DEFAULT 1.0;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
    ALTER TABLE [MeterReplacements] ADD [OldSealCode] nvarchar(40) NOT NULL DEFAULT N'';
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
    ALTER TABLE [MeterReadings] ADD [AnomalyReason] nvarchar(300) NOT NULL DEFAULT N'';
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
    ALTER TABLE [MeterReadings] ADD [ApprovalStatus] int NOT NULL DEFAULT 2;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
    ALTER TABLE [MeterReadings] ADD [ApprovedAt] datetime2 NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
    ALTER TABLE [MeterReadings] ADD [ApprovedBy] nvarchar(50) NOT NULL DEFAULT N'';
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
    ALTER TABLE [MeterReadings] ADD [DeviationPercent] decimal(8,2) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
    ALTER TABLE [MeterReadings] ADD [IsRollover] bit NOT NULL DEFAULT CAST(0 AS bit);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
    ALTER TABLE [MeterReadings] ADD [NewIndexCd] int NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
    ALTER TABLE [MeterReadings] ADD [NewIndexTd] int NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
    ALTER TABLE [MeterReadings] ADD [OldIndexCd] int NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
    ALTER TABLE [MeterReadings] ADD [OldIndexTd] int NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
    ALTER TABLE [MeterReadings] ADD [PhotoUrl] nvarchar(300) NOT NULL DEFAULT N'';
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
    ALTER TABLE [Invoices] ADD [ContractId] int NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
    ALTER TABLE [Invoices] ADD [DueDate] date NOT NULL DEFAULT '0001-01-01';
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
    ALTER TABLE [Invoices] ADD [HouseholdCountSnapshot] int NOT NULL DEFAULT 1;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
    ALTER TABLE [Invoices] ADD [InvoiceKind] int NOT NULL DEFAULT 1;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
    ALTER TABLE [Invoices] ADD [InvoiceStatus] int NOT NULL DEFAULT 2;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
    ALTER TABLE [Invoices] ADD [LastTaxError] nvarchar(300) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
    ALTER TABLE [Invoices] ADD [OriginalInvoiceId] int NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
    ALTER TABLE [Invoices] ADD [RefundVnd] bigint NOT NULL DEFAULT CAST(0 AS bigint);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
    ALTER TABLE [Invoices] ADD [RetryCount] int NOT NULL DEFAULT 0;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
    ALTER TABLE [Invoices] ADD [SeriesSymbol] nvarchar(20) NOT NULL DEFAULT N'1C26TĐL';
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
    ALTER TABLE [Invoices] ADD [SignedAt] datetime2 NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
    ALTER TABLE [Invoices] ADD [SurchargeVnd] bigint NOT NULL DEFAULT CAST(0 AS bigint);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
    ALTER TABLE [Invoices] ADD [TaxAuthorityCode] nvarchar(40) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
    ALTER TABLE [Invoices] ADD [XmlPayload] nvarchar(max) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
    ALTER TABLE [InvoiceLines] ADD [SegmentLabel] nvarchar(100) NOT NULL DEFAULT N'';
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
    ALTER TABLE [InvoiceLines] ADD [TimeSlot] int NOT NULL DEFAULT 0;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
    ALTER TABLE [InvoiceLines] ADD [UnitPriceDecimal] decimal(12,2) NOT NULL DEFAULT 0.0;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
    ALTER TABLE [Customers] ADD [CccdMst] nvarchar(20) NOT NULL DEFAULT N'';
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
    ALTER TABLE [Customers] ADD [CustomerCategory] int NOT NULL DEFAULT 1;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
    ALTER TABLE [Customers] ADD [Email] nvarchar(100) NOT NULL DEFAULT N'';
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
    ALTER TABLE [Customers] ADD [Phone] nvarchar(15) NOT NULL DEFAULT N'';
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
    ALTER TABLE [BillingPeriods] ADD [FromDate] date NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
    ALTER TABLE [BillingPeriods] ADD [IsClosed] bit NOT NULL DEFAULT CAST(0 AS bit);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
    ALTER TABLE [BillingPeriods] ADD [ToDate] date NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
    ALTER TABLE [AuditLogs] ADD [NewDataJson] nvarchar(max) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
    ALTER TABLE [AuditLogs] ADD [OldDataJson] nvarchar(max) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
    ALTER TABLE [AppUsers] ADD [CustomerId] int NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
    ALTER TABLE [AppUsers] ADD [FailedLoginCount] int NOT NULL DEFAULT 0;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
    ALTER TABLE [AppUsers] ADD [LockoutEndUtc] datetime2 NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
    ALTER TABLE [AppUsers] ADD [RefreshToken] nvarchar(128) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
    ALTER TABLE [AppUsers] ADD [RefreshTokenExpiryUtc] datetime2 NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
    CREATE TABLE [CustomerRequests] (
        [Id] int NOT NULL IDENTITY,
        [CustomerId] int NULL,
        [RequestCode] nvarchar(32) NOT NULL,
        [RequestType] int NOT NULL,
        [ApplicantName] nvarchar(120) NOT NULL,
        [Phone] nvarchar(20) NOT NULL,
        [Address] nvarchar(250) NOT NULL,
        [Description] nvarchar(600) NOT NULL,
        [Status] int NOT NULL,
        [ResponseNote] nvarchar(400) NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        [ResolvedAt] datetime2 NULL,
        CONSTRAINT [PK_CustomerRequests] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_CustomerRequests_Customers_CustomerId] FOREIGN KEY ([CustomerId]) REFERENCES [Customers] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
    CREATE TABLE [InspectionTickets] (
        [Id] int NOT NULL IDENTITY,
        [MeterReadingId] int NOT NULL,
        [TicketCode] nvarchar(32) NOT NULL,
        [Reason] nvarchar(300) NOT NULL,
        [AssignedTo] nvarchar(50) NOT NULL,
        [FieldFindings] nvarchar(400) NOT NULL,
        [ConfirmedIndex] int NULL,
        [EvidencePhotoUrl] nvarchar(300) NOT NULL,
        [Status] int NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        [ResolvedAt] datetime2 NULL,
        [ResolvedBy] nvarchar(50) NOT NULL,
        CONSTRAINT [PK_InspectionTickets] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_InspectionTickets_MeterReadings_MeterReadingId] FOREIGN KEY ([MeterReadingId]) REFERENCES [MeterReadings] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
    CREATE TABLE [NotificationLogs] (
        [Id] int NOT NULL IDENTITY,
        [CustomerId] int NOT NULL,
        [InvoiceId] int NULL,
        [Channel] int NOT NULL,
        [NotificationType] nvarchar(50) NOT NULL,
        [Recipient] nvarchar(120) NOT NULL,
        [Title] nvarchar(200) NOT NULL,
        [Content] nvarchar(600) NOT NULL,
        [Status] nvarchar(40) NOT NULL,
        [SentAt] datetime2 NOT NULL,
        CONSTRAINT [PK_NotificationLogs] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_NotificationLogs_Customers_CustomerId] FOREIGN KEY ([CustomerId]) REFERENCES [Customers] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_NotificationLogs_Invoices_InvoiceId] FOREIGN KEY ([InvoiceId]) REFERENCES [Invoices] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
    CREATE TABLE [Substations] (
        [Id] int NOT NULL IDENTITY,
        [Code] nvarchar(32) NOT NULL,
        [Name] nvarchar(150) NOT NULL,
        [Area] nvarchar(150) NOT NULL,
        [CapacityKva] int NOT NULL,
        [IsActive] bit NOT NULL,
        CONSTRAINT [PK_Substations] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
    CREATE TABLE [TariffGroups] (
        [Id] int NOT NULL IDENTITY,
        [Code] nvarchar(32) NOT NULL,
        [Name] nvarchar(150) NOT NULL,
        [PricingMode] int NOT NULL,
        [LegacyCustomerType] int NOT NULL,
        CONSTRAINT [PK_TariffGroups] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
    CREATE TABLE [ReadingRoutes] (
        [Id] int NOT NULL IDENTITY,
        [Code] nvarchar(32) NOT NULL,
        [Name] nvarchar(150) NOT NULL,
        [SubstationId] int NOT NULL,
        [AssignedReaderUsername] nvarchar(50) NOT NULL,
        [StandardReadingDay] int NOT NULL,
        [IsActive] bit NOT NULL,
        CONSTRAINT [PK_ReadingRoutes] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_ReadingRoutes_Substations_SubstationId] FOREIGN KEY ([SubstationId]) REFERENCES [Substations] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
    CREATE TABLE [ElectricityContracts] (
        [Id] int NOT NULL IDENTITY,
        [CustomerId] int NOT NULL,
        [ContractNumber] nvarchar(32) NOT NULL,
        [ReadingRouteId] int NULL,
        [HouseholdCount] int NOT NULL,
        [VoltageLevel] int NOT NULL,
        [Status] int NOT NULL,
        [SignedDate] date NOT NULL,
        [ServiceAddress] nvarchar(250) NOT NULL,
        CONSTRAINT [PK_ElectricityContracts] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_ElectricityContracts_HouseholdCount] CHECK ([HouseholdCount] >= 1),
        CONSTRAINT [FK_ElectricityContracts_Customers_CustomerId] FOREIGN KEY ([CustomerId]) REFERENCES [Customers] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_ElectricityContracts_ReadingRoutes_ReadingRouteId] FOREIGN KEY ([ReadingRouteId]) REFERENCES [ReadingRoutes] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
    CREATE TABLE [ContractPurposes] (
        [Id] int NOT NULL IDENTITY,
        [ContractId] int NOT NULL,
        [TariffGroupId] int NOT NULL,
        [Percentage] decimal(5,2) NOT NULL,
        CONSTRAINT [PK_ContractPurposes] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_ContractPurposes_Percentage] CHECK ([Percentage] > 0 AND [Percentage] <= 100),
        CONSTRAINT [FK_ContractPurposes_ElectricityContracts_ContractId] FOREIGN KEY ([ContractId]) REFERENCES [ElectricityContracts] ([Id]) ON DELETE CASCADE,
        CONSTRAINT [FK_ContractPurposes_TariffGroups_TariffGroupId] FOREIGN KEY ([TariffGroupId]) REFERENCES [TariffGroups] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
    CREATE TABLE [CutoffOrders] (
        [Id] int NOT NULL IDENTITY,
        [InvoiceId] int NOT NULL,
        [ContractId] int NULL,
        [OrderCode] nvarchar(32) NOT NULL,
        [OrderType] int NOT NULL,
        [Status] int NOT NULL,
        [Reminder1SentAt] datetime2 NULL,
        [Reminder2SentAt] datetime2 NULL,
        [ProposedBy] nvarchar(50) NOT NULL,
        [ApprovedBy] nvarchar(50) NOT NULL,
        [ApprovedAt] datetime2 NULL,
        [ExecutedBy] nvarchar(50) NOT NULL,
        [ExecutedAt] datetime2 NULL,
        [SealCode] nvarchar(40) NOT NULL,
        [Note] nvarchar(300) NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_CutoffOrders] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_CutoffOrders_ElectricityContracts_ContractId] FOREIGN KEY ([ContractId]) REFERENCES [ElectricityContracts] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_CutoffOrders_Invoices_InvoiceId] FOREIGN KEY ([InvoiceId]) REFERENCES [Invoices] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
    CREATE INDEX [IX_TariffTiers_TariffGroupId] ON [TariffTiers] ([TariffGroupId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_TariffTiers_TariffVersionId_TariffGroupId_VoltageLevel_TimeSlot_TierOrder] ON [TariffTiers] ([TariffVersionId], [TariffGroupId], [VoltageLevel], [TimeSlot], [TierOrder]) WHERE [TariffGroupId] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [UX_ThanhToan_Ref] ON [Payments] ([BankReferenceCode]) WHERE [BankReferenceCode] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
    CREATE INDEX [IX_Meters_ContractId] ON [Meters] ([ContractId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
    EXEC(N'ALTER TABLE [Meters] ADD CONSTRAINT [CK_Meters_Multiplier] CHECK ([Multiplier] > 0)');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
    CREATE INDEX [IX_MeterReadings_BillingPeriodId_ApprovalStatus] ON [MeterReadings] ([BillingPeriodId], [ApprovalStatus]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
    CREATE INDEX [IX_HoaDon_CongNo] ON [Invoices] ([InvoiceStatus], [DueDate]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
    CREATE INDEX [IX_Invoices_ContractId] ON [Invoices] ([ContractId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
    CREATE INDEX [IX_Invoices_OriginalInvoiceId] ON [Invoices] ([OriginalInvoiceId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [UX_HoaDon_Goc] ON [Invoices] ([MeterId], [BillingPeriodId]) WHERE [InvoiceKind] = 1');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [UX_HoaDon_Reading_Goc] ON [Invoices] ([MeterReadingId]) WHERE [InvoiceKind] = 1');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
    EXEC(N'ALTER TABLE [Invoices] ADD CONSTRAINT [CK_HoaDon_TongTien] CHECK ([TotalVnd] = [SubtotalVnd] + [SurchargeVnd] - [RefundVnd] + [VatAmountVnd])');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
    CREATE INDEX [IX_Customers_CccdMst] ON [Customers] ([CccdMst]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
    CREATE INDEX [IX_Customers_Phone] ON [Customers] ([Phone]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
    CREATE INDEX [IX_AppUsers_CustomerId] ON [AppUsers] ([CustomerId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
    CREATE UNIQUE INDEX [IX_ContractPurposes_ContractId_TariffGroupId] ON [ContractPurposes] ([ContractId], [TariffGroupId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
    CREATE INDEX [IX_ContractPurposes_TariffGroupId] ON [ContractPurposes] ([TariffGroupId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
    CREATE INDEX [IX_CustomerRequests_CustomerId] ON [CustomerRequests] ([CustomerId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
    CREATE UNIQUE INDEX [IX_CustomerRequests_RequestCode] ON [CustomerRequests] ([RequestCode]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
    CREATE INDEX [IX_CutoffOrders_ContractId] ON [CutoffOrders] ([ContractId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
    CREATE INDEX [IX_CutoffOrders_InvoiceId] ON [CutoffOrders] ([InvoiceId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
    CREATE UNIQUE INDEX [IX_CutoffOrders_OrderCode] ON [CutoffOrders] ([OrderCode]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
    CREATE UNIQUE INDEX [IX_ElectricityContracts_ContractNumber] ON [ElectricityContracts] ([ContractNumber]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
    CREATE INDEX [IX_ElectricityContracts_CustomerId] ON [ElectricityContracts] ([CustomerId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
    CREATE INDEX [IX_ElectricityContracts_ReadingRouteId] ON [ElectricityContracts] ([ReadingRouteId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
    CREATE INDEX [IX_InspectionTickets_MeterReadingId] ON [InspectionTickets] ([MeterReadingId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
    CREATE UNIQUE INDEX [IX_InspectionTickets_TicketCode] ON [InspectionTickets] ([TicketCode]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
    CREATE INDEX [IX_NotificationLogs_CustomerId] ON [NotificationLogs] ([CustomerId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
    CREATE INDEX [IX_NotificationLogs_InvoiceId] ON [NotificationLogs] ([InvoiceId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
    CREATE INDEX [IX_NotificationLogs_SentAt] ON [NotificationLogs] ([SentAt]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
    CREATE UNIQUE INDEX [IX_ReadingRoutes_Code] ON [ReadingRoutes] ([Code]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
    CREATE INDEX [IX_ReadingRoutes_SubstationId] ON [ReadingRoutes] ([SubstationId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Substations_Code] ON [Substations] ([Code]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
    CREATE UNIQUE INDEX [IX_TariffGroups_Code] ON [TariffGroups] ([Code]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
    ALTER TABLE [AppUsers] ADD CONSTRAINT [FK_AppUsers_Customers_CustomerId] FOREIGN KEY ([CustomerId]) REFERENCES [Customers] ([Id]) ON DELETE NO ACTION;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
    ALTER TABLE [Invoices] ADD CONSTRAINT [FK_Invoices_ElectricityContracts_ContractId] FOREIGN KEY ([ContractId]) REFERENCES [ElectricityContracts] ([Id]) ON DELETE NO ACTION;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
    ALTER TABLE [Invoices] ADD CONSTRAINT [FK_Invoices_Invoices_OriginalInvoiceId] FOREIGN KEY ([OriginalInvoiceId]) REFERENCES [Invoices] ([Id]) ON DELETE NO ACTION;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
    ALTER TABLE [Meters] ADD CONSTRAINT [FK_Meters_ElectricityContracts_ContractId] FOREIGN KEY ([ContractId]) REFERENCES [ElectricityContracts] ([Id]) ON DELETE NO ACTION;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
    ALTER TABLE [TariffTiers] ADD CONSTRAINT [FK_TariffTiers_TariffGroups_TariffGroupId] FOREIGN KEY ([TariffGroupId]) REFERENCES [TariffGroups] ([Id]) ON DELETE NO ACTION;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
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
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207211601_AddStage5ElectricityBillProMax'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261207211601_AddStage5ElectricityBillProMax', N'10.0.15');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261211135023_AddEncryptedPasswordToAppUser'
)
BEGIN
    ALTER TABLE [AppUsers] ADD [EncryptedPassword] nvarchar(300) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261211135023_AddEncryptedPasswordToAppUser'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261211135023_AddEncryptedPasswordToAppUser', N'10.0.15');
END;

COMMIT;
GO

