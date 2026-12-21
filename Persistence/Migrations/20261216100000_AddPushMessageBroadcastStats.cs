using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Persistence.Context;
using System;

namespace Persistence.Migrations
{
    [DbContext(typeof(DataBaseContext))]
    [Migration("20261216100000_AddPushMessageBroadcastStats")]
    public class AddPushMessageBroadcastStats : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "LastBroadcastAt",
                table: "PushMessages",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "LastBroadcastRecipientCount",
                table: "PushMessages",
                type: "int",
                nullable: true);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(name: "LastBroadcastRecipientCount", table: "PushMessages");
            migrationBuilder.DropColumn(name: "LastBroadcastAt", table: "PushMessages");
        }
    }
}
