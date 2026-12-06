-- Optional equivalent of 20261205143000_PastilFreeCourier for SQL Server.
-- Run against the intended Pastil database before deploying the new API/Payment binaries.
SET XACT_ABORT ON;
BEGIN TRY
    BEGIN TRANSACTION;
    DECLARE @migrationLock int;
    EXEC @migrationLock = sys.sp_getapplock @Resource = N'PastilFreeCourierMigration',
        @LockMode = N'Exclusive', @LockOwner = N'Transaction', @LockTimeout = 15000;
    IF @migrationLock < 0 THROW 51000, 'Could not acquire migration lock.', 1;
    IF OBJECT_ID(N'dbo.__EFMigrationsHistory', N'U') IS NULL
        THROW 51000, 'This database does not have the expected EF migration history.', 1;

    IF NOT EXISTS (SELECT 1 FROM dbo.__EFMigrationsHistory WHERE MigrationId = N'20261205143000_PastilFreeCourier')
    BEGIN
        IF COL_LENGTH(N'dbo.Carts', N'PastilDeliveryDiscount') IS NULL
            ALTER TABLE dbo.Carts ADD PastilDeliveryDiscount float NOT NULL CONSTRAINT DF_Carts_PastilDeliveryDiscount DEFAULT (0);
        IF COL_LENGTH(N'dbo.ProductOrders', N'PastilDeliveryDiscount') IS NULL
            ALTER TABLE dbo.ProductOrders ADD PastilDeliveryDiscount float NOT NULL CONSTRAINT DF_ProductOrders_PastilDeliveryDiscount DEFAULT (0);
        IF COL_LENGTH(N'dbo.CartStores', N'DeliveryDiscount') IS NULL
            ALTER TABLE dbo.CartStores ADD DeliveryDiscount float NOT NULL CONSTRAINT DF_CartStores_DeliveryDiscount DEFAULT (0);
        IF COL_LENGTH(N'dbo.ProductOrderStores', N'DeliveryDiscount') IS NULL
            ALTER TABLE dbo.ProductOrderStores ADD DeliveryDiscount float NOT NULL CONSTRAINT DF_ProductOrderStores_DeliveryDiscount DEFAULT (0);
        IF (SELECT COUNT(*) FROM (VALUES
            (N'Carts', N'PastilDeliveryDiscount'), (N'ProductOrders', N'PastilDeliveryDiscount'),
            (N'CartStores', N'DeliveryDiscount'), (N'ProductOrderStores', N'DeliveryDiscount')) expected(TableName, ColumnName)
            INNER JOIN sys.tables t ON t.name = expected.TableName AND t.schema_id = SCHEMA_ID(N'dbo')
            INNER JOIN sys.columns c ON c.object_id = t.object_id AND c.name = expected.ColumnName
                AND c.system_type_id = 62 AND c.max_length = 8 AND c.is_nullable = 0) <> 4
            THROW 51000, 'Free-courier columns do not match the required schema.', 1;
        INSERT dbo.__EFMigrationsHistory(MigrationId, ProductVersion)
            VALUES(N'20261205143000_PastilFreeCourier', N'9.0.0');
    END;
    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
