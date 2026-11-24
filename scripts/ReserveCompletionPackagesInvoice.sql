BEGIN TRANSACTION;
CREATE TABLE [ReserveInvoices] (
    [Id] bigint NOT NULL IDENTITY,
    [Kind] nvarchar(20) NOT NULL,
    [ReserveId] bigint NOT NULL,
    [FileName] nvarchar(255) NOT NULL,
    [ContentType] nvarchar(40) NOT NULL,
    [Content] varbinary(max) NOT NULL,
    [UploadedByUserId] bigint NOT NULL,
    [CreatedAt] datetime2 NOT NULL,
    CONSTRAINT [PK_ReserveInvoices] PRIMARY KEY ([Id])
);

CREATE UNIQUE INDEX [IX_ReserveInvoices_Kind_ReserveId] ON [ReserveInvoices] ([Kind], [ReserveId]) WHERE [Kind] IS NOT NULL AND [ReserveId] IS NOT NULL;

INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
VALUES (N'20261121120000_ReserveInvoices', N'9.0.0');

CREATE TABLE [ReservePackageAdjustments] (
    [Id] bigint NOT NULL IDENTITY,
    [Kind] nvarchar(20) NOT NULL,
    [ReserveId] bigint NOT NULL,
    [PackageId] bigint NOT NULL,
    [PackageName] nvarchar(300) NULL,
    [Action] nvarchar(10) NOT NULL,
    [PackagePrice] float NOT NULL,
    [OnlineAmount] float NOT NULL,
    [RefundAmount] float NOT NULL,
    [Reason] nvarchar(1000) NULL,
    [ActorUserId] bigint NOT NULL,
    [ByAdmin] bit NOT NULL,
    [CreatedAt] datetime2 NOT NULL,
    CONSTRAINT [PK_ReservePackageAdjustments] PRIMARY KEY ([Id])
);

CREATE INDEX [IX_ReservePackageAdjustments_Kind_ReserveId_CreatedAt] ON [ReservePackageAdjustments] ([Kind], [ReserveId], [CreatedAt]);

INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
VALUES (N'20261121121000_ReservePackageAdjustments', N'9.0.0');

ALTER TABLE [ClinicReserves] ADD [FinalCommissionApplied] bit NOT NULL DEFAULT CAST(0 AS bit);

ALTER TABLE [CoachReserves] ADD [FinalCommissionApplied] bit NOT NULL DEFAULT CAST(0 AS bit);

ALTER TABLE [GroomerReserves] ADD [FinalCommissionApplied] bit NOT NULL DEFAULT CAST(0 AS bit);

ALTER TABLE [CompanionReserves] ADD [FinalCommissionApplied] bit NOT NULL DEFAULT CAST(0 AS bit);

INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
VALUES (N'20261121122000_ReserveFinalCommission', N'9.0.0');

ALTER TABLE [PansionReserves] ADD [FinalAmount] float NULL;

ALTER TABLE [PansionReserves] ADD [ReceivedAtVenue] float NOT NULL DEFAULT 0.0E0;

ALTER TABLE [PansionReserves] ADD [DebtAmount] float NOT NULL DEFAULT 0.0E0;

ALTER TABLE [PansionReserves] ADD [NotReceived] bit NOT NULL DEFAULT CAST(0 AS bit);

ALTER TABLE [PansionReserves] ADD [FinalCommissionApplied] bit NOT NULL DEFAULT CAST(0 AS bit);

ALTER TABLE [PansionReserves] ADD [DebtPaidByWallet] bit NOT NULL DEFAULT CAST(0 AS bit);

ALTER TABLE [PansionReserves] ADD [CompleteDetail] nvarchar(max) NULL;

ALTER TABLE [PansionReserves] ADD [CompletedByUserId] bigint NULL;

ALTER TABLE [PansionReserves] ADD [DoneDate] datetime2 NULL;

ALTER TABLE [PansionReserves] ADD [DebtPaidDate] datetime2 NULL;

ALTER TABLE [PansionReserves] ADD [CommissionPercent] decimal(18,2) NOT NULL DEFAULT 0.0;

ALTER TABLE [SchoolReserves] ADD [FinalAmount] float NULL;

ALTER TABLE [SchoolReserves] ADD [ReceivedAtVenue] float NOT NULL DEFAULT 0.0E0;

ALTER TABLE [SchoolReserves] ADD [DebtAmount] float NOT NULL DEFAULT 0.0E0;

ALTER TABLE [SchoolReserves] ADD [NotReceived] bit NOT NULL DEFAULT CAST(0 AS bit);

ALTER TABLE [SchoolReserves] ADD [FinalCommissionApplied] bit NOT NULL DEFAULT CAST(0 AS bit);

ALTER TABLE [SchoolReserves] ADD [DebtPaidByWallet] bit NOT NULL DEFAULT CAST(0 AS bit);

ALTER TABLE [SchoolReserves] ADD [CompleteDetail] nvarchar(max) NULL;

ALTER TABLE [SchoolReserves] ADD [CompletedByUserId] bigint NULL;

ALTER TABLE [SchoolReserves] ADD [DoneDate] datetime2 NULL;

ALTER TABLE [SchoolReserves] ADD [DebtPaidDate] datetime2 NULL;

ALTER TABLE [SchoolReserves] ADD [CommissionPercent] decimal(18,2) NOT NULL DEFAULT 0.0;

ALTER TABLE [SchoolReserves] ADD [ScheduledAt] datetime2 NULL;

CREATE TABLE [ReserveExtraPackages] (
    [Id] bigint NOT NULL IDENTITY,
    [Kind] nvarchar(20) NOT NULL,
    [VenueId] bigint NOT NULL,
    [Name] nvarchar(300) NOT NULL,
    [Price] float NOT NULL,
    [Active] bit NOT NULL,
    CONSTRAINT [PK_ReserveExtraPackages] PRIMARY KEY ([Id])
);

CREATE INDEX [IX_ReserveExtraPackages_Kind_VenueId] ON [ReserveExtraPackages] ([Kind], [VenueId]);

CREATE TABLE [ReserveExtraPackageItems] (
    [Id] bigint NOT NULL IDENTITY,
    [Kind] nvarchar(20) NOT NULL,
    [ReserveId] bigint NOT NULL,
    [PackageId] bigint NOT NULL,
    [Name] nvarchar(300) NOT NULL,
    [Price] float NOT NULL,
    [Removed] bit NOT NULL,
    [RemovalReason] nvarchar(1000) NULL,
    [ChangedByUserId] bigint NOT NULL,
    [ChangedAt] datetime2 NOT NULL,
    CONSTRAINT [PK_ReserveExtraPackageItems] PRIMARY KEY ([Id])
);

CREATE INDEX [IX_ReserveExtraPackageItems_Kind_ReserveId] ON [ReserveExtraPackageItems] ([Kind], [ReserveId]);

INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
VALUES (N'20261121123000_StaySchoolCompletion', N'9.0.0');

COMMIT;
GO

