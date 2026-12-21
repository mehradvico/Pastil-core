using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Persistence.Context;

namespace Persistence.Migrations
{
    [DbContext(typeof(DataBaseContext))]
    [Migration("20261214220000_SeedContactUsNotice")]
    public class SeedContactUsNotice : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                IF NOT EXISTS (SELECT 1 FROM dbo.NoticeTypes WHERE Label = N'ContactUs.Submitted')
                    INSERT INTO dbo.NoticeTypes (Label, Title, [Name], NavigationTemplate, Importance, IsActive)
                    VALUES (N'ContactUs.Submitted', N'پیام جدید ارتباط با ما',
                            N'پیامی در دپارتمان «{departmentName}» ثبت شد و در انتظار بررسی است.',
                            N'/admin/contactus', 1, 1);
                ELSE
                    UPDATE dbo.NoticeTypes SET Importance = 1, IsActive = 1 WHERE Label = N'ContactUs.Submitted';
                """);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("UPDATE dbo.NoticeTypes SET IsActive = 0 WHERE Label = N'ContactUs.Submitted';");
        }
    }
}
