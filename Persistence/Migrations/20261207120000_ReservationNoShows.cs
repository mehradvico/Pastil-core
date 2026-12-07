using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Persistence.Context;
using System;

namespace Persistence.Migrations;

[DbContext(typeof(DataBaseContext)), Migration("20261207120000_ReservationNoShows")]
public sealed class ReservationNoShows : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable("ReservationNoShows", columns: table => new
        {
            Kind = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false),
            ReserveId = table.Column<long>(type: "bigint", nullable: false),
            ReserveCreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
            AdminUserId = table.Column<long>(type: "bigint", nullable: false),
            DecidedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
            Reason = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
            RetainedAmount = table.Column<double>(type: "float", nullable: false)
        }, constraints: table => table.PrimaryKey("PK_ReservationNoShows", r => new { r.Kind, r.ReserveId }));
        migrationBuilder.CreateIndex("IX_ReservationNoShows_ReserveCreatedAt", "ReservationNoShows", "ReserveCreatedAt");
    }

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.DropTable("ReservationNoShows");
}
