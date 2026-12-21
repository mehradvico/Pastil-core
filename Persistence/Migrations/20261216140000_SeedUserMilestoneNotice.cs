using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Persistence.Context;

namespace Persistence.Migrations;

[DbContext(typeof(DataBaseContext))]
[Migration("20261216140000_SeedUserMilestoneNotice")]
public class SeedUserMilestoneNotice : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            IF NOT EXISTS (SELECT 1 FROM dbo.NoticeTypes WHERE Label = N'User.MilestoneReached')
                INSERT INTO dbo.NoticeTypes (Label, Title, [Name], NavigationTemplate, Importance, IsActive)
                VALUES (N'User.MilestoneReached', N'🎉🐾 تیم پاستیل، رسیدیم به {userCount} کاربر! 🥹🩷',
                        N'دم تک‌تکتون گرم که پاستیل رو با هم تا اینجا رسوندیم. 🍬✨' + NCHAR(10) + NCHAR(10) +
                        N'حالا یه لحظه کار رو بذارید کنار و به خودتون یه پنجه‌بالا بدید! 🐶🐱🙌',
                        N'/admin/user', 2, 1);
            ELSE
                UPDATE dbo.NoticeTypes SET IsActive = 1 WHERE Label = N'User.MilestoneReached';
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("UPDATE dbo.NoticeTypes SET IsActive = 0 WHERE Label = N'User.MilestoneReached';");
    }
}
