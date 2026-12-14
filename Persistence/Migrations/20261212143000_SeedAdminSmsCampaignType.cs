using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Persistence.Context;

namespace Persistence.Migrations;

[DbContext(typeof(DataBaseContext))]
[Migration("20261212143000_SeedAdminSmsCampaignType")]
public sealed class SeedAdminSmsCampaignType : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        IF NOT EXISTS (SELECT 1 FROM dbo.MessageTypes WHERE Label = N'AdminSmsCampaign')
            INSERT dbo.MessageTypes (Name, Label) VALUES (N'کمپین پیامک', N'AdminSmsCampaign');
        """);

    // Queued and historical SMS rows can reference this message type.
    protected override void Down(MigrationBuilder migrationBuilder) { }
}
