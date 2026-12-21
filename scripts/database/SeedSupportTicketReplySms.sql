-- قالب SupportTicketReply را در حساب کاوه‌نگار متصل به پاستیل ثبت و تأیید کنید.
SET XACT_ABORT ON;
BEGIN TRANSACTION;

DECLARE @TemplateName nvarchar(100) = N'SupportTicketReply';
DECLARE @Title nvarchar(200) = N'پاسخ تیکت پشتیبانی';
DECLARE @Pattern nvarchar(500) = N'تیکت شما در اپ پاستیل پاسخ داده شد.'
    + NCHAR(10) + N'https://app.pastil.pet/support/%token';

IF NOT EXISTS (SELECT 1 FROM dbo.MessageTypes WITH (UPDLOCK, HOLDLOCK) WHERE Label = @TemplateName)
    INSERT dbo.MessageTypes (Name, Label, Body, Description, Pattern)
    VALUES (@Title, @TemplateName, @Pattern, @Title, @Pattern);
ELSE
    UPDATE dbo.MessageTypes
    SET Name = @Title, Body = @Pattern, Description = @Title, Pattern = @Pattern
    WHERE Label = @TemplateName;

DECLARE @LookupNumberId bigint = (
    SELECT TOP (1) number.Id
    FROM dbo.SmsNumbers number
    JOIN dbo.SmsProviders provider ON provider.Id = number.SmsProviderId
    WHERE provider.Label = N'KavenegarLookup' AND NULLIF(LTRIM(RTRIM(number.ApiKey)), N'') IS NOT NULL
    ORDER BY CASE WHEN EXISTS (
        SELECT 1 FROM dbo.SmsSettings otpSetting
        JOIN dbo.MessageTypes otpType ON otpType.Id = otpSetting.SmsTypeId
        WHERE otpSetting.SmsNumberId = number.Id AND otpType.Label = N'Otp'
    ) THEN 0 ELSE 1 END, number.Id
);

IF @LookupNumberId IS NOT NULL
BEGIN
    UPDATE setting SET SmsNumberId = @LookupNumberId
    FROM dbo.SmsSettings setting
    JOIN dbo.MessageTypes messageType ON messageType.Id = setting.SmsTypeId
    WHERE messageType.Label = @TemplateName AND setting.SmsNumberId <> @LookupNumberId;

    INSERT dbo.SmsSettings (SmsTypeId, SmsNumberId)
    SELECT messageType.Id, @LookupNumberId
    FROM dbo.MessageTypes messageType
    WHERE messageType.Label = @TemplateName
      AND NOT EXISTS (SELECT 1 FROM dbo.SmsSettings setting WHERE setting.SmsTypeId = messageType.Id);
END
ELSE
    PRINT N'خط کاوه‌نگار Lookup پیدا نشد. بعد از تنظیم خط، اسکریپت را دوباره اجرا کنید.';

COMMIT TRANSACTION;
