using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Persistence.Context;

namespace Persistence.Migrations;

[DbContext(typeof(DataBaseContext))]
[Migration("20261217100000_AddCatalogSearchIndexes")]
public class AddCatalogSearchIndexes : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateIndex(
            name: "IX_Products_PublicSearch_Id",
            table: "Products",
            column: "Id",
            filter: "[Deleted] = 0 AND [Active] = 1")
            .Annotation("SqlServer:Include", new[] { "StatusId", "Price", "PictureId" });

        migrationBuilder.CreateIndex(
            name: "IX_ProductItems_StoreId_ProductId",
            table: "ProductItems",
            columns: new[] { "StoreId", "ProductId" })
            .Annotation("SqlServer:Include", new[] { "Deleted", "Active", "SystemActive", "Quantity", "Price" });

        migrationBuilder.CreateIndex(
            name: "IX_GroomerReserves_Paid_GroomerId_Id",
            table: "GroomerReserves",
            columns: new[] { "GroomerId", "Id" },
            descending: new[] { false, true },
            filter: "[IsReserved] = 1")
            .Annotation("SqlServer:Include", new[] { "OwnerDecision", "DoDate", "IsCancel", "Status" });

        migrationBuilder.CreateIndex(
            name: "IX_ClinicReserves_Paid_ClinicId_Id",
            table: "ClinicReserves",
            columns: new[] { "ClinicId", "Id" },
            descending: new[] { false, true },
            filter: "[IsReserved] = 1")
            .Annotation("SqlServer:Include", new[] { "OwnerDecision", "DoDate", "IsCancel", "Status" });
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex("IX_ClinicReserves_Paid_ClinicId_Id", "ClinicReserves");
        migrationBuilder.DropIndex("IX_GroomerReserves_Paid_GroomerId_Id", "GroomerReserves");
        migrationBuilder.DropIndex("IX_ProductItems_StoreId_ProductId", "ProductItems");
        migrationBuilder.DropIndex("IX_Products_PublicSearch_Id", "Products");
    }
}
