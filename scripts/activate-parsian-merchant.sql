-- اجرا در SQLCMD mode با متغیرهای ParsianLoginAccount و ParsianTerminalKey.
-- LoginAccount وب‌سرویس در Username ذخیره می‌شود؛ ایمیل پنل گزارش‌گیری نیست.
-- مقدار خام یا enc:v1 پذیرفته می‌شود؛ MerchantService مقدار خام را در اولین استفاده رمزنگاری می‌کند.
-- Security:MerchantEncryptionKey باید در API و Payment تنظیم و یکسان باشد.
-- اطلاعات پذیرنده را در فایل‌های tracked ثبت نکنید. خروجی این اسکریپت فاقد اطلاعات محرمانه است.
:On Error exit
SET XACT_ABORT ON;
DECLARE @LoginAccount nvarchar(512) = N'$(ParsianLoginAccount)';
DECLARE @TerminalKey nvarchar(512) = N'$(ParsianTerminalKey)';

IF NULLIF(LTRIM(RTRIM(@LoginAccount)), N'') IS NULL
    OR @LoginAccount LIKE N'%' + N'$' + N'(%'
    OR NULLIF(LTRIM(RTRIM(@TerminalKey)), N'') IS NULL
    OR @TerminalKey LIKE N'%' + N'$' + N'(%'
    THROW 50001, 'Parsian merchant credentials must be supplied.', 1;

BEGIN TRANSACTION;
UPDATE dbo.Merchants
SET Username = @LoginAccount,
    TerminalKey = @TerminalKey,
    Password = NULL,
    PrivateKey = NULL,
    MerchantNo = NULL,
    Active = 1
WHERE Id = 2 AND BankId = 2;

IF @@ROWCOUNT <> 1
BEGIN
    ROLLBACK TRANSACTION;
    THROW 50002, 'Expected Parsian merchant was not found. No changes applied.', 1;
END;
COMMIT TRANSACTION;

SELECT Id, BankId, Active FROM dbo.Merchants WHERE Id = 2 AND BankId = 2;
