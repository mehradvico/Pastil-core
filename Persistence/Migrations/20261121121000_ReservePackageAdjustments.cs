using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Persistence.Context;

#nullable disable
namespace Persistence.Migrations
{
    [DbContext(typeof(DataBaseContext))]
    [Migration("20261121121000_ReservePackageAdjustments")]
    public partial class ReservePackageAdjustments : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ReservePackageAdjustments",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false).Annotation("SqlServer:Identity", "1, 1"),
                    Kind = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    ReserveId = table.Column<long>(type: "bigint", nullable: false),
                    PackageId = table.Column<long>(type: "bigint", nullable: false),
                    PackageName = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    Action = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: false),
                    PackagePrice = table.Column<double>(type: "float", nullable: false),
                    OnlineAmount = table.Column<double>(type: "float", nullable: false),
                    RefundAmount = table.Column<double>(type: "float", nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    ActorUserId = table.Column<long>(type: "bigint", nullable: false),
                    ByAdmin = table.Column<bool>(type: "bit", nullable: false),
                    CreatedAt = table.Column<System.DateTime>(type: "datetime2", nullable: false)
                }, constraints: table => table.PrimaryKey("PK_ReservePackageAdjustments", x => x.Id));
            migrationBuilder.CreateIndex("IX_ReservePackageAdjustments_Kind_ReserveId_CreatedAt",
                "ReservePackageAdjustments", new[] { "Kind", "ReserveId", "CreatedAt" });
        }

        protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.DropTable("ReservePackageAdjustments");
    }
}
