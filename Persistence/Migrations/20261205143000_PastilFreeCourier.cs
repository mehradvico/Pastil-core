using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Persistence.Context;

namespace Persistence.Migrations;

[DbContext(typeof(DataBaseContext)), Migration("20261205143000_PastilFreeCourier")]
public class PastilFreeCourier : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<double>("PastilDeliveryDiscount", "Carts", "float", nullable: false, defaultValue: 0d);
        migrationBuilder.AddColumn<double>("PastilDeliveryDiscount", "ProductOrders", "float", nullable: false, defaultValue: 0d);
        migrationBuilder.AddColumn<double>("DeliveryDiscount", "CartStores", "float", nullable: false, defaultValue: 0d);
        migrationBuilder.AddColumn<double>("DeliveryDiscount", "ProductOrderStores", "float", nullable: false, defaultValue: 0d);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn("PastilDeliveryDiscount", "Carts");
        migrationBuilder.DropColumn("PastilDeliveryDiscount", "ProductOrders");
        migrationBuilder.DropColumn("DeliveryDiscount", "CartStores");
        migrationBuilder.DropColumn("DeliveryDiscount", "ProductOrderStores");
    }
}
