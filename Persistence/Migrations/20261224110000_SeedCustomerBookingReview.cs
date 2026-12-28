using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Persistence.Context;

namespace Persistence.Migrations;

[DbContext(typeof(DataBaseContext))]
[Migration("20261224110000_SeedCustomerBookingReview")]
public sealed class SeedCustomerBookingReview : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        ALTER TABLE dbo.Trips ADD ReviewPromptShownAtUtc datetime2 NULL;
        DECLARE @label nvarchar(100) = N'PushCustomerBookingReview';
        IF NOT EXISTS (SELECT 1 FROM dbo.PushTypes WHERE Label = @label)
            INSERT dbo.PushTypes (Name, Label) VALUES (N'دیدگاه مشتری پس از تکمیل رزرو', @label);
        DECLARE @id bigint = (SELECT Id FROM dbo.PushTypes WHERE Label = @label);
        IF NOT EXISTS (SELECT 1 FROM dbo.PushPatterns WHERE PushTypeId = @id)
            INSERT dbo.PushPatterns (PushTypeId, Title, Body, Url, Tag, IsActive)
            VALUES (@id, N'تجربهٔ شما از {1}', N'{0} عزیز، نظرت دربارهٔ {1} چیه؟',
                N'{4}', N'booking-review-{3}-{2}', 1);
        INSERT dbo.PushSettings (PushPatternId, IsEnabled)
            SELECT p.Id, 1 FROM dbo.PushPatterns p WHERE p.PushTypeId = @id
            AND NOT EXISTS (SELECT 1 FROM dbo.PushSettings s WHERE s.PushPatternId = p.Id);
        """);
    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        ALTER TABLE dbo.Trips DROP COLUMN ReviewPromptShownAtUtc;
        UPDATE dbo.PushPatterns SET IsActive = 0
        WHERE PushTypeId IN (SELECT Id FROM dbo.PushTypes WHERE Label = N'PushCustomerBookingReview');
        """);
}
