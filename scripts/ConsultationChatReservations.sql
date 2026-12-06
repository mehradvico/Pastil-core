-- SQL equivalent of 20261205120000_ConsultationChatReservations.Up.
-- Applies only this migration; no build, unrelated migrations or deployment.
SET NOCOUNT ON;
SET XACT_ABORT ON;
SET LOCK_TIMEOUT 15000;

IF DB_NAME() <> N'pastil_db'
    THROW 51000, 'Unexpected database; chat reservation migration was not applied.', 1;
IF OBJECT_ID(N'dbo.ConsultationPurchases', N'U') IS NULL OR OBJECT_ID(N'dbo.__EFMigrationsHistory', N'U') IS NULL
    THROW 51000, 'Consultation migration baseline is missing.', 1;

DECLARE @AlreadyApplied bit = 0;
BEGIN TRY
    BEGIN TRANSACTION;
    DECLARE @LockResult int;
    EXEC @LockResult = sys.sp_getapplock
        @Resource = N'PastilConsultationChatReservationsMigration',
        @LockMode = N'Exclusive', @LockOwner = N'Transaction', @LockTimeout = 15000;
    IF @LockResult < 0 THROW 51000, 'Chat reservation migration lock is unavailable.', 1;

    IF EXISTS (SELECT 1 FROM dbo.__EFMigrationsHistory WHERE MigrationId = N'20261205120000_ConsultationChatReservations')
        SET @AlreadyApplied = 1;

    IF @AlreadyApplied = 0
    BEGIN
        IF COL_LENGTH(N'dbo.ConsultationPurchases', N'IsChatReservation') IS NOT NULL
            OR COL_LENGTH(N'dbo.ConsultationPurchases', N'ChatReservationRevision') IS NOT NULL
            OR OBJECT_ID(N'dbo.ConsultationChatTransfers', N'U') IS NOT NULL
            THROW 51000, 'Partial chat reservation schema exists without migration history; no changes applied.', 1;

        ALTER TABLE dbo.ConsultationPurchases ADD IsChatReservation bit NOT NULL DEFAULT CAST(0 AS bit);
        ALTER TABLE dbo.ConsultationPurchases ADD ChatReservationRevision int NOT NULL DEFAULT 0;

        CREATE TABLE dbo.ConsultationChatTransfers (
            Id bigint IDENTITY(1,1) NOT NULL,
            ConsultationPurchaseId bigint NOT NULL,
            Revision int NOT NULL,
            SourcePackageId bigint NOT NULL,
            TargetPackageId bigint NOT NULL,
            SourceAgentUserId bigint NULL,
            TargetAgentUserId bigint NULL,
            AdminUserId bigint NOT NULL,
            Reason nvarchar(1000) NOT NULL,
            CreateDate datetime2 NOT NULL,
            PreviousDeadline datetime2 NULL,
            StartDeadline datetime2 NOT NULL,
            CONSTRAINT PK_ConsultationChatTransfers PRIMARY KEY (Id),
            CONSTRAINT FK_ConsultationChatTransfers_ConsultationPurchases_ConsultationPurchaseId
                FOREIGN KEY (ConsultationPurchaseId) REFERENCES dbo.ConsultationPurchases (Id) ON DELETE NO ACTION
        );
        CREATE UNIQUE INDEX IX_ConsultationChatTransfers_ConsultationPurchaseId_Revision
            ON dbo.ConsultationChatTransfers (ConsultationPurchaseId, Revision);

        -- Begin exact notification seed from the EF migration.
        IF NOT EXISTS (SELECT 1 FROM dbo.NoticeTypes WHERE Label=N'Consultation.ChatResponseOverdue')
            INSERT dbo.NoticeTypes(Label,Title,Name,NavigationTemplate,Importance,IsActive)
            VALUES(N'Consultation.ChatResponseOverdue',N'رزرو چت {purchaseCode} نیاز به رسیدگی دارد',
                N'مرکز {venueName} تا مهلت {deadline} اولین پیام را ارسال نکرده است. این رزرو آنلاین را جابه‌جا یا با بازپرداخت لغو کنید.',
                N'/admin/consultationpurchase/detail-{referenceId}',2,1);
        ELSE UPDATE dbo.NoticeTypes SET IsActive=1 WHERE Label=N'Consultation.ChatResponseOverdue';

        IF NOT EXISTS (SELECT 1 FROM dbo.PushTypes WHERE Label=N'PushConsultationChatReservedAgent')
            INSERT dbo.PushTypes(Name,Label) VALUES(N'رزرو چت: اعلان به مرکز',N'PushConsultationChatReservedAgent');
        IF NOT EXISTS (SELECT 1 FROM dbo.PushTypes WHERE Label=N'PushConsultationChatReservedUser')
            INSERT dbo.PushTypes(Name,Label) VALUES(N'رزرو چت: اعلان به مشتری',N'PushConsultationChatReservedUser');
        INSERT dbo.PushPatterns(PushTypeId,Title,Body,Url,Tag,IsActive)
            SELECT t.Id,N'{3}',N'{4} چت رزرو کرده است. تا {2} اولین پیام را ارسال کنید؛ بعد از مهلت، رزرو برای رسیدگی ادمین متوقف می‌شود.',
                N'/consultations/manage',N'consultation-chat-agent-{0}',1
            FROM dbo.PushTypes t WHERE t.Label=N'PushConsultationChatReservedAgent'
                AND NOT EXISTS (SELECT 1 FROM dbo.PushPatterns p WHERE p.PushTypeId=t.Id);
        INSERT dbo.PushPatterns(PushTypeId,Title,Body,Url,Tag,IsActive)
            SELECT t.Id,N'{3}',N'رزرو چت شما نزد {4} ثبت شد. مرکز تا {2} فرصت دارد اولین پیام را بفرستد. در صورت تأخیر، پشتیبانی برای جابه‌جایی یا لغو رسیدگی می‌کند.',
                N'/consultations/{1}',N'consultation-chat-user-{0}',1
            FROM dbo.PushTypes t WHERE t.Label=N'PushConsultationChatReservedUser'
                AND NOT EXISTS (SELECT 1 FROM dbo.PushPatterns p WHERE p.PushTypeId=t.Id);
        INSERT dbo.PushSettings(PushPatternId,IsEnabled)
            SELECT p.Id,1 FROM dbo.PushPatterns p JOIN dbo.PushTypes t ON t.Id=p.PushTypeId
            WHERE t.Label IN (N'PushConsultationChatReservedAgent',N'PushConsultationChatReservedUser')
                AND NOT EXISTS (SELECT 1 FROM dbo.PushSettings s WHERE s.PushPatternId=p.Id);
        -- End exact notification seed.
    END;

    IF (SELECT COUNT(*) FROM sys.columns WHERE object_id=OBJECT_ID(N'dbo.ConsultationPurchases') AND is_nullable=0 AND (
        (name=N'IsChatReservation' AND TYPE_NAME(user_type_id)=N'bit' AND default_object_id<>0) OR
        (name=N'ChatReservationRevision' AND TYPE_NAME(user_type_id)=N'int' AND default_object_id<>0))) <> 2
        THROW 51000, 'Chat reservation column verification failed.', 1;
    IF (SELECT COUNT(*) FROM sys.columns WHERE object_id=OBJECT_ID(N'dbo.ConsultationChatTransfers')) <> 12
        THROW 51000, 'Chat transfer column verification failed.', 1;
    IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id=OBJECT_ID(N'dbo.ConsultationChatTransfers')
        AND name=N'IX_ConsultationChatTransfers_ConsultationPurchaseId_Revision' AND is_unique=1 AND is_disabled=0)
        THROW 51000, 'Chat transfer unique index verification failed.', 1;
    IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE parent_object_id=OBJECT_ID(N'dbo.ConsultationChatTransfers')
        AND name=N'FK_ConsultationChatTransfers_ConsultationPurchases_ConsultationPurchaseId'
        AND is_disabled=0 AND is_not_trusted=0 AND delete_referential_action=0)
        THROW 51000, 'Chat transfer foreign key verification failed.', 1;
    IF (SELECT COUNT(*) FROM dbo.NoticeTypes WHERE Label=N'Consultation.ChatResponseOverdue' AND Importance=2 AND IsActive=1) <> 1
        THROW 51000, 'Overdue chat admin notice verification failed.', 1;
    IF (SELECT COUNT(*) FROM dbo.PushTypes t JOIN dbo.PushPatterns p ON p.PushTypeId=t.Id
        JOIN dbo.PushSettings s ON s.PushPatternId=p.Id
        WHERE t.Label IN(N'PushConsultationChatReservedAgent',N'PushConsultationChatReservedUser') AND p.IsActive=1 AND s.IsEnabled=1
        AND p.Tag IN(N'consultation-chat-agent-{0}',N'consultation-chat-user-{0}')) <> 2
        THROW 51000, 'Chat reservation push configuration verification failed.', 1;

    IF @AlreadyApplied = 0
        INSERT dbo.__EFMigrationsHistory(MigrationId,ProductVersion)
            VALUES(N'20261205120000_ConsultationChatReservations',N'9.0.0');
    COMMIT TRANSACTION;

    SELECT CASE WHEN @AlreadyApplied=1 THEN N'AlreadyAppliedAndVerified' ELSE N'AppliedAndVerified' END AS status,
        DB_NAME() AS databaseName, N'20261205120000_ConsultationChatReservations' AS migration,
        SYSUTCDATETIME() AS committedAtUtc;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
