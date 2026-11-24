-- Release-only migration payload. Never execute while the old release can write.
-- EF executes every GO-delimited batch in ONE transaction. For sqlcmd, the caller
-- must begin a transaction first and commit only after every batch succeeds (-b).
SET XACT_ABORT ON;
IF @@TRANCOUNT = 0 THROW 51000, 'Retirement requires a transaction.', 1;
IF ISNULL(TRY_CONVERT(int, SESSION_CONTEXT(N'Pastil.LegacyCompanionRetirementReady')),0) <> 1
    THROW 51000, 'Stop all old writers, take a verified backup, then explicitly enable the retirement session context.', 1;
DECLARE @lockResult int;
EXEC @lockResult = sys.sp_getapplock @Resource=N'Pastil.RetireLegacyCompanion', @LockMode='Exclusive', @LockOwner='Transaction', @LockTimeout=0;
IF @lockResult < 0 THROW 51000, 'Another retirement operation is running.', 1;
IF OBJECT_ID(N'dbo.Companions') IS NULL THROW 51000, 'Expected source schema is absent; do not reapply retirement manually.', 1;
IF SCHEMA_ID(N'LegacyCompanionArchive') IS NOT NULL THROW 51000, 'Archive schema already exists. Investigate rather than overwrite retained data.', 1;
EXEC(N'CREATE SCHEMA LegacyCompanionArchive AUTHORIZATION dbo');
CREATE TABLE LegacyCompanionArchive.Manifest
(
    SourceTable sysname NOT NULL PRIMARY KEY,
    SourceSchema sysname NOT NULL DEFAULT N'dbo',
    SourceRows bigint NOT NULL,
    ArchivedRows bigint NOT NULL,
    CapturedAtUtc datetime2 NOT NULL DEFAULT SYSUTCDATETIME(),
    ColumnsJson nvarchar(max) NOT NULL,
    ForeignKeysJson nvarchar(max) NOT NULL,
    IndexesJson nvarchar(max) NOT NULL,
    ChecksJson nvarchar(max) NOT NULL
);
CREATE TABLE LegacyCompanionArchive.Resolution
(
    Id bigint IDENTITY PRIMARY KEY,
    SourceTable sysname NOT NULL,
    SourceId bigint NOT NULL,
    DestinationTable sysname NULL,
    DestinationId bigint NULL,
    Decision nvarchar(500) NOT NULL
);
CREATE TABLE LegacyCompanionArchive.ModuleDefinitions
(
    ObjectId int NOT NULL PRIMARY KEY,
    SourceSchema sysname NOT NULL,
    SourceName sysname NOT NULL,
    ObjectType char(2) NOT NULL,
    ParentSchema sysname NULL,
    ParentObject sysname NULL,
    Definition nvarchar(max) NOT NULL,
    UsesAnsiNulls bit NOT NULL,
    UsesQuotedIdentifier bit NOT NULL,
    IsSchemaBound bit NOT NULL,
    ExecuteAsPrincipalId int NULL,
    IsDisabled bit NULL,
    IsInsteadOfTrigger bit NULL,
    OutputColumnsJson nvarchar(max) NOT NULL,
    Disposition varchar(20) NOT NULL
);
CREATE TABLE #Retired (TableName sysname NOT NULL PRIMARY KEY);
INSERT #Retired VALUES
('CodeCompanionAssistance'),('CompanionAssistancePackageCompanionReserve'),
('CompanionAssistancePackageOnlines'),('CompanionAssistancePackageOnlineSelections'),
('CompanionAssistancePackagePictures'),('CompanionAssistancePackages'),('CompanionAssistancePackageTypes'),
('CompanionAssistanceReports'),('CompanionAssistances'),('CompanionAssistanceTimes'),('CompanionAssistanceUsers'),
('CompanionComments'),('CompanionInsurancePackages'),('CompanionInsurancePackageSales'),('CompanionPets'),
('CompanionReports'),('CompanionReserveBatches'),('CompanionReserveCommentRates'),('CompanionReserveComments'),
('CompanionReserveMessageAttachments'),('CompanionReserveMessageReactions'),('CompanionReserveMessages'),
('CompanionReservePackageItems'),('CompanionReserveReschedules'),('CompanionReserves'),('CompanionReserveUserPet'),
('Companions'),('CompanionTimes'),('CompanionTypes'),('CompanionUserExpertises'),('CompanionUsers'),('CompanionZones');
IF EXISTS (SELECT 1 FROM sys.tables t JOIN sys.schemas s ON s.schema_id=t.schema_id
    WHERE s.name='dbo' AND t.name LIKE '%Companion%' AND t.name <> 'SettlementCompanions'
    AND NOT EXISTS (SELECT 1 FROM #Retired r WHERE r.TableName=t.name))
    THROW 51000, 'An unreviewed legacy table exists. Extend the archive/transfer inventory before retirement.', 1;
IF EXISTS (SELECT 1 FROM #Retired r WHERE OBJECT_ID(N'dbo.'+QUOTENAME(r.TableName)) IS NULL)
    THROW 51000, 'An expected legacy source table is missing.', 1;

CREATE TABLE #RemovedColumns (TableName sysname NOT NULL, ColumnName sysname NOT NULL, PRIMARY KEY(TableName,ColumnName));
INSERT #RemovedColumns VALUES
('ConsultationAvailabilities','CompanionId'),('Trips','CompanionReserveId'),('Coaches','LegacyCompanionId'),
('Users','ReferredByCompanionId'),('Wallets','CompanionReserveId'),('Wallets','CompanionInsurancePackageSaleId'),
('Clinics','LegacyCompanionId'),('OnlinePrescriptions','CompanionReserveId'),('Pansions','CompanionId'),
('Schools','CompanionId'),('Groomers','LegacyCompanionId'),('Settlements','CompanionId'),
('ConsultationPackages','CompanionId'),('ConsultationPurchases','CompanionId'),('ReservationTimeChanges','CompanionHistoryId'),
('Payments','CompanionReserveId'),('Payments','CompanionInsurancePackageSaleId'),('StoryItems','CompanionId'),
('SettlementCompanions','CompanionReserveId');
IF EXISTS (SELECT 1 FROM sys.columns c JOIN sys.tables t ON t.object_id=c.object_id JOIN sys.schemas s ON s.schema_id=t.schema_id
    WHERE s.name='dbo' AND c.name LIKE '%Companion%' AND c.name <> 'CompanionShare'
    AND NOT EXISTS (SELECT 1 FROM #Retired r WHERE r.TableName=t.name)
    AND NOT EXISTS (SELECT 1 FROM #RemovedColumns d WHERE d.TableName=t.name AND d.ColumnName=c.name))
    THROW 51000, 'An unreviewed legacy ownership column exists.', 1;

-- Reviewed SQL modules are guarded by their exact UTF-16 definition hash.
-- A changed implementation is reviewed again rather than guessed from its name.
CREATE TABLE #ReviewedModules(SourceSchema sysname NOT NULL,SourceName sysname NOT NULL,ObjectType char(2) NOT NULL,DefinitionHash binary(32) NOT NULL,Disposition varchar(20) NOT NULL,OldExpression nvarchar(200) NULL,NewExpression nvarchar(200) NULL,PRIMARY KEY(SourceSchema,SourceName));
INSERT #ReviewedModules VALUES
('dbo','UpdateCompanionCommentsRate','P',0x6ab1ce66b1ad640a17b7130e2b5f665a19d286eb7e26ef1f69934540015f4293,'Retire',NULL,NULL),
('dbo','UpdateCompanionReserveCommentRate','P',0xd70aaafc5bd1ca40383ddc10b1f01ebf281d1267b38817952bd7aa42168f98ee,'Retire',NULL,NULL),
('tarantula','Reserves','V',0x312d7621af854ab4ea80e3da8d84b4d53e19be41805f88e9ab12d28fa4430f6f,'PatchView',N'r.CompanionShare',N'r.ProviderShare'),
('tarantula','Users','V',0xc84a9e19087ed1aa1a083e16164b71c8dffc444663debd3fd1f1dd67345a7136,'PatchView',N'u.ReferredByCompanionId',N'u.ReferredByClinicId'),
('tarantula','Payments','V',0x4a44aec757184040960c639a1afd79314cf7e22f4453b93af58067a5b9600a88,'PatchView',N'p.CompanionReserveId IS NOT NULL',N'1 = 0');
IF EXISTS(SELECT 1 FROM #ReviewedModules r JOIN sys.schemas s ON s.name=r.SourceSchema JOIN sys.objects o ON o.schema_id=s.schema_id AND o.name=r.SourceName LEFT JOIN sys.sql_modules m ON m.object_id=o.object_id
 -- sys.objects.type uses SQL Server's catalog collation, which can differ even
 -- when tempdb and the application database have the same default collation.
 WHERE o.type COLLATE DATABASE_DEFAULT<>r.ObjectType COLLATE DATABASE_DEFAULT
 OR m.definition IS NULL OR HASHBYTES('SHA2_256',CONVERT(varbinary(max),m.definition))<>r.DefinitionHash)
    THROW 51000,'A reviewed SQL module definition changed; review and archive its exact behavior before retirement.',1;
CREATE TABLE #RetiringModules(ObjectId int NOT NULL PRIMARY KEY);
INSERT #RetiringModules SELECT o.object_id FROM #ReviewedModules r JOIN sys.schemas s ON s.name=r.SourceSchema JOIN sys.objects o ON o.schema_id=s.schema_id AND o.name=r.SourceName WHERE r.Disposition='Retire';
INSERT #RetiringModules SELECT tr.object_id FROM sys.triggers tr JOIN sys.tables t ON t.object_id=tr.parent_id JOIN #Retired r ON r.TableName=t.name WHERE SCHEMA_NAME(t.schema_id)='dbo';
IF EXISTS(SELECT 1 FROM #RetiringModules r LEFT JOIN sys.sql_modules m ON m.object_id=r.ObjectId WHERE m.definition IS NULL)
    THROW 51000,'An encrypted/CLR retired module cannot be archived as SQL DDL; explicit recovery review is required.',1;
CREATE TABLE #ModuleHazardIdentifiers(Name sysname NOT NULL PRIMARY KEY);
INSERT #ModuleHazardIdentifiers SELECT TableName FROM #Retired;
INSERT #ModuleHazardIdentifiers SELECT DISTINCT ColumnName FROM #RemovedColumns WHERE ColumnName NOT IN(SELECT Name FROM #ModuleHazardIdentifiers);
INSERT #ModuleHazardIdentifiers VALUES('CompanionShare'),('SettlementCompanions');
IF EXISTS(SELECT 1 FROM sys.sql_modules m JOIN sys.objects o ON o.object_id=m.object_id
 WHERE o.is_ms_shipped=0 AND NOT EXISTS(SELECT 1 FROM #RetiringModules r WHERE r.ObjectId=m.object_id)
 AND NOT EXISTS(SELECT 1 FROM #ReviewedModules r WHERE r.SourceSchema=OBJECT_SCHEMA_NAME(m.object_id) AND r.SourceName=o.name AND r.Disposition='PatchView')
 AND (m.definition IS NULL
 OR EXISTS(SELECT 1 FROM sys.sql_expression_dependencies d JOIN #Retired r ON r.TableName=d.referenced_entity_name WHERE d.referencing_id=m.object_id AND ISNULL(d.referenced_schema_name,'dbo')='dbo')
 OR EXISTS(SELECT 1 FROM sys.sql_expression_dependencies d JOIN sys.columns c ON c.object_id=d.referenced_id AND c.column_id=d.referenced_minor_id JOIN #RemovedColumns r ON r.TableName=OBJECT_NAME(c.object_id) AND r.ColumnName=c.name WHERE d.referencing_id=m.object_id)
 OR EXISTS(SELECT 1 FROM #ModuleHazardIdentifiers h WHERE PATINDEX(N'%[^A-Za-z0-9_]'+h.Name+N'[^A-Za-z0-9_]%',N' '+m.definition+N' ' COLLATE Latin1_General_100_CI_AS)>0)))
    THROW 51000,'An unreviewed surviving SQL module depends on retired tables/columns; convert it before DROP.',1;
INSERT LegacyCompanionArchive.ModuleDefinitions(ObjectId,SourceSchema,SourceName,ObjectType,ParentSchema,ParentObject,Definition,UsesAnsiNulls,UsesQuotedIdentifier,IsSchemaBound,ExecuteAsPrincipalId,IsDisabled,IsInsteadOfTrigger,OutputColumnsJson,Disposition)
SELECT o.object_id,OBJECT_SCHEMA_NAME(o.object_id),o.name,o.type,OBJECT_SCHEMA_NAME(tr.parent_id),OBJECT_NAME(tr.parent_id),m.definition,m.uses_ansi_nulls,m.uses_quoted_identifier,m.is_schema_bound,m.execute_as_principal_id,tr.is_disabled,tr.is_instead_of_trigger,
 COALESCE((SELECT c.column_id,c.name,c.system_type_id,c.max_length,c.precision,c.scale,c.is_nullable FROM sys.columns c WHERE c.object_id=o.object_id ORDER BY c.column_id FOR JSON PATH),N'[]'),
 CASE WHEN EXISTS(SELECT 1 FROM #RetiringModules r WHERE r.ObjectId=o.object_id) THEN 'Retire' ELSE 'PatchView' END
FROM sys.objects o JOIN sys.sql_modules m ON m.object_id=o.object_id LEFT JOIN sys.triggers tr ON tr.object_id=o.object_id
WHERE EXISTS(SELECT 1 FROM #RetiringModules r WHERE r.ObjectId=o.object_id) OR EXISTS(SELECT 1 FROM #ReviewedModules r WHERE r.SourceSchema=OBJECT_SCHEMA_NAME(o.object_id) AND r.SourceName=o.name);
SELECT p.*,USER_NAME(p.grantee_principal_id) GranteeName,USER_NAME(p.grantor_principal_id) GrantorName
INTO LegacyCompanionArchive.ModulePermissions FROM sys.database_permissions p WHERE p.class=1 AND p.major_id IN(SELECT ObjectId FROM LegacyCompanionArchive.ModuleDefinitions);
SELECT e.* INTO LegacyCompanionArchive.ModuleExtendedProperties FROM sys.extended_properties e WHERE e.class=1 AND e.major_id IN(SELECT ObjectId FROM LegacyCompanionArchive.ModuleDefinitions);
INSERT LegacyCompanionArchive.Resolution(SourceTable,SourceId,DestinationTable,DestinationId,Decision)
SELECT 'SqlModules',ObjectId,'ModuleDefinitions',ObjectId,CONCAT('Exact SQL DDL/options/permissions archived: ',SourceSchema,'.',SourceName,'; disposition ',Disposition) FROM LegacyCompanionArchive.ModuleDefinitions;

-- Full typed copies retain geography, binary values, NULLs and every inactive or
-- deleted record. SELECT INTO does not serialize business data to JSON.
CREATE TABLE #ArchiveTables (TableName sysname NOT NULL PRIMARY KEY);
INSERT #ArchiveTables SELECT TableName FROM #Retired;
INSERT #ArchiveTables SELECT DISTINCT TableName FROM #RemovedColumns WHERE TableName NOT IN (SELECT TableName FROM #ArchiveTables);
INSERT #ArchiveTables SELECT n FROM (VALUES ('ClinicUsers'),('CoachUsers'),('GroomerUsers'),
('ClinicUserExpertises'),('CoachUserExpertises'),('GroomerUserExpertises'),('PansionReserves'),('PansionPets'),('PansionPictures'),('SchoolReserves'),
('MessageTypes'),('PushTypes'),('Roles'),('Comments'),('CommentLikes'),('Providers'),('Codes'),('CodeGroups'),
('PushPatterns'),('PushNotifications'),('PushSettings'),('NoticeTypes'),('Notices'),('ReserveInvoices'),('ReservePackageAdjustments'),('ReservationRefundRequests'),('ReserveExtraPackages'),('ReserveExtraPackageItems'),
('ClubRewardTemplates'),('ClubRewardTargets'),('ClubRewardOffers'),('ClubRewardRedemptions'),('ClubPointRules'),
('ClubPointTransactions'),('ClubOrderPointSnapshots'),('ClubCoupons'),('ClubPromotionalWalletCredits'),
('ClubPromotionalCreditUsages'),('ClubFreeDeliveryBenefits'),('ClubRewardCostTransactions'),('ContactUsGroups')) v(n) WHERE n NOT IN (SELECT TableName FROM #ArchiveTables);
CREATE TABLE #ArchiveSources(SourceSchema sysname NOT NULL,TableName sysname NOT NULL PRIMARY KEY);
INSERT #ArchiveSources SELECT 'dbo',TableName FROM #ArchiveTables;
IF OBJECT_ID(N'HangFire.Job') IS NOT NULL
    INSERT #ArchiveSources VALUES('HangFire','Job'),('HangFire','State'),('HangFire','JobParameter'),('HangFire','Hash'),('HangFire','Set');
DECLARE @sourceSchema sysname,@table sysname,@sql nvarchar(max),@sourceRows bigint,@archiveRows bigint,@objectId int;
DECLARE archive_cursor CURSOR LOCAL FAST_FORWARD FOR SELECT SourceSchema,TableName FROM #ArchiveSources ORDER BY SourceSchema,TableName;
OPEN archive_cursor;
FETCH NEXT FROM archive_cursor INTO @sourceSchema,@table;
WHILE @@FETCH_STATUS=0
BEGIN
    SET @objectId=OBJECT_ID(QUOTENAME(@sourceSchema)+N'.'+QUOTENAME(@table));
    IF @objectId IS NULL THROW 51000, 'An expected transfer/archive source table is absent.', 1;
    -- Parallel workers can deadlock against each other while acquiring TABLOCKX
    -- for SELECT INTO. Keep archival statements serial within the release transaction.
    SET @sql=N'SELECT * INTO LegacyCompanionArchive.'+QUOTENAME(@table)+N' FROM '+QUOTENAME(@sourceSchema)+N'.'+QUOTENAME(@table)+N' WITH(TABLOCKX,HOLDLOCK) OPTION (MAXDOP 1); SELECT @a=COUNT_BIG(*) FROM '+QUOTENAME(@sourceSchema)+N'.'+QUOTENAME(@table)+N' OPTION (MAXDOP 1); SELECT @b=COUNT_BIG(*) FROM LegacyCompanionArchive.'+QUOTENAME(@table)+N' OPTION (MAXDOP 1);';
    EXEC sys.sp_executesql @sql,N'@a bigint OUTPUT,@b bigint OUTPUT',@sourceRows OUTPUT,@archiveRows OUTPUT;
    IF @sourceRows<>@archiveRows THROW 51000, 'Archive row reconciliation failed.', 1;
    INSERT LegacyCompanionArchive.Manifest(SourceTable,SourceSchema,SourceRows,ArchivedRows,ColumnsJson,ForeignKeysJson,IndexesJson,ChecksJson)
    SELECT @table,@sourceSchema,@sourceRows,@archiveRows,
        COALESCE((SELECT c.column_id,c.name,TYPE_NAME(c.user_type_id) DataType,c.max_length,c.precision,c.scale,c.collation_name,c.is_nullable,c.is_identity,c.is_computed,IDENT_SEED(QUOTENAME(@sourceSchema)+'.'+QUOTENAME(@table)) IdentitySeed,IDENT_INCR(QUOTENAME(@sourceSchema)+'.'+QUOTENAME(@table)) IdentityIncrement,IDENT_CURRENT(QUOTENAME(@sourceSchema)+'.'+QUOTENAME(@table)) IdentityCurrent,dc.definition DefaultDefinition,cc.definition ComputedDefinition
         FROM sys.columns c LEFT JOIN sys.default_constraints dc ON dc.object_id=c.default_object_id LEFT JOIN sys.computed_columns cc ON cc.object_id=c.object_id AND cc.column_id=c.column_id WHERE c.object_id=@objectId ORDER BY c.column_id FOR JSON PATH),N'[]'),
        COALESCE((SELECT fk.name,OBJECT_SCHEMA_NAME(fk.referenced_object_id) ReferencedSchema,OBJECT_NAME(fk.referenced_object_id) ReferencedTable,pc.name ParentColumn,rc.name ReferencedColumn,fk.delete_referential_action_desc DeleteAction,fk.update_referential_action_desc UpdateAction
         FROM sys.foreign_keys fk JOIN sys.foreign_key_columns fkc ON fkc.constraint_object_id=fk.object_id JOIN sys.columns pc ON pc.object_id=fkc.parent_object_id AND pc.column_id=fkc.parent_column_id JOIN sys.columns rc ON rc.object_id=fkc.referenced_object_id AND rc.column_id=fkc.referenced_column_id WHERE fk.parent_object_id=@objectId FOR JSON PATH),N'[]'),
        COALESCE((SELECT i.name,i.is_unique,i.is_primary_key,i.type_desc,i.filter_definition,ic.key_ordinal,ic.is_descending_key,ic.is_included_column,c.name ColumnName
         FROM sys.indexes i JOIN sys.index_columns ic ON ic.object_id=i.object_id AND ic.index_id=i.index_id JOIN sys.columns c ON c.object_id=ic.object_id AND c.column_id=ic.column_id WHERE i.object_id=@objectId FOR JSON PATH),N'[]'),
        COALESCE((SELECT name,definition FROM sys.check_constraints WHERE parent_object_id=@objectId FOR JSON PATH),N'[]');
    FETCH NEXT FROM archive_cursor INTO @sourceSchema,@table;
END;
CLOSE archive_cursor;
DEALLOCATE archive_cursor;

-- Hangfire workers must be stopped. Preserve known neutral debt jobs and all
-- queue/state records; unknown outstanding legacy work requires manual review.
IF OBJECT_ID(N'HangFire.Job') IS NOT NULL
EXEC sys.sp_executesql N'
DECLARE @oldType nvarchar(300)=N''Application.Services.CompanionSrvs.CompanionReserveDebtSrv.ICompanionReserveDebtService, Application'',
        @newType nvarchar(300)=N''Application.Services.ReserveDebtSrv.IReserveDebtService, Application'';
INSERT LegacyCompanionArchive.Resolution(SourceTable,SourceId,DestinationTable,DestinationId,Decision)
SELECT ''HangFire.Job'',Id,''HangFire.Job'',Id,''Known neutral debt job type renamed; method, arguments, queue and state preserved''
FROM HangFire.Job WHERE StateName IN(''Enqueued'',''Processing'',''Scheduled'',''Awaiting'')
 AND COALESCE(JSON_VALUE(InvocationData,''$.t''),JSON_VALUE(InvocationData,''$.Type''))=@oldType
 AND COALESCE(JSON_VALUE(InvocationData,''$.m''),JSON_VALUE(InvocationData,''$.Method'')) IN(''AutoCollectAsync'',''SendDebtRemindersAsync'');
UPDATE HangFire.Job SET InvocationData=REPLACE(InvocationData,@oldType,@newType)
WHERE StateName IN(''Enqueued'',''Processing'',''Scheduled'',''Awaiting'')
 AND COALESCE(JSON_VALUE(InvocationData,''$.t''),JSON_VALUE(InvocationData,''$.Type''))=@oldType
 AND COALESCE(JSON_VALUE(InvocationData,''$.m''),JSON_VALUE(InvocationData,''$.Method'')) IN(''AutoCollectAsync'',''SendDebtRemindersAsync'');
IF EXISTS(SELECT 1 FROM HangFire.Job WHERE StateName IN(''Enqueued'',''Processing'',''Scheduled'',''Awaiting'') AND (InvocationData LIKE ''%Companion%'' OR Arguments LIKE ''%Companion%''))
 THROW 51000,''Outstanding unreviewed legacy Hangfire job; preserve/convert its meaningful work before retirement.'',1;
IF EXISTS(SELECT 1 FROM HangFire.Hash WHERE Field=''Job'' AND Value LIKE ''%Companion%'' AND [Key] NOT IN(''recurring-job:CompanionDebtAutoCollect'',''recurring-job:CompanionDebtReminders''))
 THROW 51000,''An unreviewed serialized legacy recurring job exists.'',1;
INSERT LegacyCompanionArchive.Resolution(SourceTable,SourceId,Decision)
SELECT ''HangFire.Hash'',0,CONCAT(''Archived old recurring identity removed: '',[Key],''; replacement registered by matching new release'')
FROM HangFire.Hash WHERE Field=''Job'' AND [Key] IN(''recurring-job:CompanionDebtAutoCollect'',''recurring-job:CompanionDebtReminders'');
DELETE HangFire.Hash WHERE [Key] IN(''recurring-job:CompanionDebtAutoCollect'',''recurring-job:CompanionDebtReminders'');
DELETE HangFire.[Set] WHERE [Key]=''recurring-jobs'' AND Value IN(''CompanionDebtAutoCollect'',''CompanionDebtReminders'');';

-- Financial/reservation data requires a separately designed conversion if it
-- appears after the audit. Archiving alone must never silently remove a flow.
IF EXISTS(SELECT 1 FROM dbo.CompanionReserves)
 OR EXISTS(SELECT 1 FROM dbo.CompanionInsurancePackageSales)
 OR EXISTS(SELECT 1 FROM dbo.CompanionAssistances WHERE Active=1 AND Deleted=0)
 OR EXISTS(SELECT 1 FROM dbo.Payments WHERE CompanionReserveId IS NOT NULL OR CompanionInsurancePackageSaleId IS NOT NULL)
 OR EXISTS(SELECT 1 FROM dbo.Payments WHERE CallBackTypeLabel IN('CompanionReserve','CompanionReserveBatch','Insurance'))
 OR EXISTS(SELECT 1 FROM dbo.Wallets WHERE CompanionReserveId IS NOT NULL OR CompanionInsurancePackageSaleId IS NOT NULL)
 OR EXISTS(SELECT 1 FROM dbo.Wallets WHERE Name LIKE 'CompanionDebt:%' OR Name LIKE 'CompanionPackageRefund:%')
 OR EXISTS(SELECT 1 FROM dbo.Trips WHERE CompanionReserveId IS NOT NULL)
 OR EXISTS(SELECT 1 FROM dbo.OnlinePrescriptions WHERE CompanionReserveId IS NOT NULL)
 OR EXISTS(SELECT 1 FROM dbo.SettlementCompanions WHERE CompanionReserveId IS NOT NULL)
 OR EXISTS(SELECT 1 FROM dbo.Settlements WHERE Kind=1)
 OR EXISTS(SELECT 1 FROM dbo.ReservationTimeChanges WHERE CompanionHistoryId IS NOT NULL OR LOWER(Kind)='companion')
 OR EXISTS(SELECT 1 FROM dbo.ReserveInvoices WHERE LOWER(Kind)='companion')
 OR EXISTS(SELECT 1 FROM dbo.ReservePackageAdjustments WHERE LOWER(Kind)='companion')
 OR EXISTS(SELECT 1 FROM dbo.ReservationRefundRequests WHERE LOWER(Kind)='companion')
 OR EXISTS(SELECT 1 FROM dbo.ReserveExtraPackages WHERE LOWER(Kind)='companion')
 OR EXISTS(SELECT 1 FROM dbo.ReserveExtraPackageItems WHERE LOWER(Kind)='companion')
    THROW 51000, 'Legacy transactional/referral data appeared after audit; extend its explicit modern conversion first.', 1;

-- Explicit production disposition approved on 2026-11-24: deleted Pansion 1
-- (legacy owner 14) is no longer needed. Preserve its full typed copies and
-- child relationships above, then remove only this reviewed ownerless record.
-- Never infer a provider or relax the ownership rule for surviving venues.
CREATE TABLE #DiscardedPansions(Id bigint NOT NULL PRIMARY KEY);
INSERT #DiscardedPansions
SELECT p.Id FROM dbo.Pansions p JOIN dbo.Companions c ON c.Id=p.CompanionId
WHERE p.Id=1 AND p.Deleted=1 AND p.CompanionId=14 AND p.ProviderId IS NULL AND c.ProviderId IS NULL;
IF EXISTS(SELECT 1 FROM dbo.PansionReserves r JOIN #DiscardedPansions p ON p.Id=r.PansionId)
 OR EXISTS(SELECT 1 FROM dbo.PansionComments r JOIN #DiscardedPansions p ON p.Id=r.PansionId)
 OR EXISTS(SELECT 1 FROM dbo.StoryItems r JOIN #DiscardedPansions p ON p.Id=r.PansionId)
    THROW 51000, 'The reviewed deleted pansion gained reservations, comments or stories; review its disposition again.', 1;
INSERT LegacyCompanionArchive.Resolution(SourceTable,SourceId,Decision)
SELECT 'PansionPets',r.Id,'User-approved deleted Pansion 1: child relationship retained in typed archive only' FROM dbo.PansionPets r JOIN #DiscardedPansions p ON p.Id=r.PansionId
UNION ALL SELECT 'PansionPictures',r.Id,'User-approved deleted Pansion 1: child relationship retained in typed archive only' FROM dbo.PansionPictures r JOIN #DiscardedPansions p ON p.Id=r.PansionId
UNION ALL SELECT 'Pansions',Id,'User-approved deleted Pansion 1: ownerless deleted record retained in typed archive only' FROM #DiscardedPansions;
DELETE r FROM dbo.PansionPets r JOIN #DiscardedPansions p ON p.Id=r.PansionId;
DELETE r FROM dbo.PansionPictures r JOIN #DiscardedPansions p ON p.Id=r.PansionId;
DELETE r FROM dbo.Pansions r JOIN #DiscardedPansions p ON p.Id=r.Id;

CREATE TABLE #VenueMap (CompanionId bigint NOT NULL,Kind varchar(20) NOT NULL,VenueId bigint NOT NULL,ProviderId bigint NULL);
INSERT #VenueMap SELECT LegacyCompanionId,'Clinic',Id,ProviderId FROM dbo.Clinics WITH(TABLOCKX,HOLDLOCK) WHERE LegacyCompanionId IS NOT NULL
UNION ALL SELECT LegacyCompanionId,'Coach',Id,ProviderId FROM dbo.Coaches WITH(TABLOCKX,HOLDLOCK) WHERE LegacyCompanionId IS NOT NULL
UNION ALL SELECT LegacyCompanionId,'Groomer',Id,ProviderId FROM dbo.Groomers WITH(TABLOCKX,HOLDLOCK) WHERE LegacyCompanionId IS NOT NULL;
IF EXISTS(SELECT CompanionId FROM #VenueMap GROUP BY CompanionId HAVING COUNT(*)>1)
    THROW 51000, 'A legacy business maps to multiple modern venues; resolve explicitly before transfer.', 1;
IF EXISTS(SELECT 1 FROM #VenueMap v JOIN dbo.Companions c ON c.Id=v.CompanionId WHERE c.ProviderId IS NOT NULL AND v.ProviderId IS NOT NULL AND c.ProviderId<>v.ProviderId)
    THROW 51000, 'Legacy/modern provider ownership disagrees.', 1;
INSERT LegacyCompanionArchive.Resolution(SourceTable,SourceId,DestinationTable,DestinationId,Decision)
SELECT 'Companions',CompanionId,Kind+'s',VenueId,'Existing modern venue; original LegacyCompanionId retained in this manifest' FROM #VenueMap;
IF EXISTS(SELECT 1 FROM dbo.Companions c WHERE c.Deleted=0
 AND NOT EXISTS(SELECT 1 FROM #VenueMap m WHERE m.CompanionId=c.Id)
 AND NOT EXISTS(SELECT 1 FROM dbo.Pansions p WHERE p.CompanionId=c.Id)
 AND NOT EXISTS(SELECT 1 FROM dbo.Schools s WHERE s.CompanionId=c.Id))
    THROW 51000, 'An undeleted legacy business has no verified modern venue.', 1;
INSERT LegacyCompanionArchive.Resolution(SourceTable,SourceId,DestinationTable,DestinationId,Decision)
SELECT 'Companions',CompanionId,'Pansions',Id,'Existing modern stay venue; full original business profile retained in archive' FROM dbo.Pansions WHERE CompanionId IS NOT NULL
UNION ALL SELECT 'Companions',CompanionId,'Schools',Id,'Existing modern school venue; full original business profile retained in archive' FROM dbo.Schools WHERE CompanionId IS NOT NULL;
INSERT LegacyCompanionArchive.Resolution(SourceTable,SourceId,DestinationTable,DestinationId,Decision)
SELECT 'Companions',c.Id,CASE WHEN c.ProviderId IS NOT NULL THEN 'Providers' END,c.ProviderId,'Historical deleted business retained in typed archive; existing provider account reference retained when present'
FROM dbo.Companions c WHERE NOT EXISTS(SELECT 1 FROM LegacyCompanionArchive.Resolution r WHERE r.SourceTable='Companions' AND r.SourceId=c.Id);
IF EXISTS(SELECT 1 FROM dbo.CompanionUsers u WHERE u.Active=1 AND u.Deleted=0 AND u.UserAccept=1 AND NOT EXISTS(SELECT 1 FROM #VenueMap m WHERE m.CompanionId=u.CompanionId))
    THROW 51000, 'An accepted active legacy membership has no modern venue.', 1;
INSERT LegacyCompanionArchive.Resolution(SourceTable,SourceId,Decision)
SELECT 'CompanionUsers',u.Id,'Archived only: no modern venue; not an accepted active membership' FROM dbo.CompanionUsers u WHERE NOT EXISTS(SELECT 1 FROM #VenueMap m WHERE m.CompanionId=u.CompanionId);

-- Every surviving venue must have modern ownership. Never infer an unrelated
-- provider or create a provider account from an unverified legacy owner.
IF EXISTS(SELECT 1 FROM dbo.Pansions p JOIN dbo.Companions c ON c.Id=p.CompanionId WHERE p.ProviderId IS NOT NULL AND c.ProviderId IS NOT NULL AND p.ProviderId<>c.ProviderId)
 OR EXISTS(SELECT 1 FROM dbo.Schools p JOIN dbo.Companions c ON c.Id=p.CompanionId WHERE p.ProviderId IS NOT NULL AND c.ProviderId IS NOT NULL AND p.ProviderId<>c.ProviderId)
    THROW 51000, 'Stay/school ownership conflict.', 1;
UPDATE p SET ProviderId=c.ProviderId FROM dbo.Pansions p JOIN dbo.Companions c ON c.Id=p.CompanionId WHERE p.ProviderId IS NULL;
UPDATE p SET ProviderId=c.ProviderId FROM dbo.Schools p JOIN dbo.Companions c ON c.Id=p.CompanionId WHERE p.ProviderId IS NULL;
IF EXISTS(SELECT 1 FROM dbo.Pansions WHERE ProviderId IS NULL) OR EXISTS(SELECT 1 FROM dbo.Schools WHERE ProviderId IS NULL)
    THROW 51000, 'A stay/school has no verified modern provider.', 1;
INSERT LegacyCompanionArchive.Resolution(SourceTable,SourceId,DestinationTable,DestinationId,Decision)
SELECT 'Pansions',Id,'Providers',ProviderId,'Preserved provider ownership; retired companion owner' FROM dbo.Pansions WHERE CompanionId IS NOT NULL
UNION ALL SELECT 'Schools',Id,'Providers',ProviderId,'Preserved provider ownership; retired companion owner' FROM dbo.Schools WHERE CompanionId IS NOT NULL;

ALTER TABLE dbo.StoryItems ADD ClinicId bigint NULL,CoachId bigint NULL,GroomerId bigint NULL,SchoolId bigint NULL,ProviderId bigint NULL;
ALTER TABLE dbo.ConsultationPackages ADD ProviderId bigint NULL;
ALTER TABLE dbo.ConsultationAvailabilities ADD ProviderId bigint NULL;
ALTER TABLE dbo.ConsultationPurchases ADD ProviderId bigint NULL;
ALTER TABLE dbo.Users ADD ReferredByClinicId bigint NULL;
ALTER TABLE dbo.Providers ADD ConsultationOnline bit NOT NULL CONSTRAINT DF_Providers_ConsultationOnline DEFAULT(0),ConsultationOnlineExpiresAt datetime2 NULL;
GO

IF EXISTS(SELECT p.Id FROM dbo.Providers p JOIN dbo.Companions c ON c.ProviderId=p.Id JOIN dbo.CompanionUsers u ON u.CompanionId=c.Id AND u.UserId=p.UserId AND u.UserAccept=1 AND u.Active=1 AND u.Deleted=0 GROUP BY p.Id HAVING COUNT(*)>1)
    THROW 51000, 'Multiple accepted legacy owner self-memberships require an explicit consultation availability decision.', 1;
UPDATE p SET ConsultationOnline=u.ConsultationOnline,ConsultationOnlineExpiresAt=u.ConsultationOnlineExpiresAt
FROM dbo.Providers p JOIN dbo.Companions c ON c.ProviderId=p.Id JOIN dbo.CompanionUsers u ON u.CompanionId=c.Id AND u.UserId=p.UserId AND u.UserAccept=1 AND u.Active=1 AND u.Deleted=0;
INSERT LegacyCompanionArchive.Resolution(SourceTable,SourceId,DestinationTable,DestinationId,Decision)
SELECT 'CompanionUsers',u.Id,'Providers',p.Id,'Owner-only consultation availability transferred; no delegated clinical permission inferred'
FROM dbo.Providers p JOIN dbo.Companions c ON c.ProviderId=p.Id JOIN dbo.CompanionUsers u ON u.CompanionId=c.Id AND u.UserId=p.UserId AND u.UserAccept=1 AND u.Active=1 AND u.Deleted=0;

IF EXISTS(SELECT 1 FROM dbo.Users u WHERE u.ReferredByCompanionId IS NOT NULL AND NOT EXISTS(SELECT 1 FROM #VenueMap m WHERE m.CompanionId=u.ReferredByCompanionId AND m.Kind='Clinic'))
    THROW 51000, 'A legacy clinic referral has no unambiguous modern clinic.', 1;
UPDATE u SET ReferredByClinicId=m.VenueId FROM dbo.Users u JOIN #VenueMap m ON m.CompanionId=u.ReferredByCompanionId AND m.Kind='Clinic';
INSERT LegacyCompanionArchive.Resolution(SourceTable,SourceId,DestinationTable,DestinationId,Decision)
SELECT 'Users',Id,'Clinics',ReferredByClinicId,'Clinic referral transferred; source and used code preserved in user archive' FROM dbo.Users WHERE ReferredByCompanionId IS NOT NULL;

-- Existing modern membership states win (including deliberate removals). Add
-- missing rows with exact legacy invitation/activation/deletion/online states.
CREATE TABLE #MembershipMap(LegacyId bigint NOT NULL PRIMARY KEY,Kind varchar(20) NOT NULL,ModernId bigint NOT NULL,Eligible bit NOT NULL);
IF EXISTS(SELECT u.CompanionId,u.UserId FROM dbo.CompanionUsers u JOIN #VenueMap m ON m.CompanionId=u.CompanionId GROUP BY u.CompanionId,u.UserId HAVING COUNT(*)>1)
    THROW 51000, 'Multiple legacy memberships require an explicit merge decision.', 1;
DECLARE @kind varchar(20),@table sysname,@venueColumn sysname,@sql nvarchar(max);
DECLARE member_cursor CURSOR LOCAL FAST_FORWARD FOR SELECT * FROM (VALUES ('Clinic','ClinicUsers','ClinicId'),('Coach','CoachUsers','CoachId'),('Groomer','GroomerUsers','GroomerId')) v(Kind,TableName,VenueColumn);
OPEN member_cursor;
FETCH NEXT FROM member_cursor INTO @kind,@table,@venueColumn;
WHILE @@FETCH_STATUS=0
BEGIN
    SET @sql=N'
    IF EXISTS(SELECT 1 FROM dbo.CompanionUsers u JOIN #VenueMap m ON m.CompanionId=u.CompanionId AND m.Kind=@kind JOIN dbo.'+QUOTENAME(@table)+N' t ON t.'+QUOTENAME(@venueColumn)+N'=m.VenueId AND t.UserId=u.UserId AND t.Deleted=0 GROUP BY u.Id HAVING COUNT(*)>1)
        THROW 51000, ''Ambiguous current modern membership.'', 1;
    INSERT dbo.'+QUOTENAME(@table)+N'('+QUOTENAME(@venueColumn)+N',UserId,ExpertiseId,UserAccept,Active,ActivationValue,Deleted'+CASE WHEN @kind<>'Groomer' THEN N',ConsultationOnline,ConsultationOnlineExpiresAt' ELSE N'' END+N')
    SELECT m.VenueId,u.UserId,u.ExpertiseId,u.UserAccept,u.Active,u.ActivationValue,u.Deleted'+CASE WHEN @kind<>'Groomer' THEN N',u.ConsultationOnline,u.ConsultationOnlineExpiresAt' ELSE N'' END+N'
    FROM dbo.CompanionUsers u JOIN #VenueMap m ON m.CompanionId=u.CompanionId AND m.Kind=@kind
    WHERE NOT EXISTS(SELECT 1 FROM dbo.'+QUOTENAME(@table)+N' t WHERE t.'+QUOTENAME(@venueColumn)+N'=m.VenueId AND t.UserId=u.UserId);
    INSERT #MembershipMap SELECT u.Id,@kind,t.Id,CASE WHEN t.Deleted=0 AND t.Active=1 AND t.UserAccept=1 THEN 1 ELSE 0 END
    FROM dbo.CompanionUsers u JOIN #VenueMap m ON m.CompanionId=u.CompanionId AND m.Kind=@kind
    CROSS APPLY(SELECT TOP(1) * FROM dbo.'+QUOTENAME(@table)+N' t WHERE t.'+QUOTENAME(@venueColumn)+N'=m.VenueId AND t.UserId=u.UserId ORDER BY t.Deleted,t.Id DESC)t;
    INSERT LegacyCompanionArchive.Resolution(SourceTable,SourceId,DestinationTable,DestinationId,Decision)
    SELECT ''CompanionUsers'',u.Id,@table,t.Id,
      CASE WHEN ISNULL(CONVERT(int,u.UserAccept),-1)<>ISNULL(CONVERT(int,t.UserAccept),-1) OR u.Active<>t.Active OR u.Deleted<>t.Deleted
      THEN ''Existing modern invitation/active/deleted state preserved; conflicting legacy state remains in typed archive'' ELSE ''Membership states agree; existing modern online availability preserved'' END
    FROM dbo.CompanionUsers u JOIN #MembershipMap mm ON mm.LegacyId=u.Id AND mm.Kind=@kind JOIN dbo.'+QUOTENAME(@table)+N' t ON t.Id=mm.ModernId;
    UPDATE t SET ExpertiseId=u.ExpertiseId FROM dbo.'+QUOTENAME(@table)+N' t JOIN #MembershipMap mm ON mm.ModernId=t.Id AND mm.Kind=@kind AND mm.Eligible=1 JOIN dbo.CompanionUsers u ON u.Id=mm.LegacyId WHERE t.ExpertiseId IS NULL;';
    EXEC sys.sp_executesql @sql,N'@kind varchar(20),@table sysname',@kind,@table;
    SET @sql=N'INSERT dbo.'+QUOTENAME(@kind+'UserExpertises')+N'('+QUOTENAME(@kind+'UserId')+N',ExpertiseId)
    SELECT DISTINCT m.ModernId,e.ExpertiseId FROM #MembershipMap m JOIN
    (SELECT CompanionUserId,ExpertiseId FROM dbo.CompanionUserExpertises UNION SELECT Id,ExpertiseId FROM dbo.CompanionUsers WHERE ExpertiseId IS NOT NULL)e ON e.CompanionUserId=m.LegacyId
    WHERE m.Kind=@kind AND m.Eligible=1 AND NOT EXISTS(SELECT 1 FROM dbo.'+QUOTENAME(@kind+'UserExpertises')+N' t WHERE t.'+QUOTENAME(@kind+'UserId')+N'=m.ModernId AND t.ExpertiseId=e.ExpertiseId);
    IF EXISTS(SELECT 1 FROM #MembershipMap m JOIN dbo.CompanionUserExpertises e ON e.CompanionUserId=m.LegacyId WHERE m.Kind=@kind AND m.Eligible=1 AND NOT EXISTS(SELECT 1 FROM dbo.'+QUOTENAME(@kind+'UserExpertises')+N' t WHERE t.'+QUOTENAME(@kind+'UserId')+N'=m.ModernId AND t.ExpertiseId=e.ExpertiseId))
       THROW 51000, ''Expertise reconciliation failed.'', 1;';
    EXEC sys.sp_executesql @sql,N'@kind varchar(20)',@kind;
    FETCH NEXT FROM member_cursor INTO @kind,@table,@venueColumn;
END;
CLOSE member_cursor;
DEALLOCATE member_cursor;
INSERT LegacyCompanionArchive.Resolution(SourceTable,SourceId,DestinationTable,DestinationId,Decision)
SELECT 'CompanionUserExpertises',e.Id,m.Kind+'Users',m.ModernId,CASE WHEN m.Eligible=1 THEN 'Expertise transferred or already present' ELSE 'Archived expertise only: modern membership is not accepted active' END
FROM dbo.CompanionUserExpertises e JOIN #MembershipMap m ON m.LegacyId=e.CompanionUserId;
INSERT LegacyCompanionArchive.Resolution(SourceTable,SourceId,Decision)
SELECT 'CompanionUserExpertises',e.Id,'Archived expertise only: historical membership has no modern venue'
FROM dbo.CompanionUserExpertises e WHERE NOT EXISTS(SELECT 1 FROM #MembershipMap m WHERE m.LegacyId=e.CompanionUserId);

-- Stories may point to any modern venue or its provider. Ambiguous multi-venue
-- stories fail rather than silently choosing a destination.
CREATE TABLE #StoryDest(CompanionId bigint NOT NULL,Kind varchar(20) NOT NULL,DestinationId bigint NOT NULL);
INSERT #StoryDest SELECT CompanionId,Kind,VenueId FROM #VenueMap;
INSERT #StoryDest SELECT CompanionId,'Pansion',Id FROM dbo.Pansions WHERE CompanionId IS NOT NULL
UNION ALL SELECT CompanionId,'School',Id FROM dbo.Schools WHERE CompanionId IS NOT NULL;
INSERT #StoryDest SELECT c.Id,'Provider',c.ProviderId FROM dbo.Companions c WHERE c.ProviderId IS NOT NULL AND NOT EXISTS(SELECT 1 FROM #StoryDest d WHERE d.CompanionId=c.Id);
-- Story 1 -> Coach 2 is an explicitly reviewed release mapping. The legacy
-- business also owns a pansion and schools, so its venue list alone is ambiguous.
-- Keep this decision scoped to that exact story; new ambiguous stories still fail.
CREATE TABLE #StoryAssignments(StoryId bigint NOT NULL,Kind varchar(20) NOT NULL,DestinationId bigint NOT NULL);
INSERT #StoryAssignments
SELECT s.Id,d.Kind,d.DestinationId FROM dbo.StoryItems s JOIN #StoryDest d ON d.CompanionId=s.CompanionId
WHERE s.Id<>1 OR s.CompanionId<>7 OR (d.Kind='Coach' AND d.DestinationId=2);
IF EXISTS(SELECT s.Id FROM dbo.StoryItems s LEFT JOIN #StoryAssignments d ON d.StoryId=s.Id WHERE s.CompanionId IS NOT NULL GROUP BY s.Id HAVING COUNT(d.DestinationId)<>1)
    THROW 51000, 'A legacy story has no unambiguous modern destination.', 1;
IF EXISTS(SELECT 1 FROM dbo.StoryItems s WHERE s.CompanionId IS NOT NULL AND (s.StoreId IS NOT NULL OR s.PansionId IS NOT NULL))
    THROW 51000, 'A legacy story already has another destination; review it explicitly.', 1;
UPDATE s SET ClinicId=CASE WHEN d.Kind='Clinic' THEN d.DestinationId END,CoachId=CASE WHEN d.Kind='Coach' THEN d.DestinationId END,
 GroomerId=CASE WHEN d.Kind='Groomer' THEN d.DestinationId END,PansionId=CASE WHEN d.Kind='Pansion' THEN d.DestinationId END,
 SchoolId=CASE WHEN d.Kind='School' THEN d.DestinationId END,ProviderId=CASE WHEN d.Kind='Provider' THEN d.DestinationId END
FROM dbo.StoryItems s JOIN #StoryAssignments d ON d.StoryId=s.Id;
INSERT LegacyCompanionArchive.Resolution(SourceTable,SourceId,DestinationTable,DestinationId,Decision)
SELECT 'StoryItems',s.Id,d.Kind+'s',d.DestinationId,'Preserved story content and engagement; replaced destination' FROM dbo.StoryItems s JOIN #StoryAssignments d ON d.StoryId=s.Id;

-- Drop old owner CHECKs before replacing ownership within the same transaction.
ALTER TABLE dbo.ConsultationPackages DROP CONSTRAINT CK_ConsultationPackages_Owner;
ALTER TABLE dbo.ConsultationAvailabilities DROP CONSTRAINT CK_ConsultationAvailabilities_Owner;
ALTER TABLE dbo.ConsultationPurchases DROP CONSTRAINT CK_ConsultationPurchases_Owner;
CREATE TABLE #ConsultationOwner(CompanionId bigint NOT NULL PRIMARY KEY,ClinicId bigint NULL,CoachId bigint NULL,ProviderId bigint NULL);
INSERT #ConsultationOwner SELECT c.Id,CASE WHEN m.Kind='Clinic' THEN m.VenueId END,CASE WHEN m.Kind='Coach' THEN m.VenueId END,
CASE WHEN m.Kind IN('Clinic','Coach') THEN NULL ELSE c.ProviderId END FROM dbo.Companions c LEFT JOIN #VenueMap m ON m.CompanionId=c.Id;
IF EXISTS(SELECT 1 FROM dbo.ConsultationPackages p JOIN #ConsultationOwner o ON o.CompanionId=p.CompanionId WHERE o.ClinicId IS NULL AND o.CoachId IS NULL AND o.ProviderId IS NULL AND p.Active=1 AND p.Deleted=0)
 OR EXISTS(SELECT 1 FROM dbo.ConsultationAvailabilities p JOIN #ConsultationOwner o ON o.CompanionId=p.CompanionId WHERE o.ClinicId IS NULL AND o.CoachId IS NULL AND o.ProviderId IS NULL AND p.Active=1 AND p.Deleted=0)
 OR EXISTS(SELECT 1 FROM dbo.ConsultationPurchases p JOIN #ConsultationOwner o ON o.CompanionId=p.CompanionId WHERE o.ClinicId IS NULL AND o.CoachId IS NULL AND o.ProviderId IS NULL)
 OR EXISTS(SELECT 1 FROM dbo.ConsultationPackages p JOIN #ConsultationOwner o ON o.CompanionId=p.CompanionId JOIN dbo.ConsultationPurchases cp ON cp.ConsultationPackageId=p.Id WHERE o.ClinicId IS NULL AND o.CoachId IS NULL AND o.ProviderId IS NULL)
    THROW 51000, 'Live consultation data has no modern owner.', 1;
DECLARE @consultTable sysname,@consultSql nvarchar(max);
DECLARE consultation_cursor CURSOR LOCAL FAST_FORWARD FOR SELECT n FROM(VALUES ('ConsultationPackages'),('ConsultationAvailabilities'),('ConsultationPurchases'))v(n);
OPEN consultation_cursor;
FETCH NEXT FROM consultation_cursor INTO @consultTable;
WHILE @@FETCH_STATUS=0
BEGIN
    SET @consultSql=N'INSERT LegacyCompanionArchive.Resolution(SourceTable,SourceId,DestinationTable,DestinationId,Decision)
    SELECT @table,p.Id,CASE WHEN o.ClinicId IS NOT NULL THEN ''Clinics'' WHEN o.CoachId IS NOT NULL THEN ''Coaches'' WHEN o.ProviderId IS NOT NULL THEN ''Providers'' END,COALESCE(o.ClinicId,o.CoachId,o.ProviderId),
    CASE WHEN COALESCE(o.ClinicId,o.CoachId,o.ProviderId) IS NULL THEN ''Inactive unowned record retained in typed archive only'' ELSE ''Ownership transferred; all content/status/financial values preserved'' END
    FROM dbo.'+QUOTENAME(@consultTable)+N' p JOIN #ConsultationOwner o ON o.CompanionId=p.CompanionId;
    UPDATE p SET ClinicId=o.ClinicId,CoachId=o.CoachId,ProviderId=o.ProviderId FROM dbo.'+QUOTENAME(@consultTable)+N' p JOIN #ConsultationOwner o ON o.CompanionId=p.CompanionId WHERE COALESCE(o.ClinicId,o.CoachId,o.ProviderId) IS NOT NULL;';
    IF @consultTable<>'ConsultationPurchases' SET @consultSql+=N'DELETE p FROM dbo.'+QUOTENAME(@consultTable)+N' p JOIN #ConsultationOwner o ON o.CompanionId=p.CompanionId WHERE COALESCE(o.ClinicId,o.CoachId,o.ProviderId) IS NULL;';
    EXEC sys.sp_executesql @consultSql,N'@table sysname',@consultTable;
    FETCH NEXT FROM consultation_cursor INTO @consultTable;
END;
CLOSE consultation_cursor;
DEALLOCATE consultation_cursor;
IF EXISTS(SELECT 1 FROM dbo.Settlements s JOIN dbo.Companions c ON c.Id=s.CompanionId WHERE c.ProviderId IS NULL OR (s.ProviderId IS NOT NULL AND s.ProviderId<>c.ProviderId))
    THROW 51000, 'A settlement has no unambiguous modern provider.', 1;
UPDATE s SET ProviderId=c.ProviderId FROM dbo.Settlements s JOIN dbo.Companions c ON c.Id=s.CompanionId;

-- Shared labels are resolved by their configured label, never by an assumed
-- enum/database ID match. Every original ID is retained and reconciled.
CREATE TABLE #LabelRenames(TableName sysname NOT NULL,OldLabel nvarchar(300) NOT NULL,NewLabel nvarchar(300) NOT NULL,PRIMARY KEY(TableName,OldLabel));
INSERT #LabelRenames VALUES
('MessageTypes','CompanionReserveForUser','ServiceReserveForUser'),
('MessageTypes','CompanionReserveForCompanion','ServiceReserveForProvider'),
('MessageTypes','CompanionReserveForCompanionUser','ServiceReserveForProviderUser'),
('MessageTypes','CompanionReserveRescheduledUser','ServiceReserveRescheduledUser'),
('MessageTypes','CompanionReserveRescheduledDriver','ServiceReserveRescheduledDriver'),
('PushTypes','PushCompanionReserveAssigned','PushVenueReserveAssigned'),
('PushTypes','PushCompanionDebtReminder','PushReserveDebtReminder'),
('PushTypes','PushCompanionDebtCollected','PushReserveDebtCollected'),
('PushTypes','PushRegisterPansionCompanion','PushRegisterPansionProvider'),
('PushTypes','PushCompanionReserveRescheduledUser','PushServiceReserveRescheduledUser'),
('PushTypes','PushCompanionReserveRescheduledDriver','PushServiceReserveRescheduledDriver'),
('Codes','PushMessageType_Companion','PushMessageType_Provider'),
('CodeGroups','CompanionType','VenueType'),
('CodeGroups','CompanionAssistance_Type','ServiceDeliveryType'),
('ContactUsGroups','companion-request','provider-request'),
('Roles','Companion','Provider');
INSERT #LabelRenames SELECT 'Codes',Label,REPLACE(Label,'CompanionType_','VenueType_') FROM dbo.Codes WHERE Label LIKE 'CompanionType[_]%';
INSERT #LabelRenames SELECT 'Codes',Label,REPLACE(Label,'CompanionAssistanceType_','ServiceDeliveryType_') FROM dbo.Codes WHERE Label LIKE 'CompanionAssistanceType[_]%';
INSERT #LabelRenames SELECT 'Codes',Label,REPLACE(Label,'CompanionReserveMessageType_','ReservationMessageType_') FROM dbo.Codes WHERE Label IN('CompanionReserveMessageType_Text','CompanionReserveMessageType_Image','CompanionReserveMessageType_Voice','CompanionReserveMessageType_System');
DECLARE @labelTable sysname,@labelSql nvarchar(max);
DECLARE label_cursor CURSOR LOCAL FAST_FORWARD FOR SELECT DISTINCT TableName FROM #LabelRenames;
OPEN label_cursor;
FETCH NEXT FROM label_cursor INTO @labelTable;
WHILE @@FETCH_STATUS=0
BEGIN
    SET @labelSql=N'
    IF EXISTS(SELECT m.OldLabel FROM #LabelRenames m JOIN dbo.'+QUOTENAME(@labelTable)+N' t ON t.Label=m.OldLabel WHERE m.TableName=@table GROUP BY m.OldLabel HAVING COUNT(*)>1)
      THROW 51000,''Duplicate old shared label is ambiguous.'',1;
    IF EXISTS(SELECT 1 FROM #LabelRenames m JOIN dbo.'+QUOTENAME(@labelTable)+N' oldRow ON oldRow.Label=m.OldLabel JOIN dbo.'+QUOTENAME(@labelTable)+N' newRow ON newRow.Label=m.NewLabel AND newRow.Id<>oldRow.Id WHERE m.TableName=@table)
      THROW 51000,''A modern shared label collides with another configured row.'',1;
    INSERT LegacyCompanionArchive.Resolution(SourceTable,SourceId,DestinationTable,DestinationId,Decision)
    SELECT @table,t.Id,@table,t.Id,CONCAT(''Shared label renamed in place: '',m.OldLabel,'' -> '',m.NewLabel) FROM dbo.'+QUOTENAME(@labelTable)+N' t JOIN #LabelRenames m ON m.OldLabel=t.Label AND m.TableName=@table;
    UPDATE t SET Label=m.NewLabel FROM dbo.'+QUOTENAME(@labelTable)+N' t JOIN #LabelRenames m ON m.OldLabel=t.Label AND m.TableName=@table;
    IF EXISTS(SELECT 1 FROM LegacyCompanionArchive.'+QUOTENAME(@labelTable)+N' a JOIN #LabelRenames m ON m.OldLabel=a.Label AND m.TableName=@table LEFT JOIN dbo.'+QUOTENAME(@labelTable)+N' t ON t.Id=a.Id WHERE t.Id IS NULL OR t.Label<>m.NewLabel)
      THROW 51000,''Shared-label row/ID reconciliation failed.'',1;';
    EXEC sys.sp_executesql @labelSql,N'@table sysname',@labelTable;
    FETCH NEXT FROM label_cursor INTO @labelTable;
END;
CLOSE label_cursor;
DEALLOCATE label_cursor;
-- Pattern fields may store a resource key rather than rendered text. Rename
-- only exact retired keys; literal/custom bodies remain untouched.
INSERT LegacyCompanionArchive.Resolution(SourceTable,SourceId,DestinationTable,DestinationId,Decision)
SELECT 'PushPatterns',p.Id,'PushPatterns',p.Id,'Exact retired resource key in Title/Body renamed to its neutral shared key'
FROM dbo.PushPatterns p
WHERE EXISTS(SELECT 1 FROM #LabelRenames m WHERE m.TableName='PushTypes' AND (p.Title=m.OldLabel OR p.Body=m.OldLabel));
UPDATE p SET Title=COALESCE(titleMap.NewLabel,p.Title),Body=COALESCE(bodyMap.NewLabel,p.Body)
FROM dbo.PushPatterns p
LEFT JOIN #LabelRenames titleMap ON titleMap.TableName='PushTypes' AND titleMap.OldLabel=p.Title
LEFT JOIN #LabelRenames bodyMap ON bodyMap.TableName='PushTypes' AND bodyMap.OldLabel=p.Body
WHERE titleMap.OldLabel IS NOT NULL OR bodyMap.OldLabel IS NOT NULL;
-- Rewrite retained modern navigation by its configured push label AND exact
-- old template. Historical sent inbox rows use the same mapping; queued rows
-- retain their queue/status fields and render the corrected template on send.
CREATE TABLE #PushUrlMap(Label nvarchar(300) NOT NULL PRIMARY KEY,OldUrl nvarchar(1000) NOT NULL,NewUrl nvarchar(1000) NOT NULL);
INSERT #PushUrlMap VALUES
(N'PushRegisterPansionProvider',N'/companionProfile/pansionReserve',N'/pansionProfile/pansionReserve'),
(N'PushPansionReserveApprovalRequired',N'/companionProfile/pansionReserve',N'/pansionProfile/pansionReserve'),
(N'PushPansionRequestApproved',N'/companionProfile/pansion',N'/pansionProfile/pansion'),
(N'PushPansionRequestRejected',N'/companionProfile/pansion',N'/pansionProfile/pansion'),
(N'PushClinicReserveApprovalRequired',N'/companionProfile/clinicReserve',N'/clinicProfile/reserves'),
(N'PushClinicReserveCancelledByBooker',N'/companionProfile/clinicReserve',N'/clinicProfile/reserves'),
(N'PushClinicReserveRescheduledForClinic',N'/companionProfile/clinicReserve',N'/clinicProfile/reserves'),
(N'PushClinicApproved',N'/companionProfile',N'/clinicProfile'),
(N'PushClinicRejected',N'/companionProfile',N'/clinicProfile'),
(N'PushCoachReserveApprovalRequired',N'/companionProfile/coachReserve',N'/coachProfile/reserves'),
(N'PushCoachReserveCancelledByBooker',N'/companionProfile/coachReserve',N'/coachProfile/reserves'),
(N'PushCoachReserveRescheduledForCoach',N'/companionProfile/coachReserve',N'/coachProfile/reserves'),
(N'PushCoachApproved',N'/companionProfile',N'/coachProfile'),
(N'PushCoachRejected',N'/companionProfile',N'/coachProfile'),
(N'PushGroomerReserveApprovalRequired',N'/companionProfile/groomerReserve',N'/groomerProfile/reserves'),
(N'PushGroomerReserveCancelledByBooker',N'/companionProfile/groomerReserve',N'/groomerProfile/reserves'),
(N'PushGroomerReserveRescheduledForGroomer',N'/companionProfile/groomerReserve',N'/groomerProfile/reserves'),
(N'PushGroomerApproved',N'/companionProfile',N'/groomerProfile'),
(N'PushGroomerRejected',N'/companionProfile',N'/groomerProfile'),
(N'PushClinicReserveNewMessage',N'/companion-chat/{2}',N'/reserve?kind=clinic&reserveId={2}'),
(N'PushCoachReserveNewMessage',N'/companion-chat/{2}',N'/reserve?kind=coach&reserveId={2}');
CREATE TABLE #RetiredPushTypes(Id bigint NOT NULL PRIMARY KEY);
INSERT #RetiredPushTypes SELECT Id FROM dbo.PushTypes WHERE Label LIKE '%Companion%';
INSERT LegacyCompanionArchive.Resolution(SourceTable,SourceId,DestinationTable,DestinationId,Decision)
SELECT 'PushPatterns',p.Id,'PushPatterns',p.Id,CONCAT('Modern push navigation replaced: ',p.Url,' -> ',m.NewUrl)
FROM dbo.PushPatterns p JOIN dbo.PushTypes t ON t.Id=p.PushTypeId JOIN #PushUrlMap m ON m.Label=t.Label AND m.OldUrl=p.Url;
UPDATE p SET Url=m.NewUrl FROM dbo.PushPatterns p JOIN dbo.PushTypes t ON t.Id=p.PushTypeId JOIN #PushUrlMap m ON m.Label=t.Label AND m.OldUrl=p.Url;

CREATE TABLE #PushInboxUrlChanges(Id bigint NOT NULL PRIMARY KEY,NewUrl nvarchar(max) NOT NULL);
INSERT #PushInboxUrlChanges
SELECT n.Id,m.NewUrl FROM dbo.PushNotifications n JOIN dbo.PushPatterns p ON p.Id=n.PushPatternId
JOIN dbo.PushTypes t ON t.Id=p.PushTypeId JOIN #PushUrlMap m ON m.Label=t.Label AND m.OldUrl=n.Url
WHERE m.OldUrl NOT LIKE '%{2}%';
-- Materialized chat links must contain one positive reservation ID. No ID is
-- guessed from a user/venue ID, and ambiguous suffixes fail the later guard.
INSERT #PushInboxUrlChanges
SELECT n.Id,REPLACE(m.NewUrl,N'{2}',CONVERT(nvarchar(30),TRY_CONVERT(bigint,SUBSTRING(n.Url,LEN('/companion-chat/')+1,1000))))
FROM dbo.PushNotifications n JOIN dbo.PushPatterns p ON p.Id=n.PushPatternId JOIN dbo.PushTypes t ON t.Id=p.PushTypeId
JOIN #PushUrlMap m ON m.Label=t.Label AND m.OldUrl=N'/companion-chat/{2}'
WHERE n.Url LIKE '/companion-chat/%' AND TRY_CONVERT(bigint,SUBSTRING(n.Url,LEN('/companion-chat/')+1,1000))>0;
INSERT LegacyCompanionArchive.Resolution(SourceTable,SourceId,DestinationTable,DestinationId,Decision)
SELECT 'PushNotifications',n.Id,'PushNotifications',n.Id,CONCAT('Modern inbox navigation replaced without changing delivery state: ',c.NewUrl)
FROM dbo.PushNotifications n JOIN #PushInboxUrlChanges c ON c.Id=n.Id;
UPDATE n SET Url=c.NewUrl FROM dbo.PushNotifications n JOIN #PushInboxUrlChanges c ON c.Id=n.Id;

-- Legacy-only rows remain complete in typed archives and in historical inboxes,
-- with no executable dead link. Only pending legacy delivery is cancelled.
INSERT LegacyCompanionArchive.Resolution(SourceTable,SourceId,Decision)
SELECT 'PushPatterns',p.Id,'Retired legacy-only push pattern disabled and URL cleared; original retained in typed archive'
FROM dbo.PushPatterns p JOIN #RetiredPushTypes t ON t.Id=p.PushTypeId;
UPDATE p SET IsActive=0,Url=NULL FROM dbo.PushPatterns p JOIN #RetiredPushTypes t ON t.Id=p.PushTypeId;
INSERT LegacyCompanionArchive.Resolution(SourceTable,SourceId,Decision)
SELECT 'PushNotifications',n.Id,'Legacy-only inbox row retained; inaccessible URL cleared and pending delivery cancelled'
FROM dbo.PushNotifications n JOIN dbo.PushPatterns p ON p.Id=n.PushPatternId JOIN #RetiredPushTypes t ON t.Id=p.PushTypeId
WHERE n.Url IS NOT NULL OR (n.IsSend=0 AND n.Status IS NULL);
UPDATE n SET Url=NULL,Status=CASE WHEN n.IsSend=0 AND n.Status IS NULL THEN CONVERT(bit,0) ELSE n.Status END,
 StatusText=CASE WHEN n.IsSend=0 AND n.Status IS NULL THEN N'RetiredLegacyCompanion' ELSE n.StatusText END,
 NextAttemptDate=CASE WHEN n.IsSend=0 AND n.Status IS NULL THEN NULL ELSE n.NextAttemptDate END
FROM dbo.PushNotifications n JOIN dbo.PushPatterns p ON p.Id=n.PushPatternId JOIN #RetiredPushTypes t ON t.Id=p.PushTypeId;

CREATE TABLE #NoticeUrlMap(Label nvarchar(300) NOT NULL PRIMARY KEY,OldTemplate nvarchar(1000) NOT NULL,NewTemplate nvarchar(1000) NOT NULL);
INSERT #NoticeUrlMap VALUES
(N'Clinic.Submitted',N'/admin/companion?kind=6',N'/admin/venues?kind=6'),
(N'Clinic.Updated',N'/admin/companion?kind=6',N'/admin/venues?kind=6'),
(N'Coach.Submitted',N'/admin/companion?kind=7',N'/admin/venues?kind=7'),
(N'Coach.Updated',N'/admin/companion?kind=7',N'/admin/venues?kind=7'),
(N'Groomer.Submitted',N'/admin/companion?kind=5',N'/admin/venues?kind=5'),
(N'Groomer.Updated',N'/admin/companion?kind=5',N'/admin/venues?kind=5'),
(N'School.Submitted',N'/admin/companion?kind=4',N'/admin/venues?kind=4'),
(N'School.Updated',N'/admin/companion?kind=4',N'/admin/venues?kind=4'),
(N'VenueService.Submitted',N'/admin/companion',N'/admin/venues'),
(N'ConsultationPackage.Submitted',N'/admin/companion',N'/admin/venues'),
(N'ConsultationPackage.Updated',N'/admin/companion',N'/admin/venues');
INSERT LegacyCompanionArchive.Resolution(SourceTable,SourceId,DestinationTable,DestinationId,Decision)
SELECT 'NoticeTypes',t.Id,'NoticeTypes',t.Id,CONCAT('Modern notice fallback replaced: ',t.NavigationTemplate,' -> ',m.NewTemplate)
FROM dbo.NoticeTypes t JOIN #NoticeUrlMap m ON m.Label=t.Label AND m.OldTemplate=t.NavigationTemplate;
UPDATE t SET NavigationTemplate=m.NewTemplate FROM dbo.NoticeTypes t JOIN #NoticeUrlMap m ON m.Label=t.Label AND m.OldTemplate=t.NavigationTemplate;
CREATE TABLE #RetiredNoticeTypes(Id bigint NOT NULL PRIMARY KEY);
INSERT #RetiredNoticeTypes SELECT Id FROM dbo.NoticeTypes WHERE Label LIKE 'Companion%';
INSERT LegacyCompanionArchive.Resolution(SourceTable,SourceId,Decision)
SELECT 'NoticeTypes',Id,'Legacy-only notice type disabled and navigation template cleared; complete original archived' FROM #RetiredNoticeTypes;
UPDATE t SET IsActive=0,NavigationTemplate=N'' FROM dbo.NoticeTypes t JOIN #RetiredNoticeTypes r ON r.Id=t.Id;
CREATE TABLE #LegacyNotices(Id bigint NOT NULL PRIMARY KEY);
INSERT #LegacyNotices SELECT n.Id FROM dbo.Notices n WHERE n.ReferenceType LIKE 'Companion%' OR EXISTS(SELECT 1 FROM #RetiredNoticeTypes t WHERE t.Id=n.NoticeTypeId);
INSERT LegacyCompanionArchive.Resolution(SourceTable,SourceId,Decision)
SELECT 'Notices',Id,'Legacy notice archived in place with read history retained; inaccessible NavigationUrl cleared' FROM #LegacyNotices;
UPDATE n SET ArchivedAtUtc=COALESCE(n.ArchivedAtUtc,SYSUTCDATETIME()),NavigationUrl=N'' FROM dbo.Notices n JOIN #LegacyNotices l ON l.Id=n.Id;
UPDATE n SET Url=NULL,Status=CASE WHEN n.IsSend=0 AND n.Status IS NULL THEN CONVERT(bit,0) ELSE n.Status END,
 StatusText=CASE WHEN n.IsSend=0 AND n.Status IS NULL THEN N'RetiredLegacyCompanion' ELSE n.StatusText END,
 NextAttemptDate=CASE WHEN n.IsSend=0 AND n.Status IS NULL THEN NULL ELSE n.NextAttemptDate END
FROM dbo.PushNotifications n JOIN #LegacyNotices l ON l.Id=n.NoticeId;

CREATE TABLE #NoticeUrlChanges(Id bigint NOT NULL PRIMARY KEY,NewUrl nvarchar(max) NOT NULL);
INSERT #NoticeUrlChanges
SELECT n.Id,CASE
 WHEN n.ReferenceType IN('Clinic','Coach','Groomer','School') AND n.ReferenceId>0
 THEN CONCAT('/admin/',LOWER(n.ReferenceType),'/detail-',n.ReferenceId)
 WHEN n.ReferenceType IN('VenueService','ConsultationPackage') AND LOWER(meta.VenueKind) IN('clinic','coach','groomer') AND TRY_CONVERT(bigint,meta.VenueId)>0
 THEN CONCAT('/admin/',LOWER(meta.VenueKind),'/detail-',CONVERT(nvarchar(30),TRY_CONVERT(bigint,meta.VenueId)))
 ELSE m.NewTemplate END
FROM dbo.Notices n JOIN dbo.NoticeTypes t ON t.Id=n.NoticeTypeId JOIN #NoticeUrlMap m ON m.Label=t.Label
OUTER APPLY(SELECT JSON_VALUE(CASE WHEN ISJSON(n.MetadataJson)=1 THEN n.MetadataJson END,'$.venueKind') VenueKind,JSON_VALUE(CASE WHEN ISJSON(n.MetadataJson)=1 THEN n.MetadataJson END,'$.venueId') VenueId)meta
WHERE n.NavigationUrl LIKE '/admin/companion%' AND NOT EXISTS(SELECT 1 FROM #LegacyNotices l WHERE l.Id=n.Id);
INSERT LegacyCompanionArchive.Resolution(SourceTable,SourceId,DestinationTable,DestinationId,Decision)
SELECT 'Notices',n.Id,'Notices',n.Id,CONCAT('Modern notice navigation replaced, preserving lifecycle/read history: ',c.NewUrl)
FROM dbo.Notices n JOIN #NoticeUrlChanges c ON c.Id=n.Id;
UPDATE n SET NavigationUrl=c.NewUrl FROM dbo.Notices n JOIN #NoticeUrlChanges c ON c.Id=n.Id;

-- A notice's already-materialized push or URL token follows the same verified
-- modern notice destination. This also covers queued generic notice patterns.
CREATE TABLE #NoticePushUrlChanges(Id bigint NOT NULL PRIMARY KEY,NewUrl nvarchar(max) NOT NULL);
INSERT #NoticePushUrlChanges
SELECT n.Id,notice.NavigationUrl FROM dbo.PushNotifications n JOIN dbo.Notices notice ON notice.Id=n.NoticeId
JOIN dbo.NoticeTypes t ON t.Id=notice.NoticeTypeId JOIN #NoticeUrlMap m ON m.Label=t.Label
WHERE (n.Url LIKE '%/admin/companion%' OR n.Token5 LIKE '%/admin/companion%')
 AND notice.NavigationUrl IS NOT NULL AND notice.NavigationUrl NOT LIKE '%/admin/companion%'
 AND NOT EXISTS(SELECT 1 FROM #LegacyNotices l WHERE l.Id=notice.Id);
INSERT LegacyCompanionArchive.Resolution(SourceTable,SourceId,DestinationTable,DestinationId,Decision)
SELECT 'PushNotifications',Id,'PushNotifications',Id,CONCAT('Modern notice-linked push navigation/token replaced: ',NewUrl) FROM #NoticePushUrlChanges;
UPDATE n SET Url=CASE WHEN n.Url LIKE '%/admin/companion%' THEN c.NewUrl ELSE n.Url END,
 Token5=CASE WHEN n.Token5 LIKE '%/admin/companion%' THEN c.NewUrl ELSE n.Token5 END
FROM dbo.PushNotifications n JOIN #NoticePushUrlChanges c ON c.Id=n.Id;

-- Time-change notifications store their URL both in Url and the rendered Token3.
-- The reviewed owner destinations are lists/hubs rather than invented details.
CREATE TABLE #TimeChangePushUrlChanges(Id bigint NOT NULL PRIMARY KEY,NewUrl nvarchar(1000) NOT NULL);
INSERT #TimeChangePushUrlChanges
SELECT n.Id,CASE WHEN n.Token4 LIKE 'pansion:%' THEN N'/pansionProfile/pansionReserve' ELSE N'/providers' END
FROM dbo.PushNotifications n JOIN dbo.PushPatterns p ON p.Id=n.PushPatternId JOIN dbo.PushTypes t ON t.Id=p.PushTypeId
WHERE t.Label='PushReserveTimeChange'
 AND ((n.Token4 LIKE 'pansion:%' AND (n.Url LIKE '/companionProfile/pansionReserve%' OR n.Token3 LIKE '/companionProfile/pansionReserve%'))
 OR (n.Token4 LIKE 'school:%' AND (n.Url=N'/companionProfile?kind=school' OR n.Token3=N'/companionProfile?kind=school')));
INSERT LegacyCompanionArchive.Resolution(SourceTable,SourceId,DestinationTable,DestinationId,Decision)
SELECT 'PushNotifications',Id,'PushNotifications',Id,CONCAT('Modern time-change owner navigation/token replaced without changing offer/queue state: ',NewUrl) FROM #TimeChangePushUrlChanges;
UPDATE n SET Url=c.NewUrl,Token3=c.NewUrl FROM dbo.PushNotifications n JOIN #TimeChangePushUrlChanges c ON c.Id=n.Id;

-- An unrecognized old route on any active modern template or retained inbox
-- row is a release blocker. Queued modern work is never silently cancelled.
IF EXISTS(SELECT 1 FROM dbo.PushPatterns p WHERE p.IsActive=1 AND (p.Url LIKE '%/companionProfile%' OR p.Url LIKE '%/companion-chat%' OR p.Url LIKE '%/admin/companion%' OR p.Url LIKE '%reviewType=companion%'))
 OR EXISTS(SELECT 1 FROM dbo.PushNotifications n WHERE n.Url LIKE '%/companionProfile%' OR n.Url LIKE '%/companion-chat%' OR n.Url LIKE '%/admin/companion%' OR n.Url LIKE '%reviewType=companion%')
 OR EXISTS(SELECT 1 FROM dbo.NoticeTypes t WHERE t.IsActive=1 AND t.NavigationTemplate LIKE '%/admin/companion%')
 OR EXISTS(SELECT 1 FROM dbo.Notices n WHERE n.NavigationUrl LIKE '%/admin/companion%')
    THROW 51000,'An unmapped persisted legacy notification URL requires explicit modern navigation review.',1;
IF EXISTS(SELECT 1 FROM dbo.PushNotifications n JOIN dbo.PushPatterns p ON p.Id=n.PushPatternId
 CROSS APPLY(VALUES(N'{0}',n.Token1),(N'{1}',n.Token2),(N'{2}',n.Token3),(N'{3}',n.Token4),(N'{4}',n.Token5))urlToken(Placeholder,Value)
 WHERE n.IsSend=0 AND n.Status IS NULL AND p.IsActive=1 AND CHARINDEX(urlToken.Placeholder,p.Url)>0
 AND (urlToken.Value LIKE '%/companionProfile%' OR urlToken.Value LIKE '%/companion-chat%' OR urlToken.Value LIKE '%/admin/companion%' OR urlToken.Value LIKE '%reviewType=companion%'))
    THROW 51000,'A queued modern push would render an unmapped legacy URL token; explicit conversion is required.',1;

-- Retain promised modern campaign benefits. These catalog names have reviewed,
-- explicit meanings although the old catalog stored all their targets as Global.
IF EXISTS(SELECT 1 FROM dbo.ClubRewardRedemptions r JOIN dbo.ClubRewardTemplates t ON t.Id=r.RewardTemplateId
 WHERE r.Status=1 AND r.ExpiresAt>SYSDATETIMEOFFSET() AND (t.ApplicationMethod=2 OR EXISTS(SELECT 1 FROM dbo.ClubRewardTargets x WHERE x.RewardTemplateId=t.Id AND x.TargetType IN(5,7))))
    THROW 51000, 'A claimed live reward uses old method/target semantics; explicitly convert its issued coupon or credit first.', 1;
CREATE TABLE #ModernRewardMethods(Name nvarchar(200) NOT NULL PRIMARY KEY,ApplicationMethod int NOT NULL,AllowedTargetType int NOT NULL);
INSERT #ModernRewardMethods VALUES(N'club-public-clinic-discount-100k',6,14),
(N'club-public-grooming-discount-80k',5,13),(N'club-public-school-discount-100k',8,12),
(N'club-public-online-service-credit-60k',9,1);
IF EXISTS(SELECT 1 FROM dbo.ClubRewardTemplates t JOIN #ModernRewardMethods m ON m.Name=t.Name JOIN dbo.ClubRewardTargets x ON x.RewardTemplateId=t.Id WHERE t.ApplicationMethod=2 AND x.TargetType NOT IN(1,m.AllowedTargetType))
    THROW 51000, 'A reviewed modern campaign now has contradictory targets; resolve its method explicitly.', 1;
INSERT LegacyCompanionArchive.Resolution(SourceTable,SourceId,DestinationTable,DestinationId,Decision)
SELECT 'ClubRewardTemplates',t.Id,'ClubRewardTemplates',t.Id,CONCAT('Modern campaign method converted from 2 to ',m.ApplicationMethod,'; offers, prices, dates, targets and activation retained')
FROM dbo.ClubRewardTemplates t JOIN #ModernRewardMethods m ON m.Name=t.Name WHERE t.ApplicationMethod=2;
UPDATE t SET ApplicationMethod=m.ApplicationMethod,UpdateDate=SYSUTCDATETIME() FROM dbo.ClubRewardTemplates t JOIN #ModernRewardMethods m ON m.Name=t.Name WHERE t.ApplicationMethod=2;

-- Other templates can be inferred only from one unambiguous modern venue kind.
CREATE TABLE #InferredRewardMethods(Id bigint NOT NULL PRIMARY KEY,ResolvedMethod int NOT NULL);
INSERT #InferredRewardMethods
    SELECT t.Id,MIN(CASE x.TargetType WHEN 8 THEN 3 WHEN 12 THEN 8 WHEN 13 THEN 5 WHEN 14 THEN 6 WHEN 15 THEN 7 END)
    FROM dbo.ClubRewardTemplates t JOIN dbo.ClubRewardTargets x ON x.RewardTemplateId=t.Id
    WHERE t.ApplicationMethod=2
    GROUP BY t.Id HAVING SUM(CASE WHEN x.TargetType NOT IN(1,8,12,13,14,15) THEN 1 ELSE 0 END)=0
      AND COUNT(DISTINCT CASE WHEN x.TargetType<>1 THEN x.TargetType END)=1;
INSERT LegacyCompanionArchive.Resolution(SourceTable,SourceId,DestinationTable,DestinationId,Decision)
SELECT 'ClubRewardTemplates',Id,'ClubRewardTemplates',Id,CONCAT('Modern campaign method inferred from its unique venue target kind: ',ResolvedMethod) FROM #InferredRewardMethods;
UPDATE t SET ApplicationMethod=i.ResolvedMethod,UpdateDate=SYSUTCDATETIME() FROM dbo.ClubRewardTemplates t JOIN #InferredRewardMethods i ON i.Id=t.Id;
CREATE TABLE #ObsoleteRewardTemplates(Id bigint NOT NULL PRIMARY KEY);
INSERT #ObsoleteRewardTemplates SELECT t.Id FROM dbo.ClubRewardTemplates t
WHERE t.ApplicationMethod=2 OR EXISTS(SELECT 1 FROM dbo.ClubRewardTargets x WHERE x.RewardTemplateId=t.Id AND x.TargetType IN(5,7));
IF EXISTS(SELECT 1 FROM dbo.ClubRewardRedemptions r JOIN #ObsoleteRewardTemplates o ON o.Id=r.RewardTemplateId WHERE r.Status=1 AND r.ExpiresAt>SYSDATETIMEOFFSET())
 OR EXISTS(SELECT 1 FROM dbo.ClubPromotionalWalletCredits WHERE ServiceScopeType IN(5,7) AND Status=1 AND RemainingAmount>0 AND ExpiresAt>SYSDATETIMEOFFSET())
 OR EXISTS(SELECT 1 FROM dbo.ClubOrderPointSnapshots WHERE SourceType=2 AND Reversed=0 AND ((Awarded=0 AND PointsToEarn>0) OR (ReferralProcessed=0 AND ReferrerUserId IS NOT NULL)))
    THROW 51000, 'A claimed legacy reward/credit or pending point entitlement requires explicit modern conversion.', 1;
IF EXISTS(SELECT 1 FROM dbo.ClubRewardOffers o JOIN #ObsoleteRewardTemplates t ON t.Id=o.RewardTemplateId JOIN dbo.ClubRewardTemplates template ON template.Id=t.Id WHERE o.Status IN(1,2) AND o.ExpiresAt>SYSDATETIMEOFFSET() AND template.Name<>N'club-companion-reservation-fixed-50000')
    THROW 51000, 'Unexpired offers for an unreviewed legacy reward campaign require explicit disposition.', 1;
INSERT LegacyCompanionArchive.Resolution(SourceTable,SourceId,Decision)
SELECT 'ClubRewardTemplates',Id,'Obsolete legacy-only template deactivated; complete original retained in typed archive' FROM #ObsoleteRewardTemplates;
UPDATE t SET Active=0,IsAutomationAllowed=0,IsManualAllowed=0,UpdateDate=SYSUTCDATETIME() FROM dbo.ClubRewardTemplates t JOIN #ObsoleteRewardTemplates o ON o.Id=t.Id;
INSERT LegacyCompanionArchive.Resolution(SourceTable,SourceId,Decision)
SELECT 'ClubRewardOffers',o.Id,'User-authorized cancellation of unredeemed legacy-only offer, including unexpired offers; full original history retained in typed archive' FROM dbo.ClubRewardOffers o JOIN #ObsoleteRewardTemplates t ON t.Id=o.RewardTemplateId WHERE o.Status IN(1,2);
UPDATE o SET Status=6,UpdateDate=SYSUTCDATETIME() FROM dbo.ClubRewardOffers o JOIN #ObsoleteRewardTemplates t ON t.Id=o.RewardTemplateId WHERE o.Status IN(1,2);
UPDATE dbo.ClubPointRules SET Active=0,UpdateDate=SYSUTCDATETIME() WHERE EventType=2;
-- Historical point/cost/credit usage records retain their original numeric values.
GO

-- Remove only FK/check/default/index dependencies of retired tables/columns.
-- Unknown external FKs are stopped before any DROP (archive is not a substitute
-- for migrating an unreviewed relationship).
-- Only the two exact-hash-reviewed legacy rating procedures are retired here.
-- Triggers attached to retired tables disappear with their parent table; their
-- original DDL/options/permissions are already retained in ModuleDefinitions.
DECLARE @retiredProcedure nvarchar(776),@dropProcedureSql nvarchar(max);
DECLARE retired_procedure_cursor CURSOR LOCAL FAST_FORWARD FOR
 SELECT QUOTENAME(SourceSchema)+N'.'+QUOTENAME(SourceName)
 FROM LegacyCompanionArchive.ModuleDefinitions WHERE Disposition='Retire' AND ObjectType='P';
OPEN retired_procedure_cursor;
FETCH NEXT FROM retired_procedure_cursor INTO @retiredProcedure;
WHILE @@FETCH_STATUS=0
BEGIN
 SET @dropProcedureSql=N'DROP PROCEDURE '+@retiredProcedure+N';';
 EXEC sys.sp_executesql @dropProcedureSql;
 FETCH NEXT FROM retired_procedure_cursor INTO @retiredProcedure;
END;
CLOSE retired_procedure_cursor;
DEALLOCATE retired_procedure_cursor;
IF EXISTS(SELECT 1 FROM sys.foreign_keys fk JOIN sys.tables rt ON rt.object_id=fk.referenced_object_id JOIN #Retired r ON r.TableName=rt.name
    JOIN sys.tables pt ON pt.object_id=fk.parent_object_id
    WHERE NOT EXISTS(SELECT 1 FROM #Retired x WHERE x.TableName=pt.name)
    AND NOT EXISTS(SELECT 1 FROM sys.foreign_key_columns fkc JOIN sys.columns c ON c.object_id=fkc.parent_object_id AND c.column_id=fkc.parent_column_id JOIN #RemovedColumns d ON d.TableName=pt.name AND d.ColumnName=c.name WHERE fkc.constraint_object_id=fk.object_id))
    THROW 51000, 'An unreviewed external FK points to a retiring table.', 1;
DECLARE @sql nvarchar(max)=N'';
SELECT @sql+=N'ALTER TABLE '+QUOTENAME(OBJECT_SCHEMA_NAME(fk.parent_object_id))+N'.'+QUOTENAME(OBJECT_NAME(fk.parent_object_id))+N' DROP CONSTRAINT '+QUOTENAME(fk.name)+N';'
FROM sys.foreign_keys fk WHERE
 EXISTS(SELECT 1 FROM #Retired r WHERE OBJECT_ID(N'dbo.'+QUOTENAME(r.TableName)) IN(fk.parent_object_id,fk.referenced_object_id))
 OR EXISTS(SELECT 1 FROM sys.foreign_key_columns fkc JOIN sys.columns c ON c.object_id=fkc.parent_object_id AND c.column_id=fkc.parent_column_id JOIN #RemovedColumns d ON OBJECT_ID(N'dbo.'+QUOTENAME(d.TableName))=c.object_id AND d.ColumnName=c.name WHERE fkc.constraint_object_id=fk.object_id);
EXEC sys.sp_executesql @sql;
SET @sql=N'';
SELECT @sql+=N'ALTER TABLE dbo.'+QUOTENAME(t.name)+N' DROP CONSTRAINT '+QUOTENAME(cc.name)+N';' FROM sys.check_constraints cc JOIN sys.tables t ON t.object_id=cc.parent_object_id WHERE EXISTS(SELECT 1 FROM #RemovedColumns d WHERE d.TableName=t.name AND CHARINDEX(QUOTENAME(d.ColumnName),cc.definition)>0);
SELECT @sql+=N'ALTER TABLE dbo.'+QUOTENAME(t.name)+N' DROP CONSTRAINT '+QUOTENAME(dc.name)+N';' FROM sys.default_constraints dc JOIN sys.tables t ON t.object_id=dc.parent_object_id JOIN sys.columns c ON c.object_id=dc.parent_object_id AND c.column_id=dc.parent_column_id JOIN #RemovedColumns d ON d.TableName=t.name AND d.ColumnName=c.name;
EXEC sys.sp_executesql @sql;
SET @sql=N'';
SELECT @sql+=N'DROP INDEX '+QUOTENAME(i.name)+N' ON dbo.'+QUOTENAME(t.name)+N';' FROM sys.indexes i JOIN sys.tables t ON t.object_id=i.object_id WHERE i.is_primary_key=0 AND i.is_unique_constraint=0 AND EXISTS(SELECT 1 FROM sys.index_columns ic JOIN sys.columns c ON c.object_id=ic.object_id AND c.column_id=ic.column_id JOIN #RemovedColumns d ON d.TableName=t.name AND d.ColumnName=c.name WHERE ic.object_id=i.object_id AND ic.index_id=i.index_id);
EXEC sys.sp_executesql @sql;
SET @sql=N'';
SELECT @sql+=N'ALTER TABLE dbo.'+QUOTENAME(TableName)+N' DROP COLUMN '+QUOTENAME(ColumnName)+N';' FROM #RemovedColumns;
EXEC sys.sp_executesql @sql;
SET @sql=N'';
SELECT @sql+=N'DROP TABLE dbo.'+QUOTENAME(TableName)+N';' FROM #Retired;
EXEC sys.sp_executesql @sql;
EXEC sys.sp_rename N'dbo.SettlementCompanions',N'SettlementReservations';
-- Keep EF's conventional names aligned with the renamed live table so a later
-- migration can address its constraints and indexes without guessing old names.
DECLARE @oldName sysname,@newName sysname,@qualified nvarchar(776);
DECLARE constraint_cursor CURSOR LOCAL FAST_FORWARD FOR SELECT name,REPLACE(name,'SettlementCompanions','SettlementReservations') FROM sys.objects WHERE parent_object_id=OBJECT_ID(N'dbo.SettlementReservations') AND name LIKE '%SettlementCompanions%';
OPEN constraint_cursor;
FETCH NEXT FROM constraint_cursor INTO @oldName,@newName;
WHILE @@FETCH_STATUS=0
BEGIN
    SET @qualified=N'dbo.'+QUOTENAME(@oldName);
    EXEC sys.sp_rename @qualified,@newName,N'OBJECT';
    FETCH NEXT FROM constraint_cursor INTO @oldName,@newName;
END;
CLOSE constraint_cursor;
DEALLOCATE constraint_cursor;
DECLARE index_cursor CURSOR LOCAL FAST_FORWARD FOR SELECT name,REPLACE(name,'SettlementCompanions','SettlementReservations') FROM sys.indexes WHERE object_id=OBJECT_ID(N'dbo.SettlementReservations') AND name LIKE '%SettlementCompanions%';
OPEN index_cursor;
FETCH NEXT FROM index_cursor INTO @oldName,@newName;
WHILE @@FETCH_STATUS=0
BEGIN
    SET @qualified=N'dbo.SettlementReservations.'+QUOTENAME(@oldName);
    EXEC sys.sp_rename @qualified,@newName,N'INDEX';
    FETCH NEXT FROM index_cursor INTO @oldName,@newName;
END;
CLOSE index_cursor;
DEALLOCATE index_cursor;
EXEC sys.sp_rename N'dbo.PansionReserves.CompanionShare',N'ProviderShare',N'COLUMN';
EXEC sys.sp_rename N'dbo.SchoolReserves.CompanionShare',N'ProviderShare',N'COLUMN';
EXEC sys.sp_rename N'dbo.ConsultationPurchases.CompanionShare',N'ProviderShare',N'COLUMN';
GO

-- Preserve the three reviewed analytics views, including object IDs, grants,
-- output names/order/types and all unrelated modern branches/classifications.
-- Payments.ForCompanionReserve intentionally remains an obsolete false report
-- column: the earlier transaction guards proved there are no legacy payments.
-- It must not silently acquire a new meaning for external analytics consumers.
DECLARE @moduleObjectId int,@moduleDdl nvarchar(max),@oldExpression nvarchar(200),@newExpression nvarchar(200),@moduleOptions nvarchar(max),@ansi bit,@quoted bit,@beforeColumns nvarchar(max),@afterColumns nvarchar(max);
DECLARE patch_view_cursor CURSOR LOCAL FAST_FORWARD FOR
 SELECT a.ObjectId,a.Definition,r.OldExpression,r.NewExpression,a.UsesAnsiNulls,a.UsesQuotedIdentifier,a.OutputColumnsJson
 FROM LegacyCompanionArchive.ModuleDefinitions a JOIN #ReviewedModules r ON r.SourceSchema=a.SourceSchema AND r.SourceName=a.SourceName WHERE a.Disposition='PatchView';
OPEN patch_view_cursor;
FETCH NEXT FROM patch_view_cursor INTO @moduleObjectId,@moduleDdl,@oldExpression,@newExpression,@ansi,@quoted,@beforeColumns;
WHILE @@FETCH_STATUS=0
BEGIN
 IF (DATALENGTH(@moduleDdl)-DATALENGTH(REPLACE(@moduleDdl,@oldExpression,N'')))<>DATALENGTH(@oldExpression)
  OR (DATALENGTH(@moduleDdl)-DATALENGTH(REPLACE(@moduleDdl,N'CREATE   VIEW',N'')))<>DATALENGTH(N'CREATE   VIEW')
  THROW 51000,'A reviewed view no longer has exactly one expected expression/header; no broad rewrite is allowed.',1;
 SET @moduleDdl=REPLACE(REPLACE(@moduleDdl,@oldExpression,@newExpression),N'CREATE   VIEW',N'ALTER VIEW');
 SET @moduleOptions=N'SET ANSI_NULLS '+CASE WHEN @ansi=1 THEN N'ON' ELSE N'OFF' END+N'; SET QUOTED_IDENTIFIER '+CASE WHEN @quoted=1 THEN N'ON' ELSE N'OFF' END+N'; EXEC sys.sp_executesql @viewSql;';
 EXEC sys.sp_executesql @moduleOptions,N'@viewSql nvarchar(max)',@viewSql=@moduleDdl;
 SET @afterColumns=COALESCE((SELECT c.column_id,c.name,c.system_type_id,c.max_length,c.precision,c.scale,c.is_nullable FROM sys.columns c WHERE c.object_id=@moduleObjectId ORDER BY c.column_id FOR JSON PATH),N'[]');
 IF @afterColumns<>@beforeColumns THROW 51000,'A reviewed analytics view changed its output contract; retirement rolled back.',1;
 INSERT LegacyCompanionArchive.Resolution(SourceTable,SourceId,DestinationTable,DestinationId,Decision)
 VALUES('SqlModules',@moduleObjectId,'SqlModules',@moduleObjectId,CONCAT('Preserved analytics view contract; exact expression replacement: ',@oldExpression,N' -> ',@newExpression));
 FETCH NEXT FROM patch_view_cursor INTO @moduleObjectId,@moduleDdl,@oldExpression,@newExpression,@ansi,@quoted,@beforeColumns;
END;
CLOSE patch_view_cursor;
DEALLOCATE patch_view_cursor;
IF EXISTS(SELECT 1 FROM LegacyCompanionArchive.ModuleDefinitions a WHERE a.Disposition='Retire' AND EXISTS(SELECT 1 FROM sys.objects o WHERE o.object_id=a.ObjectId))
 THROW 51000,'An archived retired SQL module unexpectedly survived its parent/procedure retirement.',1;
IF EXISTS(SELECT 1 FROM sys.sql_modules m JOIN sys.objects o ON o.object_id=m.object_id WHERE o.is_ms_shipped=0
 AND EXISTS(SELECT 1 FROM #ModuleHazardIdentifiers h WHERE PATINDEX(N'%[^A-Za-z0-9_]'+h.Name+N'[^A-Za-z0-9_]%',N' '+m.definition+N' ' COLLATE Latin1_General_100_CI_AS)>0))
 THROW 51000,'A surviving SQL module still references a retired table/column after conversion.',1;
GO

ALTER TABLE dbo.Pansions WITH CHECK ADD CONSTRAINT CK_Pansions_Owner CHECK(ProviderId IS NOT NULL);
ALTER TABLE dbo.Schools WITH CHECK ADD CONSTRAINT CK_Schools_Owner CHECK(ProviderId IS NOT NULL);
ALTER TABLE dbo.ConsultationPackages WITH CHECK ADD CONSTRAINT CK_ConsultationPackages_Owner CHECK((CASE WHEN ProviderId IS NULL THEN 0 ELSE 1 END)+(CASE WHEN ClinicId IS NULL THEN 0 ELSE 1 END)+(CASE WHEN CoachId IS NULL THEN 0 ELSE 1 END)=1);
ALTER TABLE dbo.ConsultationAvailabilities WITH CHECK ADD CONSTRAINT CK_ConsultationAvailabilities_Owner CHECK((CASE WHEN ProviderId IS NULL THEN 0 ELSE 1 END)+(CASE WHEN ClinicId IS NULL THEN 0 ELSE 1 END)+(CASE WHEN CoachId IS NULL THEN 0 ELSE 1 END)=1);
ALTER TABLE dbo.ConsultationPurchases WITH CHECK ADD CONSTRAINT CK_ConsultationPurchases_Owner CHECK((CASE WHEN ProviderId IS NULL THEN 0 ELSE 1 END)+(CASE WHEN ClinicId IS NULL THEN 0 ELSE 1 END)+(CASE WHEN CoachId IS NULL THEN 0 ELSE 1 END)=1);
ALTER TABLE dbo.ConsultationPackages ADD CONSTRAINT FK_ConsultationPackages_Providers_ProviderId FOREIGN KEY(ProviderId) REFERENCES dbo.Providers(Id);
ALTER TABLE dbo.ConsultationAvailabilities ADD CONSTRAINT FK_ConsultationAvailabilities_Providers_ProviderId FOREIGN KEY(ProviderId) REFERENCES dbo.Providers(Id);
ALTER TABLE dbo.ConsultationPurchases ADD CONSTRAINT FK_ConsultationPurchases_Providers_ProviderId FOREIGN KEY(ProviderId) REFERENCES dbo.Providers(Id);
CREATE INDEX IX_ConsultationPackages_ProviderId_ChannelId ON dbo.ConsultationPackages(ProviderId,ChannelId);
CREATE INDEX IX_ConsultationAvailabilities_ProviderId_WeekDayId ON dbo.ConsultationAvailabilities(ProviderId,WeekDayId);
CREATE INDEX IX_ConsultationPurchases_ProviderId_Status ON dbo.ConsultationPurchases(ProviderId,Status);
CREATE INDEX IX_ConsultationPurchases_ProviderId_ScheduledStart ON dbo.ConsultationPurchases(ProviderId,ScheduledStart);
CREATE INDEX IX_Users_RegistrationReferralSource_ReferredByUserId_ReferredByClinicId_ReferredByStoreId ON dbo.Users(RegistrationReferralSource,ReferredByUserId,ReferredByClinicId,ReferredByStoreId);
CREATE INDEX IX_Users_ReferredByClinicId ON dbo.Users(ReferredByClinicId);
ALTER TABLE dbo.Users ADD CONSTRAINT FK_Users_Clinics_ReferredByClinicId FOREIGN KEY(ReferredByClinicId) REFERENCES dbo.Clinics(Id);
ALTER TABLE dbo.StoryItems ADD CONSTRAINT FK_StoryItems_Clinics_ClinicId FOREIGN KEY(ClinicId) REFERENCES dbo.Clinics(Id);
ALTER TABLE dbo.StoryItems ADD CONSTRAINT FK_StoryItems_Coaches_CoachId FOREIGN KEY(CoachId) REFERENCES dbo.Coaches(Id);
ALTER TABLE dbo.StoryItems ADD CONSTRAINT FK_StoryItems_Groomers_GroomerId FOREIGN KEY(GroomerId) REFERENCES dbo.Groomers(Id);
ALTER TABLE dbo.StoryItems ADD CONSTRAINT FK_StoryItems_Schools_SchoolId FOREIGN KEY(SchoolId) REFERENCES dbo.Schools(Id);
ALTER TABLE dbo.StoryItems ADD CONSTRAINT FK_StoryItems_Providers_ProviderId FOREIGN KEY(ProviderId) REFERENCES dbo.Providers(Id);
CREATE INDEX IX_StoryItems_ClinicId ON dbo.StoryItems(ClinicId);
CREATE INDEX IX_StoryItems_CoachId ON dbo.StoryItems(CoachId);
CREATE INDEX IX_StoryItems_GroomerId ON dbo.StoryItems(GroomerId);
CREATE INDEX IX_StoryItems_SchoolId ON dbo.StoryItems(SchoolId);
CREATE INDEX IX_StoryItems_ProviderId ON dbo.StoryItems(ProviderId);
-- SQL Server default FK action is NO ACTION; preserve modern settlement joins.
IF EXISTS(SELECT 1 FROM LegacyCompanionArchive.Manifest WHERE SourceRows<>ArchivedRows)
    THROW 51000, 'Archive manifest is inconsistent.', 1;
IF (SELECT COUNT_BIG(*) FROM dbo.SettlementReservations)<>(SELECT SourceRows FROM LegacyCompanionArchive.Manifest WHERE SourceTable='SettlementCompanions')
    THROW 51000, 'Modern settlement reservation rows were lost.', 1;
INSERT LegacyCompanionArchive.Resolution(SourceTable,SourceId,Decision) VALUES('Migration',0,'Retirement completed transactionally; all source copies and mapping decisions retained');
