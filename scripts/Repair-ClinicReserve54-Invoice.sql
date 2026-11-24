SET XACT_ABORT ON;
SET LOCK_TIMEOUT 15000;
DECLARE @lock int;
EXEC @lock=sp_getapplock @Resource=N'reserve-edit:clinic:54',@LockMode=N'Exclusive',@LockOwner=N'Transaction',@LockTimeout=15000;
IF @lock<0 THROW 51000,'Reservation lock unavailable',1;
-- UPDLOCK/HOLDLOCK range prevents concurrent spending/credits while the exact cash balance is verified.
DECLARE @balance float=(SELECT SUM(CASE WHEN IsIncrease=1 THEN Amount ELSE -Amount END)
 FROM dbo.Wallets WITH(UPDLOCK,HOLDLOCK) WHERE UserId=20318 AND Deleted=0 AND Painding=0);
IF EXISTS(SELECT 1 FROM dbo.Wallets WHERE Name=N'ClinicDepositRestore:54:Wallet39' AND UserId=20318 AND Deleted=0)
 THROW 51000,'Repair already applied; use receipt and readonly verification',1;
IF @balance<>500000 THROW 51000,'Cash balance changed; no repair applied',1;
IF NOT EXISTS(SELECT 1 FROM dbo.Wallets WHERE Id=39 AND UserId=20318 AND Name=N'ClinicPackageRefund:56'
 AND Amount=500000 AND IsIncrease=1 AND Painding=0 AND Deleted=0)
 THROW 51000,'Original refund ledger no longer matches',1;
IF NOT EXISTS(SELECT 1 FROM dbo.ClinicReserveItems WHERE Id=56 AND ClinicReserveId=54 AND Status=3
 AND RefundAmount=500000 AND RefundDate IS NOT NULL)
 THROW 51000,'Original refunded item does not belong to this reservation',1;
IF NOT EXISTS(SELECT 1 FROM dbo.ClinicReserves WITH(UPDLOCK,HOLDLOCK) WHERE Id=54 AND ReserveCode=N'CLN-14050827-0020-4420'
 AND ClinicId=5 AND BookerId=20318 AND Status=1 AND IsReserved=1 AND IsCancel=0 AND DoneDate IS NULL
 AND PaymentPrice=0 AND OnlineAmount=0 AND FinalCommissionApplied=0 AND Permitted=0 AND FinalAmount IS NULL)
 THROW 51000,'Reservation state changed; no repair applied',1;
IF NOT EXISTS(SELECT 1 FROM dbo.Payments WHERE Id=117 AND IsSuccess=1 AND Amount=500000 AND CallBackTypeLabel=N'ClinicReserve' AND CallBackId=N'54')
 THROW 51000,'Original gateway payment no longer matches',1;
IF (SELECT COUNT(*) FROM dbo.ClinicReserveItems WHERE ClinicReserveId=54 AND Status<>3)<>1
 OR NOT EXISTS(SELECT 1 FROM dbo.ClinicReserveItems WHERE Id=62 AND ClinicReserveId=54 AND ClinicServicePackageId=212 AND Status=2 AND PackagePrice=317900)
 THROW 51000,'Active services changed; no repair applied',1;
DECLARE @packages TABLE(Id bigint PRIMARY KEY,ExpectedPrice float,Net float,Tax float);
INSERT @packages VALUES(165,1056000,960000,96000),(212,317900,289000,28900),(667,495000,450000,45000),
 (197,770000,700000,70000),(669,1760000,1600000,160000),(670,731500,665000,66500),(671,1100000,1000000,100000);
IF (SELECT COUNT(*) FROM @packages q JOIN dbo.ClinicServicePackages p ON p.Id=q.Id
 JOIN dbo.ClinicServices s ON s.Id=p.ClinicServiceId
 WHERE p.Price=q.ExpectedPrice AND p.Active=1 AND p.Deleted=0 AND s.ClinicId=5 AND s.Deleted=0 AND s.Active=1 AND s.Approved=1 AND s.CommissionPercent=8)<>7
 THROW 51000,'Catalog match changed; no repair applied',1;
IF EXISTS(SELECT 1 FROM dbo.ReserveInvoices WHERE Kind=N'clinic' AND ReserveId=54)
 THROW 51000,'An invoice was uploaded concurrently; reconcile before repair',1;

INSERT dbo.Wallets(Name,TransactionCode,Amount,IsIncrease,CreateDate,UserId,Painding,Deleted)
 VALUES(N'ClinicDepositRestore:54:Wallet39',@walletCode,500000,0,@now,20318,0,0);

-- Preserve all canceled rows and their original reasons/refund dates. New rows explicitly record invoice reconciliation.
INSERT dbo.ClinicReserveItems(ClinicReserveId,ClinicServiceId,ClinicServicePackageId,PackagePrice,OnlineAmount,DurationMinutes,
 CommissionPercent,ProviderShare,SiteShare,PackageName,Status,StatusReason,StatusChangedDate,StatusChangedByAdmin,
 RefundAmount,AddedAfterPayment,CreateDate)
SELECT 54,p.ClinicServiceId,p.Id,q.ExpectedPrice,CASE WHEN p.Id=165 THEN 500000 ELSE 0 END,
 CASE WHEN s.DurationMinutes>0 THEN s.DurationMinutes ELSE 30 END,8,
 CASE WHEN p.Id=165 THEN 460000 ELSE 0 END,CASE WHEN p.Id=165 THEN 40000 ELSE 0 END,p.Name,2,
 N'تطبیق با فاکتور 162527 به درخواست ادمین؛ رزرو تکمیل نشده است',@now,1,0,CASE WHEN p.Id=165 THEN 0 ELSE 1 END,@now
FROM @packages q JOIN dbo.ClinicServicePackages p ON p.Id=q.Id JOIN dbo.ClinicServices s ON s.Id=p.ClinicServiceId WHERE q.Id<>212;

INSERT dbo.ReservePackageAdjustments(Kind,ReserveId,PackageId,PackageName,Action,PackagePrice,OnlineAmount,RefundAmount,Reason,ActorUserId,ByAdmin,CreatedAt)
SELECT N'clinic',54,p.Id,p.Name,N'add',q.ExpectedPrice,CASE WHEN p.Id=165 THEN 500000 ELSE 0 END,0,
 N'اصلاح عملیاتی به درخواست ادمین؛ فاکتور 162527؛ انتقال مجدد پیش‌پرداخت از کیف پول؛ بدون تکمیل رزرو',0,1,@now
FROM @packages q JOIN dbo.ClinicServicePackages p ON p.Id=q.Id WHERE q.Id<>212;

UPDATE dbo.ClinicReserves SET ClinicServiceId=(SELECT ClinicServiceId FROM dbo.ClinicServicePackages WHERE Id=165),ClinicServicePackageId=165,Price=6230400,PackagePrice=6230400,
 OnlineAmount=500000,PaymentPrice=500000,FromWallet=0,WalletPrice=0,RebatePrice=0,
 ProviderShare=460000,SiteShare=40000,CommissionPercent=8,FinalAmount=6230400
WHERE Id=54;

INSERT dbo.ReserveInvoices(Kind,ReserveId,FileName,ContentType,Content,UploadedByUserId,CreatedAt,
 InvoiceCurrency,Subtotal,TaxAmount,TaxPercent,DiscountAmount,FinalAmount,LineItemsJson,FinancialsConfirmedAt,FinancialsConfirmedByUserId)
VALUES(N'clinic',54,N'invoice-162527.png',N'image/png',@image,0,@utc,N'IRR',5664000,566400,10,0,6230400,@lines,@utc,0);

IF (SELECT SUM(PackagePrice) FROM dbo.ClinicReserveItems WHERE ClinicReserveId=54 AND Status<>3)<>6230400
 OR (SELECT SUM(OnlineAmount) FROM dbo.ClinicReserveItems WHERE ClinicReserveId=54 AND Status<>3)<>500000
 OR (SELECT COUNT(*) FROM dbo.ClinicReserveItems WHERE ClinicReserveId=54 AND Status<>3)<>7
 OR (SELECT SUM(CASE WHEN IsIncrease=1 THEN Amount ELSE -Amount END) FROM dbo.Wallets WHERE UserId=20318 AND Deleted=0 AND Painding=0)<>0
 OR EXISTS(SELECT 1 FROM dbo.ClinicReserves WHERE Id=54 AND (Status<>1 OR DoneDate IS NOT NULL OR FinalCommissionApplied<>0))
 THROW 51000,'Repair verification failed; rollback required',1;
