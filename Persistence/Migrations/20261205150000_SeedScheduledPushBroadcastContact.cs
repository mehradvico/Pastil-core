using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Persistence.Context;

namespace Persistence.Migrations;

[DbContext(typeof(DataBaseContext))]
[Migration("20261205150000_SeedScheduledPushBroadcastContact")]
public class SeedScheduledPushBroadcastContact : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            DECLARE @typeId bigint = 260,
                    @label nvarchar(100) = N'PushAutomationBroadcastContact',
                    @title nvarchar(100) = N'پیام زمان‌بندی‌شده';

            IF EXISTS (SELECT 1 FROM dbo.PushTypes WHERE Id = @typeId AND Label <> @label)
                OR EXISTS (SELECT 1 FROM dbo.PushTypes WHERE Label = @label AND Id <> @typeId)
                THROW 51000, 'PushAutomationBroadcastContact conflicts with the reserved push type ID 260.', 1;

            IF NOT EXISTS (SELECT 1 FROM dbo.PushTypes WHERE Id = @typeId)
            BEGIN
                SET IDENTITY_INSERT dbo.PushTypes ON;
                INSERT dbo.PushTypes (Id, Name, Label) VALUES (@typeId, @title, @label);
                SET IDENTITY_INSERT dbo.PushTypes OFF;
            END;

            IF NOT EXISTS (SELECT 1 FROM dbo.PushPatterns WHERE PushTypeId = @typeId)
                INSERT dbo.PushPatterns (PushTypeId, Title, Body, Url, Tag, IsActive)
                VALUES (@typeId, @title, N'{0}', N'{4}', N'automation-marketing-clb-16-260', 1);

            INSERT dbo.PushSettings (PushPatternId, IsEnabled)
                SELECT p.Id, 1 FROM dbo.PushPatterns p
                WHERE p.PushTypeId = @typeId
                    AND NOT EXISTS (SELECT 1 FROM dbo.PushSettings s WHERE s.PushPatternId = p.Id);
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // Notification history may already reference this shared pattern.
    }
}
