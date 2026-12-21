using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Persistence.Context;

namespace Persistence.Migrations;

[DbContext(typeof(DataBaseContext))]
[Migration("20261216110000_AddTripCheckout")]
public sealed class AddTripCheckout : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(name: "TripCheckoutDraft", table: "Payments", type: "nvarchar(max)", nullable: true);
        migrationBuilder.AddColumn<int>(name: "CheckoutRevision", table: "Trips", type: "int", nullable: false, defaultValue: 0);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(name: "CheckoutRevision", table: "Trips");
        migrationBuilder.DropColumn(name: "TripCheckoutDraft", table: "Payments");
    }
}
