using System;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Persistence.Context;

namespace Persistence.Migrations
{
    [DbContext(typeof(DataBaseContext))]
    [Migration("20261130160000_TipaxShipmentLifecycle")]
    public class TipaxShipmentLifecycle : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>("TipaxTraceCode", "Shipments", "nvarchar(64)", maxLength: 64, nullable: true);
            migrationBuilder.AddColumn<string>("TipaxCorrelationId", "Shipments", "nvarchar(128)", maxLength: 128, nullable: true);
            migrationBuilder.AddColumn<string>("TipaxCarrierStatus", "Shipments", "nvarchar(200)", maxLength: 200, nullable: true);
            migrationBuilder.AddColumn<DateTime>("TipaxLastCheckedAtUtc", "Shipments", "datetime2", nullable: true);
            migrationBuilder.AddColumn<DateTime>("TipaxStatusAtUtc", "Shipments", "datetime2", nullable: true);
            migrationBuilder.AddColumn<DateTime>("TipaxCancelAttemptAtUtc", "Shipments", "datetime2", nullable: true);
            migrationBuilder.CreateIndex("IX_Shipments_TipaxTraceCode", "Shipments", "TipaxTraceCode", unique: true, filter: "[TipaxTraceCode] IS NOT NULL");
            migrationBuilder.CreateIndex("IX_Shipments_TipaxCorrelationId", "Shipments", "TipaxCorrelationId", unique: true, filter: "[TipaxCorrelationId] IS NOT NULL");
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex("IX_Shipments_TipaxTraceCode", "Shipments");
            migrationBuilder.DropIndex("IX_Shipments_TipaxCorrelationId", "Shipments");
            foreach (var name in new[] { "TipaxTraceCode", "TipaxCorrelationId", "TipaxCarrierStatus", "TipaxLastCheckedAtUtc", "TipaxStatusAtUtc", "TipaxCancelAttemptAtUtc" })
                migrationBuilder.DropColumn(name, "Shipments");
        }
    }
}
