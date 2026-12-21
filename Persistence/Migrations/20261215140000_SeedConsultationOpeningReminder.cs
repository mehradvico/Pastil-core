using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Persistence.Context;

namespace Persistence.Migrations;

[DbContext(typeof(DataBaseContext))]
[Migration("20261215140000_SeedConsultationOpeningReminder")]
public sealed class SeedConsultationOpeningReminder : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            DECLARE @label nvarchar(100) = N'PushConsultationOpeningReminder';
            IF NOT EXISTS (SELECT 1 FROM dbo.PushTypes WHERE Label = @label)
                INSERT INTO dbo.PushTypes ([Name], Label) VALUES (N'یادآوری فعال‌سازی خدمات آنلاین', @label);

            DECLARE @typeId bigint = (SELECT Id FROM dbo.PushTypes WHERE Label = @label);
            IF NOT EXISTS (SELECT 1 FROM dbo.PushPatterns WHERE PushTypeId = @typeId)
                INSERT INTO dbo.PushPatterns (PushTypeId, Title, Body, Url, Tag, IsActive)
                VALUES (@typeId, N'ارائه‌دهندهٔ گرامی،',
                    N'خدمات آنلاین پاستیل رو فعال کنید تا کاربران پاستیل از سراسر کشور با شما ارتباط برقرار کنن.',
                    N'/consultations/manage', N'consultation-opening-{0}', 1);

            UPDATE dbo.PushPatterns SET IsActive = 1 WHERE PushTypeId = @typeId;

            INSERT INTO dbo.PushSettings (PushPatternId, IsEnabled)
            SELECT pattern.Id, 1 FROM dbo.PushPatterns pattern
            WHERE pattern.PushTypeId = @typeId
                AND NOT EXISTS (SELECT 1 FROM dbo.PushSettings setting WHERE setting.PushPatternId = pattern.Id);
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            UPDATE dbo.PushPatterns SET IsActive = 0
            WHERE PushTypeId IN (SELECT Id FROM dbo.PushTypes WHERE Label = N'PushConsultationOpeningReminder');
            """);
    }
}
