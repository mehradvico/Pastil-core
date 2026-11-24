/* Pastil Club policy v1.0 (1405/08/26), integer toman.
   Idempotent catalog/rule alignment. Does not rewrite redeemed rewards or point balances.
   Included as a resource by the loyalty-policy migration; can also be run after that migration.
*/
SET NOCOUNT ON;
SET XACT_ABORT ON;
BEGIN TRANSACTION;
DECLARE @Now datetime2 = SYSUTCDATETIME();
DECLARE @Rules TABLE (EventType int, Name nvarchar(200), Points bigint, DailyLimit int, MonthlyLimit int, LifetimeLimit int, Active bit, Description nvarchar(1000));
INSERT INTO @Rules VALUES
(1,N'امتیاز ثابت سفارش محصول (جایگزین با امتیاز درصدی)',50,NULL,NULL,NULL,0,N'امتیاز سفارش از نرخ سطح هنگام پرداخت و فضای باقی‌مانده سقف محاسبه می‌شود.'),
(3,N'امتیاز ثابت رزرو پانسیون (جایگزین با امتیاز درصدی)',100,NULL,NULL,NULL,0,N'محاسبه از snapshot پرداخت، پس از تکمیل رزرو.'),
(4,N'تکمیل پروفایل پت دوم و سوم',30,NULL,NULL,2,1,N'پت اول فقط هدیه ثبت‌نام دارد؛ تکمیل هر یک از دو پت بعدی ۳۰ امتیاز.'),
(5,N'ثبت خاطره روزانه',5,1,20,NULL,1,N'متن حداقل ۲۰ کاراکتر؛ یک بار در روز و ۲۰ بار در ماه شمسی به وقت تهران.'),
(6,N'معرفی دوست؛ ۲٪ اولین سفارش',1000,5,20,NULL,1,N'۲٪ مبلغ پرداختی اولین سفارش تکمیل‌شده دوست تقسیم بر ارزش امتیاز؛ سقف ۱۰۰۰ امتیاز و حداقل سفارش ۵۰۰ هزار تومان. ثبت‌نام امتیاز ندارد.'),
(7,N'امتیاز ثبت‌نام دعوت‌شده (غیرفعال)',100,NULL,NULL,1,0,N'جایگزین با اعتبار خوش‌آمدگویی ۲۵۰ هزار تومانی پس از تکمیل اولین پروفایل پت.'),
(8,N'معرفی کسب‌وکار',1000,NULL,5,NULL,1,N'فقط پس از تأیید کسب‌وکار و تکمیل پنج سفارش؛ رویداد ثبت‌نام مجاز نیست.'),
(9,N'امتیاز ثابت رزرو آرایشگاه (جایگزین با امتیاز درصدی)',100,NULL,NULL,NULL,0,N'محاسبه از snapshot پرداخت، پس از تکمیل رزرو.'),
(10,N'امتیاز ثابت رزرو کلینیک (جایگزین با امتیاز درصدی)',100,NULL,NULL,NULL,0,N'محاسبه از snapshot پرداخت، پس از تکمیل رزرو.'),
(11,N'امتیاز ثابت رزرو مربی (جایگزین با امتیاز درصدی)',100,NULL,NULL,NULL,0,N'محاسبه از snapshot پرداخت، پس از تکمیل رزرو.');
UPDATE r SET Name=s.Name,PointAmount=s.Points,DailyLimit=s.DailyLimit,MonthlyLimit=s.MonthlyLimit,LifetimeLimit=s.LifetimeLimit,
 Active=s.Active,Description=s.Description,UpdateDate=@Now FROM dbo.ClubPointRules r JOIN @Rules s ON r.EventType=s.EventType;
INSERT dbo.ClubPointRules(Name,EventType,PointAmount,DailyLimit,MonthlyLimit,LifetimeLimit,Active,Description,CreateDate)
 SELECT Name,EventType,Points,DailyLimit,MonthlyLimit,LifetimeLimit,Active,Description,@Now FROM @Rules s
 WHERE NOT EXISTS(SELECT 1 FROM dbo.ClubPointRules r WHERE r.EventType=s.EventType);

-- Permanent catalog: four credit denominations and one free-shipping voucher.
DECLARE @Templates TABLE(Name nvarchar(200),Title nvarchar(250),RewardType int,Cost bigint,Amount decimal(18,2),ExpirationType int,Automation bit);
INSERT @Templates VALUES
(N'club-public-wallet-credit-50k',N'۵۰ هزار تومان اعتبار پاستیل',4,350,50000,7,1),
(N'club-global-wallet-credit-100000',N'۱۰۰ هزار تومان اعتبار پاستیل',4,700,100000,7,1),
(N'club-public-wallet-credit-150k',N'۱۵۰ هزار تومان اعتبار پاستیل',4,1000,150000,7,1),
(N'club-public-wallet-credit-320k',N'۳۲۰ هزار تومان اعتبار پاستیل',4,2000,320000,7,1),
(N'club-public-free-delivery',N'ارسال رایگان',3,300,NULL,7,1),
(N'PetProfileGift',N'هدیه ثبت‌نام؛ ۲۰۰ هزار تومان اعتبار',4,0,200000,6,0),
(N'PetProfileGiftUserReferral',N'هدیه ثبت‌نام با کد دوست؛ ۲۵۰ هزار تومان اعتبار',4,0,250000,6,0),
(N'PetProfileGiftPartnerReferral',N'هدیه ثبت‌نام با کد همکار؛ ۳۰۰ هزار تومان اعتبار',4,0,300000,6,0);
UPDATE t SET Title=s.Title,ShortDescription=s.Title,Description=CASE WHEN s.Cost=0 THEN N'هدیه یک‌باره پس از تکمیل اولین پروفایل پت؛ اعتبار تا ۶۰ روز.' ELSE N'تبدیل امتیاز به اعتبار تشویقی یا ارسال رایگان با اعتبار ۹۰ روزه؛ مصرف طبق سقف سفارش.' END,
 RewardType=s.RewardType,ApplicationMethod=1,PointCost=s.Cost,ExpirationType=s.ExpirationType,ExpirationValue=CASE WHEN s.ExpirationType=6 THEN 60 ELSE 90 END,
 FixedExpirationDate=NULL,BenefitValue=s.Amount,MaximumBenefitValue=NULL,IsAutomationAllowed=s.Automation,IsManualAllowed=CASE WHEN s.Cost=0 THEN 0 ELSE 1 END,
 Active=1,StartDate=NULL,EndDate=NULL,UpdateDate=@Now,
 Terms=CASE WHEN s.Cost=0 THEN N'فقط برای اولین پت؛ غیرقابل برداشت یا انتقال؛ اعتبار ۶۰ روز.' ELSE N'اعتبار ۹۰ روز؛ ارسال رایگان فقط در صورت پوشش کامل هزینه ارسال در سقف سفارش اعمال می‌شود.' END
 FROM dbo.ClubRewardTemplates t JOIN @Templates s ON s.Name=t.Name;
INSERT dbo.ClubRewardTemplates(Name,Title,ShortDescription,Description,RewardType,ApplicationMethod,PointCost,
 ExpirationType,ExpirationValue,BenefitValue,FundingType,IsAutomationAllowed,IsManualAllowed,Active,NotificationLevel,Terms,CreateDate)
 SELECT Name,Title,Title,N'قالب جایزه مطابق سیاست پاستیل کلاب نسخه ۱؛ مبالغ به تومان.',RewardType,1,Cost,
 ExpirationType,CASE WHEN ExpirationType=6 THEN 60 ELSE 90 END,Amount,1,Automation,CASE WHEN Cost=0 THEN 0 ELSE 1 END,1,1,CASE WHEN Cost=0 THEN N'اعتبار ۶۰ روز؛ فقط برای اولین پت.' ELSE N'اعتبار ۹۰ روز؛ مصرف طبق سقف سفارش.' END,@Now
 FROM @Templates s WHERE NOT EXISTS(SELECT 1 FROM dbo.ClubRewardTemplates t WHERE t.Name=s.Name);
INSERT dbo.ClubRewardTargets(RewardTemplateId,TargetType,TargetId,IncludeChildren)
 SELECT t.Id,1,NULL,0 FROM dbo.ClubRewardTemplates t JOIN @Templates s ON s.Name=t.Name
 WHERE NOT EXISTS(SELECT 1 FROM dbo.ClubRewardTargets rt WHERE rt.RewardTemplateId=t.Id AND rt.TargetType=1 AND rt.TargetId IS NULL);
-- Prices on unredeemed offers follow this release. Financial history stays untouched.
UPDATE o SET PointCostSnapshot=t.PointCost FROM dbo.ClubRewardOffers o JOIN dbo.ClubRewardTemplates t ON t.Id=o.RewardTemplateId
 JOIN @Templates s ON s.Name=t.Name WHERE o.Status IN(1,2) AND o.ExpiresAt>SYSDATETIMEOFFSET();

UPDATE dbo.ClubRewardTemplates SET Active=0,IsAutomationAllowed=0,UpdateDate=@Now
 WHERE Name IN(N'club-product-order-20-percent',N'club-product-order-free-delivery',N'club-public-fixed-discount-75k');
-- Service-specific rewards are campaigns, with explicit start/end dates, outside the permanent catalog.
UPDATE dbo.ClubRewardTemplates SET Active=CASE WHEN StartDate IS NOT NULL AND EndDate IS NOT NULL AND StartDate<EndDate AND EndDate>SYSDATETIMEOFFSET() THEN 1 ELSE 0 END,
 IsAutomationAllowed=CASE WHEN StartDate IS NOT NULL AND EndDate IS NOT NULL AND StartDate<EndDate THEN 1 ELSE 0 END,UpdateDate=@Now
 WHERE Name IN(N'club-public-pansion-discount-120k',N'club-public-clinic-discount-100k',N'club-public-grooming-discount-80k',
 N'club-public-online-service-credit-60k',N'club-public-school-discount-100k',N'club-pansion-reservation-fixed-50000');
-- Current modern campaign methods; numeric 2 belongs to retired legacy reservations.
UPDATE dbo.ClubRewardTemplates SET ApplicationMethod=CASE Name
 WHEN N'club-public-clinic-discount-100k' THEN 6
 WHEN N'club-public-grooming-discount-80k' THEN 5
 WHEN N'club-public-school-discount-100k' THEN 8
 WHEN N'club-public-online-service-credit-60k' THEN 9 END
 WHERE ApplicationMethod=2 AND Name IN(N'club-public-clinic-discount-100k',N'club-public-grooming-discount-80k',
 N'club-public-school-discount-100k',N'club-public-online-service-credit-60k');
-- Expose settings under the existing Club permission group. Only copy equivalent rule read/write grants.
DECLARE @ClubParent bigint=(SELECT TOP(1) Id FROM dbo.Permissions WHERE Label=N'PastilClubManagement' AND ParentId IS NULL AND Deleted=0 ORDER BY Id);
IF @ClubParent IS NOT NULL
BEGIN
 IF NOT EXISTS(SELECT 1 FROM dbo.Permissions WHERE Area=N'Admin' AND Controller=N'PastilClubSettings' AND [Action]=N'Get')
  INSERT dbo.Permissions(Name,Label,Area,Controller,[Action],IsMenu,Priority,ParentId,Deleted)
  VALUES(N'سطح‌ها و امتیاز درصدی کلاب',N'PastilClubSettings',N'Admin',N'PastilClubSettings',N'Get',1,0,@ClubParent,0);
 DECLARE @SettingsGet bigint=(SELECT TOP(1) Id FROM dbo.Permissions WHERE Area=N'Admin' AND Controller=N'PastilClubSettings' AND [Action]=N'Get' ORDER BY Deleted,Id);
 UPDATE dbo.Permissions SET Name=N'سطح‌ها و امتیاز درصدی کلاب',Label=N'PastilClubSettings',IsMenu=1,Priority=0,ParentId=@ClubParent,Deleted=0 WHERE Id=@SettingsGet;
 IF NOT EXISTS(SELECT 1 FROM dbo.Permissions WHERE Area=N'Admin' AND Controller=N'PastilClubSettings' AND [Action]=N'Put')
  INSERT dbo.Permissions(Name,Label,Area,Controller,[Action],IsMenu,Priority,ParentId,Deleted)
  VALUES(N'ویرایش تنظیمات سطح و امتیاز درصدی',N'PastilClubSettings',N'Admin',N'PastilClubSettings',N'Put',0,1,@SettingsGet,0);
 DECLARE @SettingsPut bigint=(SELECT TOP(1) Id FROM dbo.Permissions WHERE Area=N'Admin' AND Controller=N'PastilClubSettings' AND [Action]=N'Put' ORDER BY Deleted,Id);
 UPDATE dbo.Permissions SET ParentId=@SettingsGet,Deleted=0 WHERE Id=@SettingsPut;
 INSERT dbo.PermissionRole(PermissionsId,RolesId)
 SELECT DISTINCT CASE source.[Action] WHEN N'Get' THEN @SettingsGet ELSE @SettingsPut END,grantRow.RolesId
 FROM dbo.Permissions source JOIN dbo.PermissionRole grantRow ON grantRow.PermissionsId=source.Id
 WHERE source.Area=N'Admin' AND source.Controller=N'PastilClubPointRule' AND source.[Action] IN(N'Get',N'Put') AND source.Deleted=0
 AND NOT EXISTS(SELECT 1 FROM dbo.PermissionRole existing WHERE existing.RolesId=grantRow.RolesId
  AND existing.PermissionsId=CASE source.[Action] WHEN N'Get' THEN @SettingsGet ELSE @SettingsPut END);
END;
COMMIT TRANSACTION;
