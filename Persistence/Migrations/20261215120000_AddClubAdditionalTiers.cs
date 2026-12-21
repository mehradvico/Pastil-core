using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Persistence.Context;

namespace Persistence.Migrations
{
    [DbContext(typeof(DataBaseContext))]
    [Migration("20261215120000_AddClubAdditionalTiers")]
    public class AddClubAdditionalTiers : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
            => migrationBuilder.AddColumn<string>("AdditionalTiersJson", "ClubLoyaltySettings", type: "nvarchar(max)", nullable: true);

        protected override void Down(MigrationBuilder migrationBuilder)
            => migrationBuilder.DropColumn("AdditionalTiersJson", "ClubLoyaltySettings");
    }
}
