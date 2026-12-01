-- Narrow initial provisioning, explicitly authorized for Admin role 2.
-- Existing target rows (including deleted rows or deliberately missing grants) are never changed.
-- Settings is shared by GET/PUT; PUT Settings MUST also require SuperAdminOnly.
-- Rule write action is deliberately absent. Case endpoints enforce assigned-admin access in application code.
SET NOCOUNT ON;
SET XACT_ABORT ON;
SET TRANSACTION ISOLATION LEVEL SERIALIZABLE;
BEGIN TRY
    BEGIN TRANSACTION;
    DECLARE @lockResult int;
    EXEC @lockResult=sys.sp_getapplock @Resource=N'Pastil.PermissionSync',
        @LockMode='Exclusive', @LockOwner='Transaction', @LockTimeout=30000;
    IF @lockResult < 0 THROW 51000, 'Permission synchronization lock failed.', 1;
    IF NOT EXISTS (SELECT 1 FROM dbo.Roles WHERE Id=2)
        THROW 51000, 'Expected Admin role 2 is missing.', 1;
    DECLARE @parentId bigint=(SELECT TOP(1) Id FROM dbo.Permissions
        WHERE Label=N'FinancialManagement' AND ParentId IS NULL AND Deleted=0 ORDER BY Id);
    IF @parentId IS NULL THROW 51000, 'Active financial management permission group is missing.', 1;

    DECLARE @desired TABLE ([Action] nvarchar(80) PRIMARY KEY, Name nvarchar(200), Priority int);
    INSERT @desired VALUES
        (N'Cases',N'پرونده‌های پیگیری رزرو',0),
        (N'Settings',N'مشاهده تنظیمات پیگیری رزرو',1),
        (N'Rules',N'مشاهده زمان‌بندی پیگیری رزرو',2),
        (N'Acknowledge',N'پذیرش پرونده پیگیری رزرو',3),
        (N'Resolve',N'بستن پرونده پیگیری رزرو',4);
    DECLARE @created TABLE (Id bigint PRIMARY KEY, [Action] nvarchar(80));
    INSERT dbo.Permissions (Name,Label,Area,Controller,[Action],IsMenu,Priority,ParentId,Deleted)
        OUTPUT inserted.Id,inserted.[Action] INTO @created
    SELECT d.Name,CASE WHEN d.[Action]=N'Cases' THEN N'ReservationAutomation' ELSE d.[Action]+N'ReservationAutomation' END,
        N'Admin',N'ReservationAutomation',d.[Action],
        CASE WHEN d.[Action]=N'Cases' THEN 1 ELSE 0 END,d.Priority,@parentId,0
    FROM @desired d
    WHERE NOT EXISTS (SELECT 1 FROM dbo.Permissions p
        WHERE LOWER(p.Area)=N'admin' AND LOWER(p.Controller)=N'reservationautomation' AND LOWER(p.[Action])=LOWER(d.[Action]));
    INSERT dbo.PermissionRole (PermissionsId,RolesId)
    SELECT c.Id,2 FROM @created c
    WHERE NOT EXISTS (SELECT 1 FROM dbo.PermissionRole existing WHERE existing.PermissionsId=c.Id AND existing.RolesId=2);

    -- No UPDATE, DELETE, reactivation, grants to existing targets, or grants for other controllers/roles.
    COMMIT TRANSACTION;
    SELECT p.Id,p.[Action],p.Deleted,
        CASE WHEN c.Id IS NOT NULL THEN N'created-and-granted'
            WHEN p.Deleted=1 THEN N'warning-existing-deleted-preserved'
            WHEN NOT EXISTS (SELECT 1 FROM dbo.PermissionRole pr WHERE pr.PermissionsId=p.Id AND pr.RolesId=2)
                THEN N'warning-existing-denied-preserved'
            ELSE N'existing-grant-preserved' END AS Receipt
    FROM dbo.Permissions p JOIN @desired d ON LOWER(d.[Action])=LOWER(p.[Action])
        LEFT JOIN @created c ON c.Id=p.Id
    WHERE LOWER(p.Area)=N'admin' AND LOWER(p.Controller)=N'reservationautomation'
    ORDER BY d.Priority,p.Id;
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
