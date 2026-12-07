using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Persistence.Context;

namespace Persistence.Migrations
{
    [DbContext(typeof(DataBaseContext))]
    [Migration("20261206120000_AutomaticVenueServiceDiscount")]
    public partial class AutomaticVenueServiceDiscount : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>("IsAutomatic", "Rebate", type: "bit", nullable: false, defaultValue: false);
            // Existing payment attempts retain their original reservation-wide funding allocation.
            foreach (var table in new[] { "ClinicReserves", "CoachReserves", "GroomerReserves" })
                migrationBuilder.AddColumn<bool>("ServiceRebateQuoted", table, type: "bit", nullable: false, defaultValue: false);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn("IsAutomatic", "Rebate");
            foreach (var table in new[] { "ClinicReserves", "CoachReserves", "GroomerReserves" })
                migrationBuilder.DropColumn("ServiceRebateQuoted", table);
        }
    }
}
