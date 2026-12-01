SET XACT_ABORT ON;
BEGIN TRANSACTION;
IF COL_LENGTH('dbo.Shipments', 'TipaxTraceCode') IS NULL
    ALTER TABLE dbo.Shipments ADD TipaxTraceCode nvarchar(64) NULL;
IF COL_LENGTH('dbo.Shipments', 'TipaxCorrelationId') IS NULL
    ALTER TABLE dbo.Shipments ADD TipaxCorrelationId nvarchar(128) NULL;
IF COL_LENGTH('dbo.Shipments', 'TipaxCarrierStatus') IS NULL
    ALTER TABLE dbo.Shipments ADD TipaxCarrierStatus nvarchar(200) NULL;
IF COL_LENGTH('dbo.Shipments', 'TipaxLastCheckedAtUtc') IS NULL
    ALTER TABLE dbo.Shipments ADD TipaxLastCheckedAtUtc datetime2 NULL;
IF COL_LENGTH('dbo.Shipments', 'TipaxStatusAtUtc') IS NULL
    ALTER TABLE dbo.Shipments ADD TipaxStatusAtUtc datetime2 NULL;
IF COL_LENGTH('dbo.Shipments', 'TipaxCancelAttemptAtUtc') IS NULL
    ALTER TABLE dbo.Shipments ADD TipaxCancelAttemptAtUtc datetime2 NULL;
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID('dbo.Shipments') AND name = 'IX_Shipments_TipaxTraceCode')
    EXEC(N'CREATE UNIQUE INDEX IX_Shipments_TipaxTraceCode ON dbo.Shipments(TipaxTraceCode) WHERE TipaxTraceCode IS NOT NULL');
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID('dbo.Shipments') AND name = 'IX_Shipments_TipaxCorrelationId')
    EXEC(N'CREATE UNIQUE INDEX IX_Shipments_TipaxCorrelationId ON dbo.Shipments(TipaxCorrelationId) WHERE TipaxCorrelationId IS NOT NULL');
IF NOT EXISTS (SELECT 1 FROM dbo.__EFMigrationsHistory WHERE MigrationId = N'20261130160000_TipaxShipmentLifecycle')
    INSERT dbo.__EFMigrationsHistory(MigrationId, ProductVersion) VALUES (N'20261130160000_TipaxShipmentLifecycle', N'9.0.0');
COMMIT;
