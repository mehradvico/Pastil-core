using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Persistence.Context;

namespace Persistence.Migrations
{
    [DbContext(typeof(DataBaseContext)), Migration("20261126120000_ReservationAutomation")]
    public class ReservationAutomation : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Same additive transaction as the standalone deployment. Configuration is preserved on rerun.
            migrationBuilder.Sql("""
                -- Additive deployment: existing configuration and operational records are never overwritten.
                SET NOCOUNT ON;
                SET XACT_ABORT ON;
                SET TRANSACTION ISOLATION LEVEL SERIALIZABLE;
                BEGIN TRY
                    BEGIN TRANSACTION;
                    DECLARE @lockResult int;
                    EXEC @lockResult = sys.sp_getapplock @Resource=N'Pastil.ReservationAutomation.Schema',
                        @LockMode='Exclusive', @LockOwner='Transaction', @LockTimeout=30000;
                    IF @lockResult < 0 THROW 51000, 'Reservation automation schema lock failed.', 1;
                
                    IF OBJECT_ID(N'dbo.ReservationAutomationSettings', N'U') IS NULL
                    BEGIN
                        CREATE TABLE dbo.ReservationAutomationSettings (
                            [Id] bigint NOT NULL IDENTITY(1,1) CONSTRAINT PK_ReservationAutomationSettings PRIMARY KEY,
                            [Enabled] bit NOT NULL CONSTRAINT DF_ReservationAutomationSettings_Enabled DEFAULT (0),
                            [ActivatedAt] datetime2 NOT NULL,
                            [PrimaryAdminId] bigint NULL,
                            [BackupAdminId] bigint NULL
                        );
                    END;
                
                    IF OBJECT_ID(N'dbo.ReservationAutomationRules', N'U') IS NULL
                    BEGIN
                        CREATE TABLE dbo.ReservationAutomationRules (
                            [Id] bigint NOT NULL IDENTITY(1,1) CONSTRAINT PK_ReservationAutomationRules PRIMARY KEY,
                            [Service] nvarchar(20) NOT NULL,
                            [Scenario] nvarchar(40) NOT NULL,
                            [InitialMinutes] int NOT NULL,
                            [ReminderMinutes] int NOT NULL,
                            [AdminMinutes] int NOT NULL,
                            [BackupMinutes] int NOT NULL,
                            [Enabled] bit NOT NULL
                        );
                    END;
                    IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id=OBJECT_ID(N'dbo.ReservationAutomationRules') AND name=N'IX_ReservationAutomationRules_Service_Scenario')
                        CREATE UNIQUE INDEX [IX_ReservationAutomationRules_Service_Scenario] ON dbo.ReservationAutomationRules ([Service], [Scenario]);
                
                    IF OBJECT_ID(N'dbo.ReservationAutomationFacts', N'U') IS NULL
                    BEGIN
                        CREATE TABLE dbo.ReservationAutomationFacts (
                            [Id] bigint NOT NULL IDENTITY(1,1) CONSTRAINT PK_ReservationAutomationFacts PRIMARY KEY,
                            [Kind] nvarchar(20) NOT NULL,
                            [ReserveId] bigint NOT NULL,
                            [Revision] nvarchar(200) NOT NULL,
                            [ReadyAt] datetime2 NULL,
                            [StartedAt] datetime2 NULL,
                            [ProviderArrivedAt] datetime2 NULL,
                            [ContactAttemptAt] datetime2 NULL,
                            [NoShowReportedAt] datetime2 NULL,
                            [CustomerCompletedAt] datetime2 NULL,
                            [HandoverAt] datetime2 NULL,
                            [DisputedAt] datetime2 NULL,
                            [ResolvedAt] datetime2 NULL,
                            [UpdatedAt] datetime2 NOT NULL
                        );
                    END;
                    IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id=OBJECT_ID(N'dbo.ReservationAutomationFacts') AND name=N'IX_ReservationAutomationFacts_Kind_ReserveId_Revision')
                        CREATE UNIQUE INDEX [IX_ReservationAutomationFacts_Kind_ReserveId_Revision] ON dbo.ReservationAutomationFacts ([Kind], [ReserveId], [Revision]);
                    IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id=OBJECT_ID(N'dbo.ReservationAutomationFacts') AND name=N'IX_ReservationAutomationFacts_UpdatedAt')
                        CREATE INDEX [IX_ReservationAutomationFacts_UpdatedAt] ON dbo.ReservationAutomationFacts ([UpdatedAt]);
                
                    IF OBJECT_ID(N'dbo.ReservationAutomationCases', N'U') IS NULL
                    BEGIN
                        CREATE TABLE dbo.ReservationAutomationCases (
                            [Id] bigint NOT NULL IDENTITY(1,1) CONSTRAINT PK_ReservationAutomationCases PRIMARY KEY,
                            [Kind] nvarchar(20) NOT NULL,
                            [ReserveId] bigint NOT NULL,
                            [Revision] nvarchar(200) NOT NULL,
                            [Scenario] nvarchar(40) NOT NULL,
                            [AnchorAt] datetime2 NOT NULL,
                            [LastSeenAt] datetime2 NOT NULL,
                            [ClosedAt] datetime2 NULL,
                            [AcknowledgedAt] datetime2 NULL,
                            [PrimaryAdminId] bigint NULL,
                            [BackupAdminId] bigint NULL
                        );
                    END;
                    IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id=OBJECT_ID(N'dbo.ReservationAutomationCases') AND name=N'IX_ReservationAutomationCases_Kind_ReserveId_Revision_Scenario')
                        CREATE UNIQUE INDEX [IX_ReservationAutomationCases_Kind_ReserveId_Revision_Scenario] ON dbo.ReservationAutomationCases ([Kind], [ReserveId], [Revision], [Scenario]);
                    IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id=OBJECT_ID(N'dbo.ReservationAutomationCases') AND name=N'IX_ReservationAutomationCases_ClosedAt_LastSeenAt')
                        CREATE INDEX [IX_ReservationAutomationCases_ClosedAt_LastSeenAt] ON dbo.ReservationAutomationCases ([ClosedAt], [LastSeenAt]);
                    IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id=OBJECT_ID(N'dbo.ReservationAutomationCases') AND name=N'IX_ReservationAutomationCases_PrimaryAdminId_ClosedAt')
                        CREATE INDEX [IX_ReservationAutomationCases_PrimaryAdminId_ClosedAt] ON dbo.ReservationAutomationCases ([PrimaryAdminId], [ClosedAt]);
                
                    IF OBJECT_ID(N'dbo.ReservationAutomationDeliveries', N'U') IS NULL
                    BEGIN
                        CREATE TABLE dbo.ReservationAutomationDeliveries (
                            [Id] bigint NOT NULL IDENTITY(1,1) CONSTRAINT PK_ReservationAutomationDeliveries PRIMARY KEY,
                            [CaseId] bigint NOT NULL,
                            [Stage] int NOT NULL,
                            [UserId] bigint NOT NULL,
                            [Channel] nvarchar(8) NOT NULL,
                            [Label] nvarchar(160) NOT NULL,
                            [CreatedAt] datetime2 NOT NULL,
                            [AttemptedAt] datetime2 NULL,
                            [CompletedAt] datetime2 NULL,
                            [Error] nvarchar(2000) NULL,
                            [SmsId] bigint NULL,
                            [PushNotificationId] bigint NULL,
                            CONSTRAINT FK_ReservationAutomationDeliveries_ReservationAutomationCases_CaseId FOREIGN KEY (CaseId) REFERENCES dbo.ReservationAutomationCases(Id)
                        );
                    END;
                    IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id=OBJECT_ID(N'dbo.ReservationAutomationDeliveries') AND name=N'IX_ReservationAutomationDeliveries_CaseId_Stage_UserId_Channel')
                        CREATE UNIQUE INDEX [IX_ReservationAutomationDeliveries_CaseId_Stage_UserId_Channel] ON dbo.ReservationAutomationDeliveries ([CaseId], [Stage], [UserId], [Channel]);
                    IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id=OBJECT_ID(N'dbo.ReservationAutomationDeliveries') AND name=N'IX_ReservationAutomationDeliveries_SmsId')
                        CREATE UNIQUE INDEX [IX_ReservationAutomationDeliveries_SmsId] ON dbo.ReservationAutomationDeliveries ([SmsId]) WHERE [SmsId] IS NOT NULL;
                    IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id=OBJECT_ID(N'dbo.ReservationAutomationDeliveries') AND name=N'IX_ReservationAutomationDeliveries_PushNotificationId')
                        CREATE UNIQUE INDEX [IX_ReservationAutomationDeliveries_PushNotificationId] ON dbo.ReservationAutomationDeliveries ([PushNotificationId]) WHERE [PushNotificationId] IS NOT NULL;
                    IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id=OBJECT_ID(N'dbo.ReservationAutomationDeliveries') AND name=N'IX_ReservationAutomationDeliveries_CompletedAt_AttemptedAt_CreatedAt')
                        CREATE INDEX [IX_ReservationAutomationDeliveries_CompletedAt_AttemptedAt_CreatedAt] ON dbo.ReservationAutomationDeliveries ([CompletedAt], [AttemptedAt], [CreatedAt]);
                
                    IF NOT EXISTS (SELECT 1 FROM dbo.ReservationAutomationSettings)
                        INSERT dbo.ReservationAutomationSettings (Enabled,ActivatedAt,PrimaryAdminId,BackupAdminId)
                        VALUES (0,GETDATE(),NULL,NULL);
                    DECLARE @rules TABLE (Service nvarchar(20),Scenario nvarchar(40),InitialMinutes int,ReminderMinutes int,AdminMinutes int,BackupMinutes int,Enabled bit);
                    INSERT @rules VALUES
                        (N'grooming',N'provider_accept',0,10,30,45,1),
                        (N'grooming',N'time_missing',15,60,120,180,1),
                        (N'grooming',N'customer_time',0,120,720,1440,1),
                        (N'grooming',N'payment',0,10,25,35,1),
                        (N'grooming',N'provider_ready',0,10,20,30,1),
                        (N'grooming',N'provider_start',10,20,40,50,1),
                        (N'grooming',N'provider_complete',15,60,240,300,1),
                        (N'grooming',N'customer_complete',0,1440,2880,3000,1),
                        (N'grooming',N'provider_decline',0,3,8,12,1),
                        (N'grooming',N'customer_no_show',0,5,15,25,1),
                        (N'grooming',N'cancel_review',0,60,180,240,1),
                        (N'grooming',N'refund',0,720,1440,1800,1),
                        (N'grooming',N'dispute',0,15,30,45,1),
                        (N'grooming',N'boarding_handover',0,30,90,120,1),
                        (N'taxi',N'provider_accept',0,2,5,8,1),
                        (N'taxi',N'time_missing',0,3,7,10,1),
                        (N'taxi',N'customer_time',0,120,720,1440,1),
                        (N'taxi',N'payment',0,10,25,35,1),
                        (N'taxi',N'provider_ready',0,2,5,8,1),
                        (N'taxi',N'provider_start',2,4,8,12,1),
                        (N'taxi',N'provider_complete',3,7,15,20,1),
                        (N'taxi',N'customer_complete',0,1440,2880,3000,1),
                        (N'taxi',N'provider_decline',0,3,8,12,1),
                        (N'taxi',N'customer_no_show',0,2,5,8,1),
                        (N'taxi',N'cancel_review',0,60,180,240,1),
                        (N'taxi',N'refund',0,720,1440,1800,1),
                        (N'taxi',N'dispute',0,15,30,45,1),
                        (N'taxi',N'boarding_handover',0,30,90,120,1),
                        (N'vet',N'provider_accept',0,10,30,45,1),
                        (N'vet',N'time_missing',15,60,120,180,1),
                        (N'vet',N'customer_time',0,120,720,1440,1),
                        (N'vet',N'payment',0,10,25,35,1),
                        (N'vet',N'provider_ready',0,10,20,30,1),
                        (N'vet',N'provider_start',10,20,40,50,1),
                        (N'vet',N'provider_complete',15,60,240,300,1),
                        (N'vet',N'customer_complete',0,1440,2880,3000,1),
                        (N'vet',N'provider_decline',0,3,8,12,1),
                        (N'vet',N'customer_no_show',0,5,15,25,1),
                        (N'vet',N'cancel_review',0,60,180,240,1),
                        (N'vet',N'refund',0,720,1440,1800,1),
                        (N'vet',N'dispute',0,15,30,45,1),
                        (N'vet',N'boarding_handover',0,30,90,120,1),
                        (N'training',N'provider_accept',0,30,120,180,1),
                        (N'training',N'time_missing',30,120,240,300,1),
                        (N'training',N'customer_time',0,120,720,1440,1),
                        (N'training',N'payment',0,10,25,35,1),
                        (N'training',N'provider_ready',0,10,20,30,1),
                        (N'training',N'provider_start',10,20,40,50,1),
                        (N'training',N'provider_complete',60,240,1440,1500,1),
                        (N'training',N'customer_complete',0,1440,2880,3000,1),
                        (N'training',N'provider_decline',0,3,8,12,1),
                        (N'training',N'customer_no_show',0,5,15,25,1),
                        (N'training',N'cancel_review',0,60,180,240,1),
                        (N'training',N'refund',0,720,1440,1800,1),
                        (N'training',N'dispute',0,15,30,45,1),
                        (N'training',N'boarding_handover',0,30,90,120,1),
                        (N'boarding',N'provider_accept',0,20,90,120,1),
                        (N'boarding',N'time_missing',15,60,120,180,1),
                        (N'boarding',N'customer_time',0,120,720,1440,1),
                        (N'boarding',N'payment',0,10,25,35,1),
                        (N'boarding',N'provider_ready',0,10,20,30,1),
                        (N'boarding',N'provider_start',10,20,40,50,1),
                        (N'boarding',N'provider_complete',15,60,240,300,1),
                        (N'boarding',N'customer_complete',0,1440,2880,3000,1),
                        (N'boarding',N'provider_decline',0,3,8,12,1),
                        (N'boarding',N'customer_no_show',0,5,15,25,1),
                        (N'boarding',N'cancel_review',0,60,180,240,1),
                        (N'boarding',N'refund',0,720,1440,1800,1),
                        (N'boarding',N'dispute',0,15,30,45,1),
                        (N'boarding',N'boarding_handover',0,30,90,120,1),
                        (N'walk',N'provider_accept',0,5,15,25,1),
                        (N'walk',N'time_missing',15,60,120,180,1),
                        (N'walk',N'customer_time',0,120,720,1440,1),
                        (N'walk',N'payment',0,10,25,35,1),
                        (N'walk',N'provider_ready',0,10,20,30,1),
                        (N'walk',N'provider_start',10,20,40,50,1),
                        (N'walk',N'provider_complete',15,60,240,300,1),
                        (N'walk',N'customer_complete',0,1440,2880,3000,1),
                        (N'walk',N'provider_decline',0,3,8,12,1),
                        (N'walk',N'customer_no_show',0,5,15,25,1),
                        (N'walk',N'cancel_review',0,60,180,240,1),
                        (N'walk',N'refund',0,720,1440,1800,1),
                        (N'walk',N'dispute',0,15,30,45,1),
                        (N'walk',N'boarding_handover',0,30,90,120,1),
                        (N'homevet',N'provider_accept',0,5,15,25,1),
                        (N'homevet',N'time_missing',15,60,120,180,1),
                        (N'homevet',N'customer_time',0,120,720,1440,1),
                        (N'homevet',N'payment',0,10,25,35,1),
                        (N'homevet',N'provider_ready',0,10,20,30,1),
                        (N'homevet',N'provider_start',10,20,40,50,1),
                        (N'homevet',N'provider_complete',15,60,240,300,1),
                        (N'homevet',N'customer_complete',0,1440,2880,3000,1),
                        (N'homevet',N'provider_decline',0,3,8,12,1),
                        (N'homevet',N'customer_no_show',0,5,15,25,1),
                        (N'homevet',N'cancel_review',0,60,180,240,1),
                        (N'homevet',N'refund',0,720,1440,1800,1),
                        (N'homevet',N'dispute',0,15,30,45,1),
                        (N'homevet',N'boarding_handover',0,30,90,120,1);
                    INSERT dbo.ReservationAutomationRules (Service,Scenario,InitialMinutes,ReminderMinutes,AdminMinutes,BackupMinutes,Enabled)
                    SELECT r.* FROM @rules r WHERE NOT EXISTS
                        (SELECT 1 FROM dbo.ReservationAutomationRules existing WHERE existing.Service=r.Service AND existing.Scenario=r.Scenario);
                    IF (SELECT COUNT(*) FROM @rules) <> 98 OR EXISTS
                        (SELECT 1 FROM @rules r WHERE NOT EXISTS
                            (SELECT 1 FROM dbo.ReservationAutomationRules existing WHERE existing.Service=r.Service AND existing.Scenario=r.Scenario))
                        THROW 51000, 'Reservation automation rule coverage validation failed.', 1;
                    IF (SELECT COUNT(*) FROM dbo.ReservationAutomationSettings) <> 1
                        THROW 51000, 'Reservation automation settings must have exactly one row.', 1;
                    COMMIT TRANSACTION;
                END TRY
                BEGIN CATCH
                    IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
                    THROW;
                END CATCH;
                """, suppressTransaction: true);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Operational evidence must never be removed by an automatic rollback.
            throw new System.NotSupportedException("Reservation automation rollback requires an explicit data retention decision.");
        }
    }
}
