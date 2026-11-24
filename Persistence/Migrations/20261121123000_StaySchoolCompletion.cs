using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Persistence.Context;

#nullable disable
namespace Persistence.Migrations
{
    [DbContext(typeof(DataBaseContext)), Migration("20261121123000_StaySchoolCompletion")]
    public class StaySchoolCompletion : Migration
    {
        protected override void Up(MigrationBuilder m)
        {
            foreach (var table in new[] { "PansionReserves", "SchoolReserves" })
            {
                m.AddColumn<double>("FinalAmount", table, "float", nullable: true);
                m.AddColumn<double>("ReceivedAtVenue", table, "float", nullable: false, defaultValue: 0d);
                m.AddColumn<double>("DebtAmount", table, "float", nullable: false, defaultValue: 0d);
                m.AddColumn<bool>("NotReceived", table, "bit", nullable: false, defaultValue: false);
                m.AddColumn<bool>("FinalCommissionApplied", table, "bit", nullable: false, defaultValue: false);
                m.AddColumn<bool>("DebtPaidByWallet", table, "bit", nullable: false, defaultValue: false);
                m.AddColumn<string>("CompleteDetail", table, "nvarchar(max)", nullable: true);
                m.AddColumn<long>("CompletedByUserId", table, "bigint", nullable: true);
                m.AddColumn<System.DateTime>("DoneDate", table, "datetime2", nullable: true);
                m.AddColumn<System.DateTime>("DebtPaidDate", table, "datetime2", nullable: true);
                m.AddColumn<decimal>("CommissionPercent", table, "decimal(18,2)", nullable: false, defaultValue: 0m);
            }
            m.AddColumn<System.DateTime>("ScheduledAt", "SchoolReserves", "datetime2", nullable: true);
            m.CreateTable("ReserveExtraPackages", t => new
            {
                Id = t.Column<long>("bigint", nullable: false).Annotation("SqlServer:Identity", "1, 1"),
                Kind = t.Column<string>("nvarchar(20)", maxLength: 20, nullable: false),
                VenueId = t.Column<long>("bigint", nullable: false),
                Name = t.Column<string>("nvarchar(300)", maxLength: 300, nullable: false),
                Price = t.Column<double>("float", nullable: false),
                Active = t.Column<bool>("bit", nullable: false)
            }, constraints: t => t.PrimaryKey("PK_ReserveExtraPackages", x => x.Id));
            m.CreateIndex("IX_ReserveExtraPackages_Kind_VenueId", "ReserveExtraPackages", new[] { "Kind", "VenueId" });
            m.CreateTable("ReserveExtraPackageItems", t => new
            {
                Id = t.Column<long>("bigint", nullable: false).Annotation("SqlServer:Identity", "1, 1"),
                Kind = t.Column<string>("nvarchar(20)", maxLength: 20, nullable: false),
                ReserveId = t.Column<long>("bigint", nullable: false),
                PackageId = t.Column<long>("bigint", nullable: false),
                Name = t.Column<string>("nvarchar(300)", maxLength: 300, nullable: false),
                Price = t.Column<double>("float", nullable: false),
                Removed = t.Column<bool>("bit", nullable: false),
                RemovalReason = t.Column<string>("nvarchar(1000)", maxLength: 1000, nullable: true),
                ChangedByUserId = t.Column<long>("bigint", nullable: false),
                ChangedAt = t.Column<System.DateTime>("datetime2", nullable: false)
            }, constraints: t => t.PrimaryKey("PK_ReserveExtraPackageItems", x => x.Id));
            m.CreateIndex("IX_ReserveExtraPackageItems_Kind_ReserveId", "ReserveExtraPackageItems", new[] { "Kind", "ReserveId" });
        }
        protected override void Down(MigrationBuilder m)
        {
            m.DropTable("ReserveExtraPackages"); m.DropTable("ReserveExtraPackageItems");
            m.DropColumn("ScheduledAt", "SchoolReserves");
            foreach (var table in new[] { "PansionReserves", "SchoolReserves" })
                foreach (var column in new[] { "FinalAmount", "ReceivedAtVenue", "DebtAmount", "NotReceived", "FinalCommissionApplied",
                    "DebtPaidByWallet", "CompleteDetail", "CompletedByUserId", "DoneDate", "DebtPaidDate", "CommissionPercent" })
                    m.DropColumn(column, table);
        }
    }
}
