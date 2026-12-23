using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Persistence.Context;

namespace Persistence.Migrations;

[DbContext(typeof(DataBaseContext))]
[Migration("20261222100000_SeedTripVenueReturnStartedPush")]
public sealed class SeedTripVenueReturnStartedPush : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            DECLARE @label nvarchar(100) = N'PushTripVenueReturnStarted';
            IF NOT EXISTS (SELECT 1 FROM dbo.PushTypes WHERE Label = @label)
                INSERT INTO dbo.PushTypes ([Name], Label) VALUES (N'شروع مسیر برگشت پت‌رسان به صاحب پت', @label);

            DECLARE @typeId bigint = (SELECT Id FROM dbo.PushTypes WHERE Label = @label);
            IF NOT EXISTS (SELECT 1 FROM dbo.PushPatterns WHERE PushTypeId = @typeId)
                INSERT INTO dbo.PushPatterns (PushTypeId, Title, Body, Url, Tag, IsActive)
                VALUES (@typeId, N'پت شما در راه برگشت است',
                    N'راننده پت شما را از {1} تحویل گرفت و به سمت نشانی شما در حرکت است.',
                    N'/trip/{0}', N'trip-venue-return-{0}', 1);

            UPDATE dbo.PushPatterns SET IsActive = 1 WHERE PushTypeId = @typeId;
            INSERT INTO dbo.PushSettings (PushPatternId, IsEnabled)
            SELECT p.Id, 1 FROM dbo.PushPatterns p
            WHERE p.PushTypeId = @typeId AND NOT EXISTS (
                SELECT 1 FROM dbo.PushSettings s WHERE s.PushPatternId = p.Id
            );
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            UPDATE dbo.PushPatterns SET IsActive = 0
            WHERE PushTypeId IN (SELECT Id FROM dbo.PushTypes WHERE Label = N'PushTripVenueReturnStarted');
            """);
    }
}
