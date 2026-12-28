using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Persistence.Context;

namespace Persistence.Migrations;

[DbContext(typeof(DataBaseContext))]
[Migration("20261228120000_RetireInStorePickup")]
public sealed class RetireInStorePickup : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        UPDATE dbo.Codes
        SET Active = 0
        WHERE Label = N'DeliveryType_InStore' AND Active = 1;

        UPDATE delivery
        SET Active = 0
        FROM dbo.Deliveries AS delivery
        INNER JOIN dbo.Codes AS code ON code.Id = delivery.DeliveryTypeId
        WHERE code.Label = N'DeliveryType_InStore' AND delivery.Active = 1 AND delivery.Deleted = 0;
        """);

    // The previous activation state of each store is unknown on rollback.
    protected override void Down(MigrationBuilder migrationBuilder) { }
}
