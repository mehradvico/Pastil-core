using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Persistence.Context;

namespace Persistence.Migrations;

[DbContext(typeof(DataBaseContext))]
[Migration("20261224120000_AddTripCallSession")]
public sealed class AddTripCallSession : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<long>("TripId", "OnlineSessions", type: "bigint", nullable: true);
        migrationBuilder.CreateIndex("IX_OnlineSessions_TripId", "OnlineSessions", "TripId", filter: "[TripId] IS NOT NULL");
    }
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex("IX_OnlineSessions_TripId", "OnlineSessions");
        migrationBuilder.DropColumn("TripId", "OnlineSessions");
    }
}
