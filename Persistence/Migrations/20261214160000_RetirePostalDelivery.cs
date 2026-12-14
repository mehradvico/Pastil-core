using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Persistence.Context;

namespace Persistence.Migrations;

[DbContext(typeof(DataBaseContext))]
[Migration("20261214160000_RetirePostalDelivery")]
public sealed class RetirePostalDelivery : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        UPDATE delivery
        SET Active = 0
        FROM dbo.Deliveries AS delivery
        INNER JOIN dbo.Codes AS code ON code.Id = delivery.DeliveryTypeId
        WHERE code.Label = N'DeliveryType_Post'
          AND delivery.Active = 1
          AND delivery.Deleted = 0;

        UPDATE dbo.Codes
        SET Active = 0
        WHERE Label = N'DeliveryType_Post'
          AND Active = 1;
        """);

    // A rollback must not reactivate methods a store previously disabled.
    protected override void Down(MigrationBuilder migrationBuilder) { }
}
