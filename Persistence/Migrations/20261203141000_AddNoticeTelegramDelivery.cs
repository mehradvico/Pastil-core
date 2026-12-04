using System;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Persistence.Context;

namespace Persistence.Migrations;

[DbContext(typeof(DataBaseContext))]
[Migration("20261203141000_AddNoticeTelegramDelivery")]
public class AddNoticeTelegramDelivery : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<DateTime>(
            name: "TelegramNextAttemptUtc", table: "Notices", type: "datetime2", nullable: true);
        migrationBuilder.CreateIndex(
            name: "IX_Notices_TelegramNextAttemptUtc", table: "Notices", column: "TelegramNextAttemptUtc",
            filter: "[TelegramNextAttemptUtc] IS NOT NULL");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(name: "IX_Notices_TelegramNextAttemptUtc", table: "Notices");
        migrationBuilder.DropColumn(name: "TelegramNextAttemptUtc", table: "Notices");
    }
}
