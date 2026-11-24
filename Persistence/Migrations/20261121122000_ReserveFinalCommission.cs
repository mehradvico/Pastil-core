using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Persistence.Context;

#nullable disable
namespace Persistence.Migrations
{
    [DbContext(typeof(DataBaseContext))]
    [Migration("20261121122000_ReserveFinalCommission")]
    public class ReserveFinalCommission : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            foreach (var table in new[] { "ClinicReserves", "CoachReserves", "GroomerReserves", "CompanionReserves" })
                migrationBuilder.AddColumn<bool>("FinalCommissionApplied", table, type: "bit", nullable: false, defaultValue: false);
        }
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            foreach (var table in new[] { "ClinicReserves", "CoachReserves", "GroomerReserves", "CompanionReserves" })
                migrationBuilder.DropColumn("FinalCommissionApplied", table);
        }
    }
}
