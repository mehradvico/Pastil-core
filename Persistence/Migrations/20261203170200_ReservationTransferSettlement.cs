using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Persistence.Context;

namespace Persistence.Migrations;

[DbContext(typeof(DataBaseContext)), Migration("20261203170200_ReservationTransferSettlement")]
public class AddReservationTransferSettlement : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql(@"
        ALTER TABLE dbo.Payments ADD TransferVerificationStartedAt datetime2 NULL;
        CREATE TABLE dbo.ReservationTransferSettlements (
            TransferId bigint NOT NULL PRIMARY KEY REFERENCES dbo.ReservationTransfers(Id), Kind nvarchar(12) NOT NULL, ReserveId bigint NOT NULL,
            BookerId bigint NOT NULL, OriginalPaid float NOT NULL, TotalPrice float NOT NULL,
            RequiredDeposit float NOT NULL, NetPaidAtTransfer float NOT NULL, ReceivedAmount float NOT NULL,
            ReceivedAt datetime2 NULL, PaymentId bigint NULL REFERENCES dbo.Payments(Id),
            CashReceivedBy bigint NULL, CashVenueId bigint NULL, CashProviderId bigint NULL,
            CashSettlementId bigint NULL REFERENCES dbo.Settlements(Id),
            CHECK (TotalPrice >= RequiredDeposit AND RequiredDeposit >= 0 AND OriginalPaid >= 0 AND ReceivedAmount >= 0),
            CHECK ((ReceivedAmount = 0 AND ReceivedAt IS NULL AND PaymentId IS NULL AND CashReceivedBy IS NULL)
                OR (ReceivedAmount > 0 AND ReceivedAt IS NOT NULL AND
                    ((PaymentId IS NOT NULL AND CashReceivedBy IS NULL) OR
                     (PaymentId IS NULL AND CashReceivedBy IS NOT NULL AND CashVenueId IS NOT NULL AND CashProviderId IS NOT NULL))))
        );
        CREATE INDEX IX_ReservationTransferSettlements_Kind_ReserveId_TransferId
            ON dbo.ReservationTransferSettlements(Kind,ReserveId,TransferId);
        CREATE INDEX IX_ReservationTransferSettlements_CashProviderId_Kind_CashSettlementId
            ON dbo.ReservationTransferSettlements(CashProviderId,Kind,CashSettlementId);
        CREATE INDEX IX_ReservationTransferSettlements_CashSettlementId ON dbo.ReservationTransferSettlements(CashSettlementId);
        CREATE UNIQUE INDEX IX_ReservationTransferSettlements_PaymentId ON dbo.ReservationTransferSettlements(PaymentId) WHERE PaymentId IS NOT NULL;");

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable("ReservationTransferSettlements");
        migrationBuilder.DropColumn("TransferVerificationStartedAt", "Payments");
    }
}
