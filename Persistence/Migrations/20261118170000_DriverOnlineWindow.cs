using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Persistence.Context;

#nullable disable
namespace Persistence.Migrations
{
    [DbContext(typeof(DataBaseContext))]
    [Migration("20261118170000_DriverOnlineWindow")]
    public partial class DriverOnlineWindow : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder) =>
            migrationBuilder.AddColumn<System.DateTime>("OnlineExpiresAtUtc", "Drivers", type: "datetime2", nullable: true);

        protected override void Down(MigrationBuilder migrationBuilder) =>
            migrationBuilder.DropColumn("OnlineExpiresAtUtc", "Drivers");
    }
}
