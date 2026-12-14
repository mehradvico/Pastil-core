using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Persistence.Context;

namespace Persistence.Migrations
{
    [DbContext(typeof(DataBaseContext))]
    [Migration("20261214170000_SeedDiscussionNotifications")]
    public class SeedDiscussionNotifications : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                INSERT INTO dbo.NoticeTypes (Label, Title, [Name], NavigationTemplate, Importance, IsActive)
                SELECT seed.Label, seed.Title, seed.[Message], N'/admin/discussionquestion/view-{referenceId}', 1, 1
                FROM (VALUES
                    (N'DiscussionQuestion.Submitted', N'پرسش جدید محصول',
                     N'پرسشی برای «{productName}» ثبت شد و در انتظار بررسی است.'),
                    (N'DiscussionAnswer.Submitted', N'پاسخ جدید محصول',
                     N'پاسخی برای «{productName}» ثبت شد و در انتظار بررسی است.')
                ) seed(Label, Title, [Message])
                WHERE NOT EXISTS (SELECT 1 FROM dbo.NoticeTypes existing WHERE existing.Label = seed.Label);

                UPDATE dbo.NoticeTypes SET Importance = 1, IsActive = 1
                WHERE Label IN (N'DiscussionQuestion.Submitted', N'DiscussionAnswer.Submitted');

                DECLARE @pushLabel nvarchar(100) = N'PushDiscussionQuestionAnswered';
                IF NOT EXISTS (SELECT 1 FROM dbo.PushTypes WHERE Label = @pushLabel)
                    INSERT INTO dbo.PushTypes ([Name], Label) VALUES (N'پاسخ به پرسش محصول', @pushLabel);

                DECLARE @typeId bigint = (SELECT Id FROM dbo.PushTypes WHERE Label = @pushLabel);
                IF NOT EXISTS (SELECT 1 FROM dbo.PushPatterns WHERE PushTypeId = @typeId)
                    INSERT INTO dbo.PushPatterns (PushTypeId, Title, Body, Url, Tag, IsActive)
                    VALUES (@typeId, N'پرسش شما پاسخ داده شد',
                        N'پرسش شما دربارهٔ محصول «{1}» پاسخ داده شد.', N'/product/{2}', N'discussion-answer-{0}', 1);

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
                UPDATE dbo.NoticeTypes SET IsActive = 0
                WHERE Label IN (N'DiscussionQuestion.Submitted', N'DiscussionAnswer.Submitted');

                UPDATE dbo.PushPatterns SET IsActive = 0
                WHERE PushTypeId IN (SELECT Id FROM dbo.PushTypes WHERE Label = N'PushDiscussionQuestionAnswered');
                """);
        }
    }
}
