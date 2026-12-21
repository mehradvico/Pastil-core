using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Persistence.Context;

namespace Persistence.Migrations;

[DbContext(typeof(DataBaseContext))]
[Migration("20261218110000_AddMemoryLocation")]
public sealed class AddMemoryLocation : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<double>("Latitude", "Memories", type: "float", nullable: true);
        migrationBuilder.AddColumn<double>("Longitude", "Memories", type: "float", nullable: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn("Latitude", "Memories");
        migrationBuilder.DropColumn("Longitude", "Memories");
    }
}
