using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Persistence.Context;
using System.IO;

#nullable disable
namespace Persistence.Migrations
{
    [DbContext(typeof(DataBaseContext))]
    [Migration("20261118180000_ClubLoyaltyPolicy")]
    public class ClubLoyaltyPolicy : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
IF OBJECT_ID(N'dbo.ClubLoyaltySettings',N'U') IS NULL
BEGIN
CREATE TABLE [ClubLoyaltySettings] (
    [Id] int NOT NULL,
    [Version] int NOT NULL,
    [CapBps] int NOT NULL,
    [CapAmount] bigint NOT NULL,
    [CommissionShareBps] int NOT NULL,
    [PointValue] bigint NOT NULL,
    [MinimumPaidForPoints] bigint NOT NULL,
    [BronzeRateBps] int NOT NULL,
    [SilverRateBps] int NOT NULL,
    [GoldRateBps] int NOT NULL,
    [TierWindowDays] int NOT NULL,
    [SilverMinimumOrders] int NOT NULL,
    [GoldMinimumOrders] int NOT NULL,
    [GoldMinimumGross] bigint NOT NULL,
    [ProductReturnWindowDays] int NOT NULL,
    [ReferralRateBps] int NOT NULL,
    [ReferralMaximumPoints] bigint NOT NULL,
    [ReferralMinimumPaid] bigint NOT NULL,
    [UpdatedAtUtc] datetime2 NOT NULL,
    [UpdatedByAdminId] bigint NULL,
    CONSTRAINT [PK_ClubLoyaltySettings] PRIMARY KEY ([Id]),
    CONSTRAINT [CK_ClubLoyaltySettings_Singleton] CHECK ([Id] = 1)
);
END;

IF OBJECT_ID(N'dbo.ClubOrderPointSnapshots',N'U') IS NULL
BEGIN
CREATE TABLE [ClubOrderPointSnapshots] (
    [Id] nvarchar(220) NOT NULL,
    [UserId] bigint NOT NULL,
    [SourceType] int NOT NULL,
    [SourceKey] nvarchar(200) NOT NULL,
    [Gross] bigint NOT NULL,
    [Commission] bigint NOT NULL,
    [Cap] bigint NOT NULL,
    [CapBps] int NOT NULL DEFAULT 400,
    [CapAmount] bigint NOT NULL DEFAULT 2000000,
    [CommissionShareBps] int NOT NULL DEFAULT 5000,
    [ProductReturnWindowDays] int NOT NULL DEFAULT 3,
    [CommissionSnapshotJson] nvarchar(max) NULL,
    [DiscountTotal] bigint NOT NULL,
    [PaidItems] bigint NOT NULL,
    [Tier] nvarchar(10) NOT NULL,
    [TierRateBps] int NOT NULL,
    [PointValue] bigint NOT NULL,
    [MinimumPaidForPoints] bigint NOT NULL,
    [PointsToEarn] bigint NOT NULL,
    [SettingsVersion] int NOT NULL,
    [PaidAtUtc] datetime2 NOT NULL,
    [CompletedAtUtc] datetime2 NULL,
    [AvailableAtUtc] datetime2 NULL,
    [Reversed] bit NOT NULL,
    [Awarded] bit NOT NULL,
    [ReferrerUserId] bigint NULL,
    [ReferralRateBps] int NOT NULL,
    [ReferralMaximumPoints] bigint NOT NULL,
    [ReferralMinimumPaid] bigint NOT NULL,
    [ReferrerPointsGranted] bigint NOT NULL,
    [ReferralProcessed] bit NOT NULL,
    CONSTRAINT [FK_ClubOrderPointSnapshots_Users_UserId] FOREIGN KEY ([UserId]) REFERENCES [Users]([Id]),
    CONSTRAINT [PK_ClubOrderPointSnapshots] PRIMARY KEY ([Id])
);
END;

IF NOT EXISTS(SELECT 1 FROM sys.indexes WHERE object_id=OBJECT_ID(N'dbo.ClubOrderPointSnapshots') AND name=N'IX_ClubOrderPointSnapshots_UserId_CompletedAtUtc')
CREATE INDEX IX_ClubOrderPointSnapshots_UserId_CompletedAtUtc ON ClubOrderPointSnapshots(UserId,CompletedAtUtc);

IF NOT EXISTS(SELECT 1 FROM sys.indexes WHERE object_id=OBJECT_ID(N'dbo.ClubOrderPointSnapshots') AND name=N'IX_ClubOrderPointSnapshots_Awarded_Reversed_AvailableAtUtc')
CREATE INDEX IX_ClubOrderPointSnapshots_Awarded_Reversed_AvailableAtUtc ON ClubOrderPointSnapshots(Awarded,Reversed,AvailableAtUtc);

IF NOT EXISTS(SELECT 1 FROM ClubLoyaltySettings WHERE Id=1)
INSERT ClubLoyaltySettings(Id,Version,CapBps,CapAmount,CommissionShareBps,PointValue,MinimumPaidForPoints,BronzeRateBps,SilverRateBps,GoldRateBps,TierWindowDays,SilverMinimumOrders,GoldMinimumOrders,GoldMinimumGross,ProductReturnWindowDays,ReferralRateBps,ReferralMaximumPoints,ReferralMinimumPaid,UpdatedAtUtc,UpdatedByAdminId) VALUES(1,1,400,2000000,5000,150,200000,150,200,300,90,3,6,15000000,3,200,1000,500000,SYSUTCDATETIME(),NULL);

INSERT ClubOrderPointSnapshots(Id,UserId,SourceType,SourceKey,Gross,Commission,Cap,DiscountTotal,PaidItems,Tier,TierRateBps,PointValue,MinimumPaidForPoints,PointsToEarn,SettingsVersion,PaidAtUtc,CompletedAtUtc,AvailableAtUtc,Reversed,Awarded,ReferralRateBps,ReferralMaximumPoints,ReferralMinimumPaid,ReferrerPointsGranted,ReferralProcessed)
SELECT CONCAT('1:',o.Id),o.UserId,1,CAST(o.Id AS nvarchar(200)),CAST(FLOOR(CASE WHEN BasePrice>0 THEN BasePrice ELSE Price END) AS bigint),0,0,0,0,'BRONZE',0,150,0,0,0,
 CAST(o.CreateDate AT TIME ZONE 'Iran Standard Time' AT TIME ZONE 'UTC' AS datetime2),
 CAST(o.UserReceivedDate AT TIME ZONE 'Iran Standard Time' AT TIME ZONE 'UTC' AS datetime2),NULL,0,1,200,1000,500000,0,1
FROM ProductOrders o WHERE IsPaid=1 AND Deleted=0 AND UserReceived=1 AND UserReceivedDate IS NOT NULL AND NOT EXISTS(SELECT 1 FROM Codes c WHERE c.Id=o.ProductOrderStateId AND c.Label='ProductOrderState_Canceled') AND NOT EXISTS(SELECT 1 FROM ClubOrderPointSnapshots existing WHERE existing.Id=CONCAT('1:',o.Id));

INSERT ClubOrderPointSnapshots(Id,UserId,SourceType,SourceKey,Gross,Commission,Cap,DiscountTotal,PaidItems,Tier,TierRateBps,PointValue,MinimumPaidForPoints,PointsToEarn,SettingsVersion,PaidAtUtc,CompletedAtUtc,AvailableAtUtc,Reversed,Awarded,ReferralRateBps,ReferralMaximumPoints,ReferralMinimumPaid,ReferrerPointsGranted,ReferralProcessed)
SELECT CONCAT('2:',o.Id),o.BookerId,2,CAST(o.Id AS nvarchar(200)),CAST(FLOOR(PrePaymentPrice+RebatePrice) AS bigint),0,0,0,0,'BRONZE',0,150,0,0,0,
 CAST(o.CreateDate AT TIME ZONE 'Iran Standard Time' AT TIME ZONE 'UTC' AS datetime2),
 CAST(o.DoneDate AT TIME ZONE 'Iran Standard Time' AT TIME ZONE 'UTC' AS datetime2),NULL,0,1,200,1000,500000,0,1
FROM CompanionReserves o WHERE IsReserved=1 AND IsCancel=0 AND DoneDate IS NOT NULL AND EXISTS(SELECT 1 FROM Codes c WHERE c.Id=o.OperatorStateId AND c.Label='OperatorState_Complete') AND NOT EXISTS(SELECT 1 FROM ClubOrderPointSnapshots existing WHERE existing.Id=CONCAT('2:',o.Id));

INSERT ClubOrderPointSnapshots(Id,UserId,SourceType,SourceKey,Gross,Commission,Cap,DiscountTotal,PaidItems,Tier,TierRateBps,PointValue,MinimumPaidForPoints,PointsToEarn,SettingsVersion,PaidAtUtc,CompletedAtUtc,AvailableAtUtc,Reversed,Awarded,ReferralRateBps,ReferralMaximumPoints,ReferralMinimumPaid,ReferrerPointsGranted,ReferralProcessed)
SELECT CONCAT('11:',o.Id),o.BookerId,11,CAST(o.Id AS nvarchar(200)),CAST(FLOOR(OnlineAmount) AS bigint),0,0,0,0,'BRONZE',0,150,0,0,0,
 CAST(o.CreateDate AT TIME ZONE 'Iran Standard Time' AT TIME ZONE 'UTC' AS datetime2),
 CAST(o.DoneDate AT TIME ZONE 'Iran Standard Time' AT TIME ZONE 'UTC' AS datetime2),NULL,0,1,200,1000,500000,0,1
FROM GroomerReserves o WHERE IsReserved=1 AND IsCancel=0 AND Status=2 AND DoneDate IS NOT NULL AND NOT EXISTS(SELECT 1 FROM ClubOrderPointSnapshots existing WHERE existing.Id=CONCAT('11:',o.Id));

INSERT ClubOrderPointSnapshots(Id,UserId,SourceType,SourceKey,Gross,Commission,Cap,DiscountTotal,PaidItems,Tier,TierRateBps,PointValue,MinimumPaidForPoints,PointsToEarn,SettingsVersion,PaidAtUtc,CompletedAtUtc,AvailableAtUtc,Reversed,Awarded,ReferralRateBps,ReferralMaximumPoints,ReferralMinimumPaid,ReferrerPointsGranted,ReferralProcessed)
SELECT CONCAT('12:',o.Id),o.BookerId,12,CAST(o.Id AS nvarchar(200)),CAST(FLOOR(OnlineAmount) AS bigint),0,0,0,0,'BRONZE',0,150,0,0,0,
 CAST(o.CreateDate AT TIME ZONE 'Iran Standard Time' AT TIME ZONE 'UTC' AS datetime2),
 CAST(o.DoneDate AT TIME ZONE 'Iran Standard Time' AT TIME ZONE 'UTC' AS datetime2),NULL,0,1,200,1000,500000,0,1
FROM ClinicReserves o WHERE IsReserved=1 AND IsCancel=0 AND Status=2 AND DoneDate IS NOT NULL AND NOT EXISTS(SELECT 1 FROM ClubOrderPointSnapshots existing WHERE existing.Id=CONCAT('12:',o.Id));

INSERT ClubOrderPointSnapshots(Id,UserId,SourceType,SourceKey,Gross,Commission,Cap,DiscountTotal,PaidItems,Tier,TierRateBps,PointValue,MinimumPaidForPoints,PointsToEarn,SettingsVersion,PaidAtUtc,CompletedAtUtc,AvailableAtUtc,Reversed,Awarded,ReferralRateBps,ReferralMaximumPoints,ReferralMinimumPaid,ReferrerPointsGranted,ReferralProcessed)
SELECT CONCAT('13:',o.Id),o.BookerId,13,CAST(o.Id AS nvarchar(200)),CAST(FLOOR(OnlineAmount) AS bigint),0,0,0,0,'BRONZE',0,150,0,0,0,
 CAST(o.CreateDate AT TIME ZONE 'Iran Standard Time' AT TIME ZONE 'UTC' AS datetime2),
 CAST(o.DoneDate AT TIME ZONE 'Iran Standard Time' AT TIME ZONE 'UTC' AS datetime2),NULL,0,1,200,1000,500000,0,1
FROM CoachReserves o WHERE IsReserved=1 AND IsCancel=0 AND Status=2 AND DoneDate IS NOT NULL AND NOT EXISTS(SELECT 1 FROM ClubOrderPointSnapshots existing WHERE existing.Id=CONCAT('13:',o.Id));

-- Legacy paid orders keep their previously configured fixed award; no retroactive rate is invented.
INSERT ClubOrderPointSnapshots(Id,UserId,SourceType,SourceKey,Gross,Commission,Cap,DiscountTotal,PaidItems,Tier,TierRateBps,PointValue,MinimumPaidForPoints,PointsToEarn,SettingsVersion,PaidAtUtc,CompletedAtUtc,AvailableAtUtc,Reversed,Awarded,ReferralRateBps,ReferralMaximumPoints,ReferralMinimumPaid,ReferrerPointsGranted,ReferralProcessed)
SELECT CONCAT('1:',o.Id),o.UserId,1,CAST(o.Id AS nvarchar(200)),CAST(FLOOR(CASE WHEN o.BasePrice>0 THEN o.BasePrice ELSE o.Price END) AS bigint),0,0,0,CAST(FLOOR(o.Price-o.RebatePrice) AS bigint),'BRONZE',0,150,0,
 COALESCE(earned.Amount,(SELECT MAX(CASE WHEN Active=1 THEN PointAmount ELSE 0 END) FROM ClubPointRules WHERE EventType=1),50),0,
 CAST(o.CreateDate AT TIME ZONE 'Iran Standard Time' AT TIME ZONE 'UTC' AS datetime2),earned.CreateDate,earned.CreateDate,
 CASE WHEN EXISTS(SELECT 1 FROM ClubPointTransactions r WHERE r.ParentTransactionId=earned.Id AND r.TransactionType=3) THEN 1 ELSE 0 END,
 CASE WHEN earned.Id IS NULL THEN 0 ELSE 1 END,200,1000,500000,0,1
FROM ProductOrders o OUTER APPLY(SELECT TOP(1) p.Id,p.Amount,p.CreateDate FROM ClubPointTransactions p
 WHERE p.UserId=o.UserId AND p.IdempotencyKey=LOWER(CONCAT('club-point:productordercompleted:',o.Id)) ORDER BY p.Id) earned
WHERE o.IsPaid=1 AND o.Deleted=0 AND NOT EXISTS(SELECT 1 FROM Codes c WHERE c.Id=o.ProductOrderStateId AND c.Label='ProductOrderState_Canceled') AND NOT EXISTS(SELECT 1 FROM ClubOrderPointSnapshots s WHERE s.Id=CONCAT('1:',o.Id));

-- Legacy paid orders keep their previously configured fixed award; no retroactive rate is invented.
INSERT ClubOrderPointSnapshots(Id,UserId,SourceType,SourceKey,Gross,Commission,Cap,DiscountTotal,PaidItems,Tier,TierRateBps,PointValue,MinimumPaidForPoints,PointsToEarn,SettingsVersion,PaidAtUtc,CompletedAtUtc,AvailableAtUtc,Reversed,Awarded,ReferralRateBps,ReferralMaximumPoints,ReferralMinimumPaid,ReferrerPointsGranted,ReferralProcessed)
SELECT CONCAT('2:',o.Id),o.BookerId,2,CAST(o.Id AS nvarchar(200)),CAST(FLOOR(o.PrePaymentPrice+o.RebatePrice) AS bigint),0,0,0,CAST(FLOOR(o.PrePaymentPrice) AS bigint),'BRONZE',0,150,0,
 COALESCE(earned.Amount,(SELECT MAX(CASE WHEN Active=1 THEN PointAmount ELSE 0 END) FROM ClubPointRules WHERE EventType=2),100),0,
 CAST(o.CreateDate AT TIME ZONE 'Iran Standard Time' AT TIME ZONE 'UTC' AS datetime2),earned.CreateDate,earned.CreateDate,
 CASE WHEN EXISTS(SELECT 1 FROM ClubPointTransactions r WHERE r.ParentTransactionId=earned.Id AND r.TransactionType=3) THEN 1 ELSE 0 END,
 CASE WHEN earned.Id IS NULL THEN 0 ELSE 1 END,200,1000,500000,0,1
FROM CompanionReserves o OUTER APPLY(SELECT TOP(1) p.Id,p.Amount,p.CreateDate FROM ClubPointTransactions p
 WHERE p.UserId=o.BookerId AND p.IdempotencyKey=LOWER(CONCAT('club-point:companionreservationcompleted:',o.Id)) ORDER BY p.Id) earned
WHERE o.IsReserved=1 AND o.IsCancel=0 AND NOT EXISTS(SELECT 1 FROM ClubOrderPointSnapshots s WHERE s.Id=CONCAT('2:',o.Id));

-- Legacy paid orders keep their previously configured fixed award; no retroactive rate is invented.
INSERT ClubOrderPointSnapshots(Id,UserId,SourceType,SourceKey,Gross,Commission,Cap,DiscountTotal,PaidItems,Tier,TierRateBps,PointValue,MinimumPaidForPoints,PointsToEarn,SettingsVersion,PaidAtUtc,CompletedAtUtc,AvailableAtUtc,Reversed,Awarded,ReferralRateBps,ReferralMaximumPoints,ReferralMinimumPaid,ReferrerPointsGranted,ReferralProcessed)
SELECT CONCAT('3:',o.Id),o.BookerId,3,CAST(o.Id AS nvarchar(200)),CAST(FLOOR(o.Price) AS bigint),0,0,0,CAST(FLOOR(o.PaymentPrice) AS bigint),'BRONZE',0,150,0,
 COALESCE(earned.Amount,(SELECT MAX(CASE WHEN Active=1 THEN PointAmount ELSE 0 END) FROM ClubPointRules WHERE EventType=3),100),0,
 CAST(o.CreateDate AT TIME ZONE 'Iran Standard Time' AT TIME ZONE 'UTC' AS datetime2),earned.CreateDate,earned.CreateDate,
 CASE WHEN EXISTS(SELECT 1 FROM ClubPointTransactions r WHERE r.ParentTransactionId=earned.Id AND r.TransactionType=3) THEN 1 ELSE 0 END,
 CASE WHEN earned.Id IS NULL THEN 0 ELSE 1 END,200,1000,500000,0,1
FROM PansionReserves o OUTER APPLY(SELECT TOP(1) p.Id,p.Amount,p.CreateDate FROM ClubPointTransactions p
 WHERE p.UserId=o.BookerId AND p.IdempotencyKey=LOWER(CONCAT('club-point:pansionreservationcompleted:',o.Id)) ORDER BY p.Id) earned
WHERE o.IsReserved=1 AND o.IsCancel=0 AND NOT EXISTS(SELECT 1 FROM ClubOrderPointSnapshots s WHERE s.Id=CONCAT('3:',o.Id));

-- Legacy paid orders keep their previously configured fixed award; no retroactive rate is invented.
INSERT ClubOrderPointSnapshots(Id,UserId,SourceType,SourceKey,Gross,Commission,Cap,DiscountTotal,PaidItems,Tier,TierRateBps,PointValue,MinimumPaidForPoints,PointsToEarn,SettingsVersion,PaidAtUtc,CompletedAtUtc,AvailableAtUtc,Reversed,Awarded,ReferralRateBps,ReferralMaximumPoints,ReferralMinimumPaid,ReferrerPointsGranted,ReferralProcessed)
SELECT CONCAT('11:',o.Id),o.BookerId,11,CAST(o.Id AS nvarchar(200)),CAST(FLOOR(o.OnlineAmount) AS bigint),0,0,0,CAST(FLOOR(o.PaymentPrice) AS bigint),'BRONZE',0,150,0,
 COALESCE(earned.Amount,(SELECT MAX(CASE WHEN Active=1 THEN PointAmount ELSE 0 END) FROM ClubPointRules WHERE EventType=9),100),0,
 CAST(o.CreateDate AT TIME ZONE 'Iran Standard Time' AT TIME ZONE 'UTC' AS datetime2),earned.CreateDate,earned.CreateDate,
 CASE WHEN EXISTS(SELECT 1 FROM ClubPointTransactions r WHERE r.ParentTransactionId=earned.Id AND r.TransactionType=3) THEN 1 ELSE 0 END,
 CASE WHEN earned.Id IS NULL THEN 0 ELSE 1 END,200,1000,500000,0,1
FROM GroomerReserves o OUTER APPLY(SELECT TOP(1) p.Id,p.Amount,p.CreateDate FROM ClubPointTransactions p
 WHERE p.UserId=o.BookerId AND p.IdempotencyKey=LOWER(CONCAT('club-point:groomerreservationcompleted:',o.Id)) ORDER BY p.Id) earned
WHERE o.IsReserved=1 AND o.IsCancel=0 AND NOT EXISTS(SELECT 1 FROM ClubOrderPointSnapshots s WHERE s.Id=CONCAT('11:',o.Id));

-- Legacy paid orders keep their previously configured fixed award; no retroactive rate is invented.
INSERT ClubOrderPointSnapshots(Id,UserId,SourceType,SourceKey,Gross,Commission,Cap,DiscountTotal,PaidItems,Tier,TierRateBps,PointValue,MinimumPaidForPoints,PointsToEarn,SettingsVersion,PaidAtUtc,CompletedAtUtc,AvailableAtUtc,Reversed,Awarded,ReferralRateBps,ReferralMaximumPoints,ReferralMinimumPaid,ReferrerPointsGranted,ReferralProcessed)
SELECT CONCAT('12:',o.Id),o.BookerId,12,CAST(o.Id AS nvarchar(200)),CAST(FLOOR(o.OnlineAmount) AS bigint),0,0,0,CAST(FLOOR(o.PaymentPrice) AS bigint),'BRONZE',0,150,0,
 COALESCE(earned.Amount,(SELECT MAX(CASE WHEN Active=1 THEN PointAmount ELSE 0 END) FROM ClubPointRules WHERE EventType=10),100),0,
 CAST(o.CreateDate AT TIME ZONE 'Iran Standard Time' AT TIME ZONE 'UTC' AS datetime2),earned.CreateDate,earned.CreateDate,
 CASE WHEN EXISTS(SELECT 1 FROM ClubPointTransactions r WHERE r.ParentTransactionId=earned.Id AND r.TransactionType=3) THEN 1 ELSE 0 END,
 CASE WHEN earned.Id IS NULL THEN 0 ELSE 1 END,200,1000,500000,0,1
FROM ClinicReserves o OUTER APPLY(SELECT TOP(1) p.Id,p.Amount,p.CreateDate FROM ClubPointTransactions p
 WHERE p.UserId=o.BookerId AND p.IdempotencyKey=LOWER(CONCAT('club-point:clinicreservationcompleted:',o.Id)) ORDER BY p.Id) earned
WHERE o.IsReserved=1 AND o.IsCancel=0 AND NOT EXISTS(SELECT 1 FROM ClubOrderPointSnapshots s WHERE s.Id=CONCAT('12:',o.Id));

-- Legacy paid orders keep their previously configured fixed award; no retroactive rate is invented.
INSERT ClubOrderPointSnapshots(Id,UserId,SourceType,SourceKey,Gross,Commission,Cap,DiscountTotal,PaidItems,Tier,TierRateBps,PointValue,MinimumPaidForPoints,PointsToEarn,SettingsVersion,PaidAtUtc,CompletedAtUtc,AvailableAtUtc,Reversed,Awarded,ReferralRateBps,ReferralMaximumPoints,ReferralMinimumPaid,ReferrerPointsGranted,ReferralProcessed)
SELECT CONCAT('13:',o.Id),o.BookerId,13,CAST(o.Id AS nvarchar(200)),CAST(FLOOR(o.OnlineAmount) AS bigint),0,0,0,CAST(FLOOR(o.PaymentPrice) AS bigint),'BRONZE',0,150,0,
 COALESCE(earned.Amount,(SELECT MAX(CASE WHEN Active=1 THEN PointAmount ELSE 0 END) FROM ClubPointRules WHERE EventType=11),100),0,
 CAST(o.CreateDate AT TIME ZONE 'Iran Standard Time' AT TIME ZONE 'UTC' AS datetime2),earned.CreateDate,earned.CreateDate,
 CASE WHEN EXISTS(SELECT 1 FROM ClubPointTransactions r WHERE r.ParentTransactionId=earned.Id AND r.TransactionType=3) THEN 1 ELSE 0 END,
 CASE WHEN earned.Id IS NULL THEN 0 ELSE 1 END,200,1000,500000,0,1
FROM CoachReserves o OUTER APPLY(SELECT TOP(1) p.Id,p.Amount,p.CreateDate FROM ClubPointTransactions p
 WHERE p.UserId=o.BookerId AND p.IdempotencyKey=LOWER(CONCAT('club-point:coachreservationcompleted:',o.Id)) ORDER BY p.Id) earned
WHERE o.IsReserved=1 AND o.IsCancel=0 AND NOT EXISTS(SELECT 1 FROM ClubOrderPointSnapshots s WHERE s.Id=CONCAT('13:',o.Id));

-- Legacy paid orders keep their previously configured fixed award; no retroactive rate is invented.
INSERT ClubOrderPointSnapshots(Id,UserId,SourceType,SourceKey,Gross,Commission,Cap,DiscountTotal,PaidItems,Tier,TierRateBps,PointValue,MinimumPaidForPoints,PointsToEarn,SettingsVersion,PaidAtUtc,CompletedAtUtc,AvailableAtUtc,Reversed,Awarded,ReferralRateBps,ReferralMaximumPoints,ReferralMinimumPaid,ReferrerPointsGranted,ReferralProcessed)
SELECT CONCAT('14:',o.Id),o.BookerId,14,CAST(o.Id AS nvarchar(200)),CAST(FLOOR(o.Price) AS bigint),0,0,0,CAST(FLOOR(o.PaymentPrice) AS bigint),'BRONZE',0,150,0,
 COALESCE(earned.Amount,(SELECT MAX(CASE WHEN Active=1 THEN PointAmount ELSE 0 END) FROM ClubPointRules WHERE EventType=12),0),0,
 CAST(o.CreateDate AT TIME ZONE 'Iran Standard Time' AT TIME ZONE 'UTC' AS datetime2),earned.CreateDate,earned.CreateDate,
 CASE WHEN EXISTS(SELECT 1 FROM ClubPointTransactions r WHERE r.ParentTransactionId=earned.Id AND r.TransactionType=3) THEN 1 ELSE 0 END,
 CASE WHEN earned.Id IS NULL THEN 0 ELSE 1 END,200,1000,500000,0,1
FROM SchoolReserves o OUTER APPLY(SELECT TOP(1) p.Id,p.Amount,p.CreateDate FROM ClubPointTransactions p
 WHERE p.UserId=o.BookerId AND p.IdempotencyKey=LOWER(CONCAT('club-point:schoolreservationcompleted:',o.Id)) ORDER BY p.Id) earned
WHERE o.IsReserved=1 AND o.IsCancel=0 AND NOT EXISTS(SELECT 1 FROM ClubOrderPointSnapshots s WHERE s.Id=CONCAT('14:',o.Id));
""");
            using var stream = typeof(ClubLoyaltyPolicy).Assembly.GetManifestResourceStream("PastilClub.PolicyCatalog.sql");
            using var reader = new StreamReader(stream!);
            migrationBuilder.Sql(reader.ReadToEnd());
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Catalog changes intentionally preserve issued benefits and financial history.
            migrationBuilder.DropTable("ClubOrderPointSnapshots");
            migrationBuilder.DropTable("ClubLoyaltySettings");
        }
    }
}
