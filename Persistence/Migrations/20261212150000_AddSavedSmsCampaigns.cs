using System;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Persistence.Context;

namespace Persistence.Migrations;

[DbContext(typeof(DataBaseContext))]
[Migration("20261212150000_AddSavedSmsCampaigns")]
public sealed class AddSavedSmsCampaigns : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "SavedSmsCampaigns",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Title = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                Body = table.Column<string>(type: "nvarchar(1800)", maxLength: 1800, nullable: false),
                PetTypeId = table.Column<long>(type: "bigint", nullable: true),
                SendDate = table.Column<DateTime>(type: "datetime2", nullable: true),
                RecurrenceType = table.Column<int>(type: "int", nullable: false),
                ScheduleCursor = table.Column<DateTime>(type: "datetime2", nullable: false),
                LastScheduledAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                Revision = table.Column<int>(type: "int", nullable: false),
            },
            constraints: table => table.PrimaryKey("PK_SavedSmsCampaigns", campaign => campaign.Id));

        migrationBuilder.CreateIndex("IX_SavedSmsCampaigns_SendDate", "SavedSmsCampaigns", "SendDate");
    }

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.DropTable("SavedSmsCampaigns");
}
