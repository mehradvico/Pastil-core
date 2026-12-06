SET NOCOUNT ON;
SET XACT_ABORT ON;
SET LOCK_TIMEOUT 15000;

IF DB_NAME() <> N'pastil_db'
    THROW 51000, 'Expected the Pastil API database.', 1;

DECLARE @SettingLabel nvarchar(100) = N'ProviderShowcaseInitialRatings';
DECLARE @Payload nvarchar(max);
DECLARE @Existing nvarchar(max);

IF @Apply = 1
BEGIN
    BEGIN TRANSACTION;
    DECLARE @LockResult int;
    EXEC @LockResult = sp_getapplock @Resource = @SettingLabel,
        @LockMode = N'Exclusive', @LockOwner = N'Transaction', @LockTimeout = 15000;
    IF @LockResult < 0
        THROW 51001, 'Showcase ratings lock unavailable.', 1;
END;

;WITH Branches AS
(
    SELECT 6 AS Kind, Id, ProviderId, OwnerId, CreateDate AS BranchCreatedAt, RateAvg, RateCount
    FROM dbo.Clinics WHERE Active = 1 AND Approved = 1 AND Deleted = 0
    UNION ALL
    SELECT 5, Id, ProviderId, OwnerId, CreateDate, RateAvg, RateCount
    FROM dbo.Groomers WHERE Active = 1 AND Approved = 1 AND Deleted = 0
    UNION ALL
    SELECT 7, Id, ProviderId, OwnerId, CreateDate, RateAvg, RateCount
    FROM dbo.Coaches WHERE Active = 1 AND Approved = 1 AND Deleted = 0
    UNION ALL
    SELECT 3, Id, ProviderId, NULL, NULL, RateAvg, RateCount
    FROM dbo.Pansions WHERE Active = 1 AND Approve = 1 AND Deleted = 0
    UNION ALL
    SELECT 4, Id, ProviderId, NULL, NULL, RateAvg, RateCount
    FROM dbo.Schools WHERE Active = 1 AND Approve = 1 AND Deleted = 0 AND ShowToSite = 1
),
Identified AS
(
    SELECT b.*, ownerKey.UserId, CASE WHEN ownerKey.UserId IS NULL THEN b.ProviderId END AS ProviderOnlyId,
        COALESCE(NULLIF(p.CreateDate, '0001-01-01'), NULLIF(b.BranchCreatedAt, '0001-01-01')) AS JoinedAt
    FROM Branches b
    LEFT JOIN dbo.Providers p ON p.Id = b.ProviderId
    CROSS APPLY (SELECT COALESCE(p.UserId, CASE WHEN b.OwnerId > 0 THEN b.OwnerId END) AS UserId) ownerKey
    WHERE b.ProviderId > 0 OR b.OwnerId > 0
),
FirstBranch AS
(
    SELECT *, ROW_NUMBER() OVER (PARTITION BY Kind, UserId, ProviderOnlyId ORDER BY Id) AS branchRank
    FROM Identified
),
Limited AS
(
    SELECT *, ROW_NUMBER() OVER (PARTITION BY Kind
        ORDER BY CASE WHEN JoinedAt IS NULL THEN 1 ELSE 0 END, JoinedAt, Id) AS pageRank
    FROM FirstBranch WHERE branchRank = 1
),
Showcase AS
(
    SELECT *, ROW_NUMBER() OVER (PARTITION BY UserId, ProviderOnlyId
        ORDER BY CASE WHEN JoinedAt IS NULL THEN 1 ELSE 0 END, JoinedAt, Kind, Id) AS providerRank
    FROM Limited WHERE pageRank <= 30
),
Unrated AS
(
    SELECT Kind, Id, ROW_NUMBER() OVER (
        ORDER BY CASE WHEN JoinedAt IS NULL THEN 1 ELSE 0 END, JoinedAt, Kind, Id) AS position
    FROM Showcase WHERE providerRank = 1 AND RateCount = 0 AND RateAvg = 0
)
SELECT @Payload = (
    SELECT Kind AS kind, Id AS id, CAST(CASE WHEN position % 2 = 1 THEN 4.7 ELSE 4.6 END AS decimal(2,1)) AS rating
    FROM Unrated ORDER BY position FOR JSON PATH
);

DECLARE @Hash varchar(64) = CONVERT(varchar(64), HASHBYTES('SHA2_256', @Payload), 2);

IF @Apply = 1
BEGIN
    IF @ExpectedHash IS NULL OR @ExpectedHash <> @Hash
        THROW 51002, 'The selection changed since it was inspected.', 1;
    IF (SELECT COUNT(*) FROM dbo.AdminSettings WITH (UPDLOCK, HOLDLOCK) WHERE Label = @SettingLabel) > 1
        THROW 51003, 'More than one initial-ratings setting already exists.', 1;

    SELECT @Existing = Value FROM dbo.AdminSettings WITH (UPDLOCK, HOLDLOCK) WHERE Label = @SettingLabel;
    IF EXISTS (SELECT 1 FROM dbo.AdminSettings WHERE Label = @SettingLabel)
        AND (@Existing IS NULL OR @Existing <> @Payload)
        THROW 51004, 'An existing initial-ratings setting differs from the inspected selection.', 1;

    IF @Existing IS NULL AND @Payload <> N'[]'
        INSERT INTO dbo.AdminSettings (Name, Label, Value)
        VALUES (N'امتیاز اولیهٔ نمایندگی‌ها در پاستیل', @SettingLabel, @Payload);

    COMMIT TRANSACTION;
END;

SELECT @Hash AS SelectionHash,
    (SELECT COUNT(*) FROM OPENJSON(@Payload)) AS SelectedCount,
    (SELECT COUNT(*) FROM OPENJSON(@Payload) WITH (rating decimal(2,1)) WHERE rating = 4.7) AS Rating47,
    (SELECT COUNT(*) FROM OPENJSON(@Payload) WITH (rating decimal(2,1)) WHERE rating = 4.6) AS Rating46,
    (SELECT COUNT(*) FROM dbo.AdminSettings WHERE Label = @SettingLabel AND Value = @Payload) AS StoredMatches;
