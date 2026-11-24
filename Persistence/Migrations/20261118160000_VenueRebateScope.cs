using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Persistence.Context;

#nullable disable

namespace Persistence.Migrations
{
    [DbContext(typeof(DataBaseContext))]
    [Migration("20261118160000_VenueRebateScope")]
    public partial class VenueRebateScope : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>("ScopeType", "Rebate", type: "int", nullable: true);
            migrationBuilder.AddColumn<long>("ScopeId", "Rebate", type: "bigint", nullable: true);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn("ScopeId", "Rebate");
            migrationBuilder.DropColumn("ScopeType", "Rebate");
        }
    }
}
