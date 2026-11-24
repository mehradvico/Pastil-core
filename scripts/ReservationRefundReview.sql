BEGIN TRANSACTION;
ALTER TABLE dbo.ReserveInvoices ALTER COLUMN ContentType nvarchar(120) NOT NULL;
ALTER TABLE dbo.ReserveInvoices ADD
 DiscountAmount decimal(18,2) NULL, FinalAmount decimal(18,2) NULL,
 FinancialsConfirmedAt datetime2 NULL, FinancialsConfirmedByUserId bigint NULL,
 InvoiceCurrency nvarchar(3) NULL, LineItemsJson nvarchar(max) NULL,
 Subtotal decimal(18,2) NULL, TaxAmount decimal(18,2) NULL, TaxPercent decimal(9,4) NULL;
CREATE TABLE dbo.ReservationRefundRequests(
 Id bigint IDENTITY NOT NULL CONSTRAINT PK_ReservationRefundRequests PRIMARY KEY,
 Kind nvarchar(16) NOT NULL,ReserveId bigint NOT NULL,UserId bigint NOT NULL,Amount float NOT NULL,
 SourceKey nvarchar(450) NOT NULL,Reason nvarchar(2000) NULL,Status nvarchar(16) NOT NULL,
 CreatedAt datetime2 NOT NULL,DueAt datetime2 NULL,DecidedAt datetime2 NULL,DecidedByUserId bigint NULL,
 DecisionNote nvarchar(2000) NULL,WalletId bigint NULL,NoticeNotifiedAt datetime2 NULL
);
CREATE INDEX IX_ReservationRefundRequests_Kind_ReserveId_CreatedAt ON dbo.ReservationRefundRequests(Kind,ReserveId,CreatedAt);
CREATE UNIQUE INDEX IX_ReservationRefundRequests_SourceKey ON dbo.ReservationRefundRequests(SourceKey);
CREATE INDEX IX_ReservationRefundRequests_Status_NoticeNotifiedAt ON dbo.ReservationRefundRequests(Status,NoticeNotifiedAt);
IF NOT EXISTS(SELECT 1 FROM dbo.NoticeTypes WHERE Label=N'ReservationRefund.Pending')
 INSERT dbo.NoticeTypes(Label,Title,Name,NavigationTemplate,Importance,IsActive)
 VALUES(N'ReservationRefund.Pending',N'تأیید بازپرداخت رزرو {kind} #{reserveId}',
 N'{elapsed}بازپرداخت {amount} تومان منتظر تأیید ادمین است. علت: {reason}',N'{url}',3,1);
ELSE UPDATE dbo.NoticeTypes SET Importance=3,IsActive=1,NavigationTemplate=N'{url}' WHERE Label=N'ReservationRefund.Pending';
INSERT dbo.__EFMigrationsHistory(MigrationId,ProductVersion) VALUES(N'20261121194902_ReservationRefundReviewInvoiceFinancials',N'9.0.0');
COMMIT;
