using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Persistence.Context;

#nullable disable
namespace Persistence.Migrations
{
    [DbContext(typeof(DataBaseContext)), Migration("20261122210000_ProductOrderDiscountFundingSnapshot")]
    public class ProductOrderDiscountFundingSnapshot : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>("RebateSiteFundedPercent", "ProductOrders", "decimal(5,2)", nullable: true);
            migrationBuilder.AddColumn<decimal>("CommissionPercent", "ProductOrderStores", "decimal(18,2)", nullable: true);
            // Do not infer historical sponsorship from mutable current coupon settings.
            migrationBuilder.AddColumn<double>("SiteFundedDiscount", "ProductOrders", "float", nullable: true);
            migrationBuilder.AddColumn<double>("ProviderFundedDiscount", "ProductOrders", "float", nullable: true);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn("RebateSiteFundedPercent", "ProductOrders");
            migrationBuilder.DropColumn("CommissionPercent", "ProductOrderStores");
            migrationBuilder.DropColumn("SiteFundedDiscount", "ProductOrders");
            migrationBuilder.DropColumn("ProviderFundedDiscount", "ProductOrders");
        }
    }
}
