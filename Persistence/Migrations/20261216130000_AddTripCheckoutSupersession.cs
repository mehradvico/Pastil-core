using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Persistence.Context;
using System;

namespace Persistence.Migrations;

[DbContext(typeof(DataBaseContext))]
[Migration("20261216130000_AddTripCheckoutSupersession")]
public sealed class AddTripCheckoutSupersession : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "TripCheckoutSupersededAt", table: "Payments", type: "datetimeoffset", nullable: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(name: "TripCheckoutSupersededAt", table: "Payments");
    }
}
