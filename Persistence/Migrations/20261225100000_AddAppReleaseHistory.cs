using System;
using System.IO;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Persistence.Context;

namespace Persistence.Migrations;

[DbContext(typeof(DataBaseContext))]
[Migration("20261225100000_AddAppReleaseHistory")]
public sealed class AddAppReleaseHistory : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable("AppReleases", table => new
        {
            Id = table.Column<long>(nullable: false).Annotation("SqlServer:Identity", "1, 1"),
            Platform = table.Column<string>(maxLength: 16, nullable: false),
            VersionName = table.Column<string>(maxLength: 48, nullable: false),
            VersionCode = table.Column<int>(nullable: true),
            DownloadUrl = table.Column<string>(maxLength: 2048, nullable: true),
            Features = table.Column<string>(nullable: true),
            Improvements = table.Column<string>(nullable: true),
            Fixes = table.Column<string>(nullable: true),
            PublishedAt = table.Column<DateTime>(nullable: true),
            Revision = table.Column<int>(nullable: false)
        }, constraints: table => table.PrimaryKey("PK_AppReleases", x => x.Id));
        migrationBuilder.CreateIndex("IX_AppReleases_Platform_VersionCode", "AppReleases",
            new[] { "Platform", "VersionCode" }, unique: true, filter: "[VersionCode] IS NOT NULL");
        migrationBuilder.CreateIndex("IX_AppReleases_UnnumberedVersion", "AppReleases",
            new[] { "Platform", "VersionName" }, unique: true, filter: "[VersionCode] IS NULL");

        using var stream = typeof(AddAppReleaseHistory).Assembly.GetManifestResourceStream("Pastil.AppReleaseHistory.sql")
            ?? throw new InvalidOperationException("Missing release history seed.");
        using var reader = new StreamReader(stream);
        migrationBuilder.Sql(reader.ReadToEnd());
    }

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.DropTable("AppReleases");
}
