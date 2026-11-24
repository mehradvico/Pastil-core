/* Prepared only. Review/apply before enabling AnalyticsAttribution:Enabled on the Pastil API.
   No customer identity or browser identifiers are stored here. Existing payments remain unchanged. */
IF OBJECT_ID(N'dbo.PaymentLinkAttributions', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.PaymentLinkAttributions (
        PaymentId bigint NOT NULL CONSTRAINT PK_PaymentLinkAttributions PRIMARY KEY,
        VendorKind varchar(12) NOT NULL,
        VendorId bigint NOT NULL,
        LinkId uniqueidentifier NOT NULL,
        CapturedAtUtc datetime2 NOT NULL,
        CONSTRAINT FK_PaymentLinkAttributions_Payments FOREIGN KEY (PaymentId) REFERENCES dbo.Payments(Id),
        CONSTRAINT CK_PaymentLinkAttributions_Vendor CHECK (VendorId > 0 AND VendorKind IN ('store','clinic','groomer','coach','school','pansion'))
    );
    CREATE INDEX IX_PaymentLinkAttributions_VendorKind_VendorId_LinkId
        ON dbo.PaymentLinkAttributions(VendorKind, VendorId, LinkId);
END;
