using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Persistence.Context;

#nullable disable

namespace Persistence.Migrations
{
    [DbContext(typeof(DataBaseContext))]
    [Migration("20261118150000_ProductItemConditionAndExpiry")]
    public partial class ProductItemConditionAndExpiry : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>("ExpiryRange", "ProductItems", type: "int", nullable: true);
            migrationBuilder.AddColumn<int>("ConditionStatus", "ProductItems", type: "int", nullable: true);
            migrationBuilder.AddColumn<string>("ConditionDescription", "ProductItems", type: "nvarchar(500)", maxLength: 500, nullable: true);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn("ConditionDescription", "ProductItems");
            migrationBuilder.DropColumn("ConditionStatus", "ProductItems");
            migrationBuilder.DropColumn("ExpiryRange", "ProductItems");
        }
    }
}
