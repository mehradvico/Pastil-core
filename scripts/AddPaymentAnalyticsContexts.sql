/* PREPARED ONLY: review/apply before AnalyticsAttribution:CaptureSession=true.
   Does not alter payments, create paid events, backfill identities, or enable any flag.
   AnonymousId/SessionId are consented opaque SDK identifiers; no contact or client UserId is stored.
   Reader account needs SELECT only on approved analytic views, not this write table.
*/
SET XACT_ABORT ON;
IF OBJECT_ID(N'dbo.PaymentAnalyticsContexts', N'U') IS NOT NULL
BEGIN
    DECLARE @contextObject int = OBJECT_ID(N'dbo.PaymentAnalyticsContexts', N'U');
    IF (SELECT COUNT(*) FROM sys.columns WHERE object_id=@contextObject)<>6
        OR (SELECT COUNT(*) FROM sys.columns WHERE object_id=@contextObject AND is_nullable=0 AND (
        name='PaymentId' AND TYPE_NAME(system_type_id)='bigint'
        OR name IN ('AnonymousId','SessionId') AND TYPE_NAME(system_type_id)='varchar' AND max_length=34 AND collation_name='Latin1_General_100_BIN2'
        OR name='Consent' AND TYPE_NAME(system_type_id)='tinyint'
        OR name IN ('ObservedAtUtc','CapturedAtUtc') AND TYPE_NAME(system_type_id)='datetime2'))<>6
        THROW 51000, 'Existing PaymentAnalyticsContexts shape does not match; review before enabling capture.', 1;
    IF NOT EXISTS (SELECT 1 FROM sys.key_constraints WHERE parent_object_id=@contextObject AND type='PK' AND name='PK_PaymentAnalyticsContexts')
        OR NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE parent_object_id=@contextObject AND referenced_object_id=OBJECT_ID(N'dbo.Payments') AND name='FK_PaymentAnalyticsContexts_Payments')
        OR (SELECT COUNT(*) FROM sys.check_constraints WHERE parent_object_id=@contextObject AND is_disabled=0 AND is_not_trusted=0 AND name IN ('CK_PaymentAnalyticsContexts_Consent','CK_PaymentAnalyticsContexts_Ids','CK_PaymentAnalyticsContexts_Time'))<>3
        THROW 51000, 'Existing PaymentAnalyticsContexts constraints need review before enabling capture.', 1;
END;
IF OBJECT_ID(N'dbo.PaymentAnalyticsContexts', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.PaymentAnalyticsContexts (
        PaymentId bigint NOT NULL CONSTRAINT PK_PaymentAnalyticsContexts PRIMARY KEY,
        AnonymousId varchar(34) COLLATE Latin1_General_100_BIN2 NOT NULL,
        SessionId varchar(34) COLLATE Latin1_General_100_BIN2 NOT NULL,
        Consent tinyint NOT NULL,
        ObservedAtUtc datetime2 NOT NULL,
        CapturedAtUtc datetime2 NOT NULL,
        CONSTRAINT FK_PaymentAnalyticsContexts_Payments FOREIGN KEY (PaymentId) REFERENCES dbo.Payments(Id),
        CONSTRAINT CK_PaymentAnalyticsContexts_Consent CHECK (Consent IN (2,3)),
        CONSTRAINT CK_PaymentAnalyticsContexts_Ids CHECK (
            DATALENGTH(AnonymousId)=34 AND LEFT(AnonymousId,2)='a_' AND SUBSTRING(AnonymousId,3,32) NOT LIKE '%[^0-9a-f]%'
            AND SUBSTRING(AnonymousId,3,32)<>REPLICATE('0',32)
            AND DATALENGTH(SessionId)=34 AND LEFT(SessionId,2)='s_' AND SUBSTRING(SessionId,3,32) NOT LIKE '%[^0-9a-f]%'
            AND SUBSTRING(SessionId,3,32)<>REPLICATE('0',32)),
        CONSTRAINT CK_PaymentAnalyticsContexts_Time CHECK (ObservedAtUtc>=DATEADD(minute,-30,CapturedAtUtc) AND ObservedAtUtc<=DATEADD(second,60,CapturedAtUtc))
    );
    CREATE INDEX IX_PaymentAnalyticsContexts_SessionId ON dbo.PaymentAnalyticsContexts(SessionId);
END;
