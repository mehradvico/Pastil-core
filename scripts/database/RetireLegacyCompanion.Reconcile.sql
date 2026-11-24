-- Read-only, user-run checks AFTER retirement; never invokes migration SQL.
SELECT SourceSchema,SourceTable,SourceRows,ArchivedRows,CapturedAtUtc
FROM LegacyCompanionArchive.Manifest ORDER BY SourceTable;

SELECT * FROM LegacyCompanionArchive.Manifest WHERE SourceRows<>ArchivedRows;

-- Report only module retirement/contract mismatches. Original definitions and
-- options are retained in ModuleDefinitions; ALTER preserves IDs and grants.
-- SQL Server stores the altered view header as CREATE VIEW in sys.sql_modules.
SELECT a.ObjectId,a.SourceName,a.Disposition
FROM LegacyCompanionArchive.ModuleDefinitions a
LEFT JOIN sys.sql_modules m ON m.object_id=a.ObjectId
WHERE (a.Disposition='Retire' AND EXISTS(SELECT 1 FROM sys.objects o WHERE o.object_id=a.ObjectId))
 OR (a.Disposition='PatchView' AND (m.object_id IS NULL
  OR m.uses_ansi_nulls<>a.UsesAnsiNulls OR m.uses_quoted_identifier<>a.UsesQuotedIdentifier OR m.is_schema_bound<>a.IsSchemaBound
  OR CONVERT(varbinary(max),REPLACE(m.definition,N'ALTER VIEW',N'CREATE VIEW'))<>CONVERT(varbinary(max),REPLACE(CASE a.SourceName
    WHEN 'Reserves' THEN REPLACE(a.Definition,N'r.CompanionShare',N'r.ProviderShare')
    WHEN 'Users' THEN REPLACE(a.Definition,N'u.ReferredByCompanionId',N'u.ReferredByClinicId')
    WHEN 'Payments' THEN REPLACE(a.Definition,N'p.CompanionReserveId IS NOT NULL',N'1 = 0')
    ELSE a.Definition END,N'CREATE   VIEW',N'CREATE VIEW'))
  OR a.OutputColumnsJson<>COALESCE((SELECT c.column_id,c.name,c.system_type_id,c.max_length,c.precision,c.scale,c.is_nullable FROM sys.columns c WHERE c.object_id=a.ObjectId ORDER BY c.column_id FOR JSON PATH),N'[]')));

-- Every retired row stays in a typed archive table, with its release row count.
DECLARE @table sysname,@expected bigint,@actual bigint,@sql nvarchar(max);
CREATE TABLE #ArchiveCountMismatches(TableName sysname,ExpectedRows bigint,ActualRows bigint);
DECLARE archive_check CURSOR LOCAL FAST_FORWARD FOR SELECT SourceTable,ArchivedRows FROM LegacyCompanionArchive.Manifest;
OPEN archive_check;
FETCH NEXT FROM archive_check INTO @table,@expected;
WHILE @@FETCH_STATUS=0
BEGIN
    SET @sql=N'SELECT @n=COUNT_BIG(*) FROM LegacyCompanionArchive.'+QUOTENAME(@table);
    EXEC sys.sp_executesql @sql,N'@n bigint OUTPUT',@actual OUTPUT;
    IF @actual<>@expected INSERT #ArchiveCountMismatches VALUES(@table,@expected,@actual);
    FETCH NEXT FROM archive_check INTO @table,@expected;
END;
CLOSE archive_check;
DEALLOCATE archive_check;
SELECT * FROM #ArchiveCountMismatches;
DROP TABLE #ArchiveCountMismatches;

-- Every mapped historical relationship has an explicit reviewable decision.
SELECT * FROM LegacyCompanionArchive.Resolution ORDER BY SourceTable,SourceId,Id;
SELECT c.Id MissingMembershipDecision FROM LegacyCompanionArchive.CompanionUsers c
WHERE NOT EXISTS(SELECT 1 FROM LegacyCompanionArchive.Resolution r WHERE r.SourceTable='CompanionUsers' AND r.SourceId=c.Id);
SELECT c.Id MissingExpertiseDecision FROM LegacyCompanionArchive.CompanionUserExpertises c
WHERE NOT EXISTS(SELECT 1 FROM LegacyCompanionArchive.Resolution r WHERE r.SourceTable='CompanionUserExpertises' AND r.SourceId=c.Id);

SELECT 'Clinic' Kind,u.Id,u.ClinicId VenueId,u.UserId,u.UserAccept,u.Active,u.Deleted,u.ExpertiseId FROM dbo.ClinicUsers u WHERE u.Id IN(3,4)
UNION ALL SELECT 'Coach',u.Id,u.CoachId,u.UserId,u.UserAccept,u.Active,u.Deleted,u.ExpertiseId FROM dbo.CoachUsers u WHERE u.Id IN(3,5)
UNION ALL SELECT 'Groomer',u.Id,u.GroomerId,u.UserId,u.UserAccept,u.Active,u.Deleted,u.ExpertiseId FROM dbo.GroomerUsers u WHERE u.Id=4;
SELECT * FROM dbo.ClinicUserExpertises WHERE ClinicUserId IN(3,4) ORDER BY ClinicUserId,ExpertiseId;
SELECT Id,CoachId,ClinicId,GroomerId,PansionId,SchoolId,StoreId,ProviderId FROM dbo.StoryItems WHERE Id=1;
SELECT Id,ProviderId FROM dbo.Pansions WHERE Id=7;

-- Unowned and multiply owned surviving modern records should never appear.
SELECT 'Packages' Kind,Id FROM dbo.ConsultationPackages WHERE (CASE WHEN ProviderId IS NULL THEN 0 ELSE 1 END)+(CASE WHEN ClinicId IS NULL THEN 0 ELSE 1 END)+(CASE WHEN CoachId IS NULL THEN 0 ELSE 1 END)<>1
UNION ALL SELECT 'Availabilities',Id FROM dbo.ConsultationAvailabilities WHERE (CASE WHEN ProviderId IS NULL THEN 0 ELSE 1 END)+(CASE WHEN ClinicId IS NULL THEN 0 ELSE 1 END)+(CASE WHEN CoachId IS NULL THEN 0 ELSE 1 END)<>1
UNION ALL SELECT 'Purchases',Id FROM dbo.ConsultationPurchases WHERE (CASE WHEN ProviderId IS NULL THEN 0 ELSE 1 END)+(CASE WHEN ClinicId IS NULL THEN 0 ELSE 1 END)+(CASE WHEN CoachId IS NULL THEN 0 ELSE 1 END)<>1;
SELECT 'Pansion' Kind,Id FROM dbo.Pansions WHERE ProviderId IS NULL UNION ALL SELECT 'School',Id FROM dbo.Schools WHERE ProviderId IS NULL;

-- A rename must retain every monetary amount and modern settlement link.
SELECT a.Id FROM LegacyCompanionArchive.PansionReserves a LEFT JOIN dbo.PansionReserves p ON p.Id=a.Id WHERE p.Id IS NULL OR p.ProviderShare<>a.CompanionShare;
SELECT a.Id FROM LegacyCompanionArchive.SchoolReserves a LEFT JOIN dbo.SchoolReserves p ON p.Id=a.Id WHERE p.Id IS NULL OR p.ProviderShare<>a.CompanionShare;
SELECT a.Id FROM LegacyCompanionArchive.ConsultationPurchases a LEFT JOIN dbo.ConsultationPurchases p ON p.Id=a.Id WHERE p.Id IS NULL OR p.ProviderShare<>a.CompanionShare;
-- Pansion 1 and its configuration/photo links were explicitly approved for
-- archive-only retention on 2026-11-24; they must not survive in live tables.
SELECT p.Id UnexpectedDiscardedPansion FROM dbo.Pansions p
JOIN LegacyCompanionArchive.Resolution r ON r.SourceTable='Pansions' AND r.SourceId=p.Id
WHERE r.Decision='User-approved deleted Pansion 1: ownerless deleted record retained in typed archive only';
SELECT p.Id UnexpectedDiscardedPansionPet FROM dbo.PansionPets p
JOIN LegacyCompanionArchive.Resolution r ON r.SourceTable='PansionPets' AND r.SourceId=p.Id
WHERE r.Decision='User-approved deleted Pansion 1: child relationship retained in typed archive only';
SELECT p.Id UnexpectedDiscardedPansionPicture FROM dbo.PansionPictures p
JOIN LegacyCompanionArchive.Resolution r ON r.SourceTable='PansionPictures' AND r.SourceId=p.Id
WHERE r.Decision='User-approved deleted Pansion 1: child relationship retained in typed archive only';
SELECT a.Id FROM LegacyCompanionArchive.SettlementCompanions a LEFT JOIN dbo.SettlementReservations r ON r.Id=a.Id
WHERE r.Id IS NULL OR ISNULL(a.PansionReserveId,-1)<>ISNULL(r.PansionReserveId,-1)
 OR ISNULL(a.SchoolReserveId,-1)<>ISNULL(r.SchoolReserveId,-1)
 OR ISNULL(a.ConsultationPurchaseId,-1)<>ISNULL(r.ConsultationPurchaseId,-1) OR a.SettlementId<>r.SettlementId;

SELECT t.name UnexpectedLegacyTable FROM sys.tables t JOIN sys.schemas s ON s.schema_id=t.schema_id WHERE s.name='dbo' AND t.name LIKE '%Companion%';
SELECT t.name,c.name UnexpectedLegacyColumn FROM sys.tables t JOIN sys.schemas s ON s.schema_id=t.schema_id JOIN sys.columns c ON c.object_id=t.object_id WHERE s.name='dbo' AND c.name LIKE '%Companion%';

-- Modern campaigns retain every offer, and the chosen legacy campaign retains
-- its archived history while unredeemed offers are explicitly cancelled.
SELECT t.Id,t.Name,t.ApplicationMethod,t.Active,t.IsAutomationAllowed,t.IsManualAllowed
FROM dbo.ClubRewardTemplates t WHERE t.Name IN(N'club-companion-reservation-fixed-50000',N'club-public-clinic-discount-100k',N'club-public-grooming-discount-80k',N'club-public-school-discount-100k',N'club-public-online-service-credit-60k');
SELECT a.Id FROM LegacyCompanionArchive.ClubRewardOffers a JOIN LegacyCompanionArchive.ClubRewardTemplates t ON t.Id=a.RewardTemplateId
LEFT JOIN dbo.ClubRewardOffers o ON o.Id=a.Id
WHERE t.Name IN(N'club-public-clinic-discount-100k',N'club-public-grooming-discount-80k',N'club-public-school-discount-100k',N'club-public-online-service-credit-60k')
AND (o.Id IS NULL OR o.Status<>a.Status OR o.PointCostSnapshot<>a.PointCostSnapshot OR o.ExpiresAt<>a.ExpiresAt);
SELECT a.Id FROM LegacyCompanionArchive.ClubRewardOffers a JOIN LegacyCompanionArchive.ClubRewardTemplates t ON t.Id=a.RewardTemplateId
LEFT JOIN dbo.ClubRewardOffers o ON o.Id=a.Id WHERE t.Name=N'club-companion-reservation-fixed-50000' AND a.Status IN(1,2) AND (o.Id IS NULL OR o.Status<>6);

IF OBJECT_ID(N'HangFire.Hash') IS NOT NULL
EXEC sys.sp_executesql N'SELECT [Key] UnexpectedOldRecurringIdentity FROM HangFire.Hash WHERE [Key] IN(''recurring-job:CompanionDebtAutoCollect'',''recurring-job:CompanionDebtReminders'');
SELECT Id,StateName FROM HangFire.Job WHERE StateName IN(''Enqueued'',''Processing'',''Scheduled'',''Awaiting'') AND (InvocationData LIKE ''%Companion%'' OR Arguments LIKE ''%Companion%'');';

-- Notification navigation should be reviewed before restarting send workers.
SELECT Id,Url FROM dbo.PushPatterns WHERE IsActive=1 AND (Url LIKE '%/companionProfile%' OR Url LIKE '%/companion-chat%' OR Url LIKE '%/admin/companion%' OR Url LIKE '%reviewType=companion%');
SELECT Id,Url FROM dbo.PushNotifications WHERE Url LIKE '%/companionProfile%' OR Url LIKE '%/companion-chat%' OR Url LIKE '%/admin/companion%' OR Url LIKE '%reviewType=companion%';
SELECT Id,NavigationTemplate FROM dbo.NoticeTypes WHERE IsActive=1 AND NavigationTemplate LIKE '%/admin/companion%';
SELECT Id,NavigationUrl FROM dbo.Notices WHERE NavigationUrl LIKE '%/admin/companion%';
SELECT n.Id,urlToken.Placeholder,urlToken.Value FROM dbo.PushNotifications n JOIN dbo.PushPatterns p ON p.Id=n.PushPatternId
CROSS APPLY(VALUES(N'{0}',n.Token1),(N'{1}',n.Token2),(N'{2}',n.Token3),(N'{3}',n.Token4),(N'{4}',n.Token5))urlToken(Placeholder,Value)
WHERE n.IsSend=0 AND n.Status IS NULL AND p.IsActive=1 AND CHARINDEX(urlToken.Placeholder,p.Url)>0
AND (urlToken.Value LIKE '%/companionProfile%' OR urlToken.Value LIKE '%/companion-chat%' OR urlToken.Value LIKE '%/admin/companion%' OR urlToken.Value LIKE '%reviewType=companion%');

SELECT oldNotice.Id FROM LegacyCompanionArchive.Notices oldNotice JOIN LegacyCompanionArchive.NoticeTypes oldType ON oldType.Id=oldNotice.NoticeTypeId
LEFT JOIN dbo.Notices n ON n.Id=oldNotice.Id
WHERE (oldNotice.ReferenceType LIKE 'Companion%' OR oldType.Label LIKE 'Companion%')
AND (n.Id IS NULL OR n.ArchivedAtUtc IS NULL OR n.NavigationUrl<>N'');
-- Modern push rows keep delivery status; URL repair must not consume the queue.
SELECT oldPush.Id FROM LegacyCompanionArchive.PushNotifications oldPush
JOIN LegacyCompanionArchive.PushPatterns oldPattern ON oldPattern.Id=oldPush.PushPatternId
JOIN LegacyCompanionArchive.PushTypes oldType ON oldType.Id=oldPattern.PushTypeId
LEFT JOIN dbo.PushNotifications n ON n.Id=oldPush.Id
WHERE (oldType.Label LIKE 'PushClinic%' OR oldType.Label LIKE 'PushCoach%' OR oldType.Label LIKE 'PushGroomer%' OR oldType.Label LIKE 'PushPansion%' OR oldType.Label='PushRegisterPansionCompanion')
AND (n.Id IS NULL OR n.IsSend<>oldPush.IsSend OR ISNULL(CONVERT(int,n.Status),-1)<>ISNULL(CONVERT(int,oldPush.Status),-1));
