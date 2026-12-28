using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Persistence.Context;

namespace Persistence.Migrations;

[DbContext(typeof(DataBaseContext))]
[Migration("20261226010000_AndroidReleasePush")]
public sealed class AndroidReleasePush : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>("AndroidVersionCode", "PushSubscriptions", nullable: true);
        migrationBuilder.AddColumn<int>("LastAndroidReleaseNotified", "PushSubscriptions", nullable: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn("AndroidVersionCode", "PushSubscriptions");
        migrationBuilder.DropColumn("LastAndroidReleaseNotified", "PushSubscriptions");
    }
}
