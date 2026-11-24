-- بعد از تأیید هفت قالب کاوه‌نگار اجرا شود؛ فقط داده، بدون تغییر ساختار جدول. تکرارپذیر.
SET NOCOUNT ON;
SET XACT_ABORT ON;
BEGIN TRANSACTION;
DECLARE @SmsNumberId bigint = (
 SELECT TOP 1 n.Id FROM SmsNumbers n JOIN SmsProviders p ON p.Id=n.SmsProviderId
 WHERE p.Label=N'KavenegarLookup'
 ORDER BY CASE WHEN EXISTS (SELECT 1 FROM SmsSettings s JOIN MessageTypes m ON m.Id=s.SmsTypeId WHERE s.SmsNumberId=n.Id AND m.Label=N'Otp') THEN 0 ELSE 1 END, n.Id);
IF @SmsNumberId IS NULL THROW 51001, N'شماره ارسال کاوه‌نگار Lookup تنظیم نشده است.', 1;
DECLARE @Templates TABLE (Label nvarchar(100), Title nvarchar(200), Body nvarchar(1000));
INSERT INTO @Templates VALUES
(N'AdminNewProductOrder', N'سفارش جدید', N'ادمین پاستیل'+NCHAR(10)+N'سفارش جدید'+NCHAR(10)+N'خریدار: %token2'+NCHAR(10)+N'فروشگاه: %token3'+NCHAR(10)+N'شماره سفارش: %token'),
(N'AdminNewClinicReserve', N'رزرو جدید کلینیک', N'ادمین پاستیل'+NCHAR(10)+N'رزرو جدید کلینیک'+NCHAR(10)+N'رزروکننده: %token2'+NCHAR(10)+N'کلینیک: %token3'+NCHAR(10)+N'شماره رزرو: %token'),
(N'AdminNewPansionReserve', N'رزرو جدید پانسیون', N'ادمین پاستیل'+NCHAR(10)+N'رزرو جدید پانسیون'+NCHAR(10)+N'رزروکننده: %token2'+NCHAR(10)+N'پانسیون: %token3'+NCHAR(10)+N'شماره رزرو: %token'),
(N'AdminNewCoachReserve', N'رزرو جدید مربی', N'ادمین پاستیل'+NCHAR(10)+N'رزرو جدید مربی'+NCHAR(10)+N'رزروکننده: %token2'+NCHAR(10)+N'مرکز مربی: %token3'+NCHAR(10)+N'شماره رزرو: %token'),
(N'AdminNewSchoolReserve', N'رزرو جدید مدرسه', N'ادمین پاستیل'+NCHAR(10)+N'رزرو جدید مدرسه'+NCHAR(10)+N'رزروکننده: %token2'+NCHAR(10)+N'مدرسه: %token3'+NCHAR(10)+N'شماره رزرو: %token'),
(N'AdminNewGroomerReserve', N'رزرو جدید آرایشگاه', N'ادمین پاستیل'+NCHAR(10)+N'رزرو جدید آرایشگاه'+NCHAR(10)+N'رزروکننده: %token2'+NCHAR(10)+N'آرایشگاه: %token3'+NCHAR(10)+N'شماره رزرو: %token'),
(N'AdminNewPetResanTrip', N'درخواست جدید پت‌رسان', N'ادمین پاستیل'+NCHAR(10)+N'درخواست جدید پت‌رسان'+NCHAR(10)+N'مسافر: %token2'+NCHAR(10)+N'مرکز یا نمایندگی: %token3'+NCHAR(10)+N'شماره سفر: %token');
INSERT INTO MessageTypes (Label, Name, Description, Body, Pattern)
 SELECT t.Label,t.Title,t.Title,t.Body,t.Body FROM @Templates t
 WHERE NOT EXISTS (SELECT 1 FROM MessageTypes m WHERE m.Label=t.Label);
UPDATE m SET Name=t.Title, Description=t.Title, Body=t.Body, Pattern=t.Body
 FROM MessageTypes m JOIN @Templates t ON t.Label=m.Label;
INSERT INTO SmsSettings (SmsNumberId, SmsTypeId)
 SELECT @SmsNumberId,m.Id FROM MessageTypes m JOIN @Templates t ON t.Label=m.Label
 WHERE NOT EXISTS (SELECT 1 FROM SmsSettings s WHERE s.SmsTypeId=m.Id);
UPDATE s SET SmsNumberId=@SmsNumberId FROM SmsSettings s
 JOIN MessageTypes m ON m.Id=s.SmsTypeId JOIN @Templates t ON t.Label=m.Label;
SELECT m.Label,s.SmsNumberId FROM MessageTypes m JOIN @Templates t ON t.Label=m.Label JOIN SmsSettings s ON s.SmsTypeId=m.Id;
COMMIT;

