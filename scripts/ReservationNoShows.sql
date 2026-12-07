-- EF migration 20261207120000_ReservationNoShows.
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
        OR OBJECT_ID(N'dbo.ReservationCancellationRequests', N'U') IS NULL
        OR OBJECT_ID(N'dbo.ReservationTransferSettlements', N'U') IS NULL
        THROW 51001, 'Expected reservation schema is missing.', 1;

    DECLARE @migrationId nvarchar(150) = N'20261207120000_ReservationNoShows';
    DECLARE @recorded bit = IIF(EXISTS (
        SELECT 1 FROM dbo.__EFMigrationsHistory WHERE MigrationId = @migrationId), 1, 0);
    DECLARE @tableId int = OBJECT_ID(N'dbo.ReservationNoShows', N'U');

    IF @recorded = 0
    BEGIN
        IF @tableId IS NOT NULL
            THROW 51002, 'ReservationNoShows exists without a matching migration history row.', 1;

        CREATE TABLE dbo.ReservationNoShows (
            Kind nvarchar(16) NOT NULL,
            ReserveId bigint NOT NULL,
            ReserveCreatedAt datetime2 NOT NULL,
            AdminUserId bigint NOT NULL,
            DecidedAt datetime2 NOT NULL,
            Reason nvarchar(1000) NOT NULL,
            RetainedAmount float NOT NULL,
            CONSTRAINT PK_ReservationNoShows PRIMARY KEY (Kind, ReserveId)
        );
        CREATE INDEX IX_ReservationNoShows_ReserveCreatedAt ON dbo.ReservationNoShows (ReserveCreatedAt);

        INSERT dbo.__EFMigrationsHistory (MigrationId, ProductVersion) VALUES (@migrationId, N'10.0.15');
        SET @tableId = OBJECT_ID(N'dbo.ReservationNoShows', N'U');
    END;

    IF @tableId IS NULL OR (SELECT COUNT(*) FROM sys.indexes WHERE object_id = @tableId AND is_disabled = 0
        AND name IN (N'PK_ReservationNoShows', N'IX_ReservationNoShows_ReserveCreatedAt')) <> 2
        THROW 51003, 'ReservationNoShows schema verification failed.', 1;

    COMMIT TRANSACTION;
    SELECT DB_NAME() AS DatabaseName, @migrationId AS MigrationId,
        IIF(@recorded = 1, N'already applied', N'applied') AS Result;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
