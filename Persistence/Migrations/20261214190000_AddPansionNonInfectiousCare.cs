using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Persistence.Context;

namespace Persistence.Migrations
{
    [DbContext(typeof(DataBaseContext))]
    [Migration("20261214190000_AddPansionNonInfectiousCare")]
    public class AddPansionNonInfectiousCare : Migration
    {
        private const string CareModeConstraint = "CK_Pansions_NonInfectiousCareMode";

        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsNonInfectiousCare",
                table: "Pansions",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddCheckConstraint(
                name: CareModeConstraint,
                table: "Pansions",
                sql: "[IsNonInfectiousCare] = 0 OR ([IsInfectious] = 0 AND ([IsDaycare] IS NULL OR [IsDaycare] = 0))");

            migrationBuilder.AddColumn<bool>(
                name: "PetDiseaseIsInfectious",
                table: "PansionReserves",
                type: "bit",
                nullable: true);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(name: "PetDiseaseIsInfectious", table: "PansionReserves");
            migrationBuilder.DropCheckConstraint(name: CareModeConstraint, table: "Pansions");
            migrationBuilder.DropColumn(name: "IsNonInfectiousCare", table: "Pansions");
        }
    }
}
