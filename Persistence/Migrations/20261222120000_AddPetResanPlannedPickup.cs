using System;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Persistence.Context;

namespace Persistence.Migrations;

[DbContext(typeof(DataBaseContext))]
[Migration("20261222120000_AddPetResanPlannedPickup")]
public sealed class AddPetResanPlannedPickup : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>("VenueEstimatedWaitingMinutes", "Trips", type: "int", nullable: true);
        migrationBuilder.AddColumn<DateTimeOffset>("VenuePlannedPickupAt", "Trips", type: "datetimeoffset", nullable: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn("VenuePlannedPickupAt", "Trips");
        migrationBuilder.DropColumn("VenueEstimatedWaitingMinutes", "Trips");
    }
}
