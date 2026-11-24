using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Persistence.Context;

namespace Persistence.Migrations
{
    [DbContext(typeof(DataBaseContext))]
    [Migration("20261122120000_SeedAdminRegistrationNotices")]
    public class SeedAdminRegistrationNotices : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DECLARE @Types TABLE (Label nvarchar(150), Title nvarchar(200), Message nvarchar(1000), Url nvarchar(500));
                INSERT INTO @Types VALUES
                    (N'GroomerReserve.Registered', N'رزرو جدید آرایشگاه', N'رزرو جدید از آرایشگاه «{venueName}» ثبت شد.', N'/admin/groomerreserve/detail-{referenceId}'),
                    (N'ClinicReserve.Registered', N'رزرو جدید کلینیک', N'رزرو جدید از کلینیک «{venueName}» ثبت شد.', N'/admin/clinicreserve/detail-{referenceId}'),
                    (N'CoachReserve.Registered', N'رزرو جدید مربی', N'رزرو جدید از مربی «{venueName}» ثبت شد.', N'/admin/coachreserve/detail-{referenceId}'),
                    (N'SchoolReserve.Registered', N'رزرو جدید مدرسه', N'رزرو جدید از مدرسه «{venueName}» ثبت شد.', N'/admin/schoolreserve/detail-{referenceId}'),
                    (N'PansionReserve.Registered', N'رزرو جدید پانسیون', N'رزرو جدید از پانسیون «{pansionName}» ثبت شد.', N'/admin/pansionreserve/detail-{referenceId}'),
                    (N'ProductOrder.Registered', N'سفارش جدید فروشگاه', N'سفارش جدید از فروشگاه «{storeNames}» ثبت شد.', N'/admin/productorder/detail-{referenceId}');

                UPDATE t SET Title = n.Title, Name = n.Message, NavigationTemplate = n.Url, Importance = 2, IsActive = 1
                FROM NoticeTypes t INNER JOIN @Types n ON t.Label = n.Label;

                INSERT INTO NoticeTypes (Label, Title, Name, NavigationTemplate, Importance, IsActive)
                SELECT n.Label, n.Title, n.Message, n.Url, 2, 1
                FROM @Types n WHERE NOT EXISTS (SELECT 1 FROM NoticeTypes t WHERE t.Label = n.Label);
                """);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Preserve notice types referenced by notices created after the upgrade.
        }
    }
}
