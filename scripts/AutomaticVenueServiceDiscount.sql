-- EF migration 20261206120000_AutomaticVenueServiceDiscount.
-- Applies only this migration to the database selected by the connection.
SET NOCOUNT ON;
SET XACT_ABORT ON;
SET LOCK_TIMEOUT 15000;

BEGIN TRY
    BEGIN TRANSACTION;

    DECLARE @lockResult int;
    EXEC @lockResult = sys.sp_getapplock
        @Resource = N'__EFMigrationsLock', @LockMode = N'Exclusive',
        @LockOwner = N'Transaction', @LockTimeout = 15000;
    IF @lockResult < 0
        THROW 51000, 'EF migration lock unavailable.', 1;

    IF OBJECT_ID(N'dbo.__EFMigrationsHistory', N'U') IS NULL
        THROW 51001, 'EF migration history is missing.', 1;

    IF (SELECT COUNT(*) FROM dbo.__EFMigrationsHistory WHERE MigrationId IN (
        N'20261114120000_RebateTarget',
        N'20261118120000_VenueRebateFunding',
        N'20261118160000_VenueRebateScope')) <> 3
        THROW 51002, 'Expected rebate prerequisite migrations are missing.', 1;

    IF COL_LENGTH(N'dbo.Rebate', N'TargetType') IS NULL OR COL_LENGTH(N'dbo.Rebate', N'TargetId') IS NULL
        OR COL_LENGTH(N'dbo.Rebate', N'ScopeType') IS NULL OR COL_LENGTH(N'dbo.Rebate', N'ScopeId') IS NULL
        OR COL_LENGTH(N'dbo.Rebate', N'SiteFundedPercent') IS NULL OR COL_LENGTH(N'dbo.Rebate', N'ProviderFundedPercent') IS NULL
        OR COL_LENGTH(N'dbo.ClinicReserves', N'RebateId') IS NULL
        OR COL_LENGTH(N'dbo.CoachReserves', N'RebateId') IS NULL
        OR COL_LENGTH(N'dbo.GroomerReserves', N'RebateId') IS NULL
        THROW 51003, 'Existing rebate schema does not match the expected baseline.', 1;

    DECLARE @migrationId nvarchar(150) = N'20261206120000_AutomaticVenueServiceDiscount';
    DECLARE @recorded bit = IIF(EXISTS (
        SELECT 1 FROM dbo.__EFMigrationsHistory WHERE MigrationId = @migrationId), 1, 0);

    DECLARE @expected table (TableName sysname, ColumnName sysname);
    INSERT @expected (TableName, ColumnName) VALUES
        (N'Rebate', N'IsAutomatic'),
        (N'ClinicReserves', N'ServiceRebateQuoted'),
        (N'CoachReserves', N'ServiceRebateQuoted'),
        (N'GroomerReserves', N'ServiceRebateQuoted');

    IF @recorded = 0
    BEGIN
        IF EXISTS (SELECT 1 FROM @expected WHERE COL_LENGTH(N'dbo.' + TableName, ColumnName) IS NOT NULL)
            THROW 51004, 'Migration columns already exist without a matching history row.', 1;

        ALTER TABLE dbo.Rebate ADD IsAutomatic bit NOT NULL CONSTRAINT DF_Rebate_IsAutomatic DEFAULT (0);
        ALTER TABLE dbo.ClinicReserves ADD ServiceRebateQuoted bit NOT NULL CONSTRAINT DF_ClinicReserves_ServiceRebateQuoted DEFAULT (0);
        ALTER TABLE dbo.CoachReserves ADD ServiceRebateQuoted bit NOT NULL CONSTRAINT DF_CoachReserves_ServiceRebateQuoted DEFAULT (0);
        ALTER TABLE dbo.GroomerReserves ADD ServiceRebateQuoted bit NOT NULL CONSTRAINT DF_GroomerReserves_ServiceRebateQuoted DEFAULT (0);
    END;

    IF (SELECT COUNT(*)
        FROM @expected AS e
        JOIN sys.columns AS c ON c.object_id = OBJECT_ID(N'dbo.' + e.TableName) AND c.name = e.ColumnName
        JOIN sys.default_constraints AS d ON d.object_id = c.default_object_id
        WHERE c.system_type_id = TYPE_ID(N'bit') AND c.is_nullable = 0
            AND REPLACE(REPLACE(REPLACE(d.definition, N'(', N''), N')', N''), N' ', N'') = N'0') <> 4
        THROW 51005, 'Migration schema verification failed.', 1;

    IF @recorded = 0
        INSERT dbo.__EFMigrationsHistory (MigrationId, ProductVersion) VALUES (@migrationId, N'10.0.15');

    COMMIT TRANSACTION;
    SELECT DB_NAME() AS DatabaseName, @migrationId AS MigrationId,
        IIF(@recorded = 1, N'already applied', N'applied') AS Result;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
