using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Persistence.Context;
using System;

namespace Persistence.Migrations;

[DbContext(typeof(DataBaseContext)), Migration("20261205120000_ConsultationChatReservations")]
public class ConsultationChatReservations : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>("IsChatReservation", "ConsultationPurchases", "bit", nullable: false, defaultValue: false);
        migrationBuilder.AddColumn<int>("ChatReservationRevision", "ConsultationPurchases", "int", nullable: false, defaultValue: 0);
        migrationBuilder.CreateTable("ConsultationChatTransfers", columns: table => new
        {
            Id = table.Column<long>(type: "bigint", nullable: false).Annotation("SqlServer:Identity", "1, 1"),
            ConsultationPurchaseId = table.Column<long>(type: "bigint", nullable: false),
            Revision = table.Column<int>(type: "int", nullable: false),
            SourcePackageId = table.Column<long>(type: "bigint", nullable: false),
            TargetPackageId = table.Column<long>(type: "bigint", nullable: false),
            SourceAgentUserId = table.Column<long>(type: "bigint", nullable: true),
            TargetAgentUserId = table.Column<long>(type: "bigint", nullable: true),
            AdminUserId = table.Column<long>(type: "bigint", nullable: false),
            Reason = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
            CreateDate = table.Column<DateTime>(type: "datetime2", nullable: false),
            PreviousDeadline = table.Column<DateTime>(type: "datetime2", nullable: true),
            StartDeadline = table.Column<DateTime>(type: "datetime2", nullable: false)
        }, constraints: table =>
        {
            table.PrimaryKey("PK_ConsultationChatTransfers", x => x.Id);
            table.ForeignKey("FK_ConsultationChatTransfers_ConsultationPurchases_ConsultationPurchaseId",
                x => x.ConsultationPurchaseId, "ConsultationPurchases", "Id", onDelete: ReferentialAction.Restrict);
        });
        migrationBuilder.CreateIndex("IX_ConsultationChatTransfers_ConsultationPurchaseId_Revision", "ConsultationChatTransfers",
            new[] { "ConsultationPurchaseId", "Revision" }, unique: true);
        migrationBuilder.Sql("""
            IF NOT EXISTS (SELECT 1 FROM dbo.NoticeTypes WHERE Label=N'Consultation.ChatResponseOverdue')
                INSERT dbo.NoticeTypes(Label,Title,Name,NavigationTemplate,Importance,IsActive)
                VALUES(N'Consultation.ChatResponseOverdue',N'رزرو چت {purchaseCode} نیاز به رسیدگی دارد',
                    N'مرکز {venueName} تا مهلت {deadline} اولین پیام را ارسال نکرده است. این رزرو آنلاین را جابه‌جا یا با بازپرداخت لغو کنید.',
                    N'/admin/consultationpurchase/detail-{referenceId}',2,1);
            ELSE UPDATE dbo.NoticeTypes SET IsActive=1 WHERE Label=N'Consultation.ChatResponseOverdue';

            IF NOT EXISTS (SELECT 1 FROM dbo.PushTypes WHERE Label=N'PushConsultationChatReservedAgent')
                INSERT dbo.PushTypes(Name,Label) VALUES(N'رزرو چت: اعلان به مرکز',N'PushConsultationChatReservedAgent');
            IF NOT EXISTS (SELECT 1 FROM dbo.PushTypes WHERE Label=N'PushConsultationChatReservedUser')
                INSERT dbo.PushTypes(Name,Label) VALUES(N'رزرو چت: اعلان به مشتری',N'PushConsultationChatReservedUser');
            INSERT dbo.PushPatterns(PushTypeId,Title,Body,Url,Tag,IsActive)
                SELECT t.Id,N'{3}',N'{4} چت رزرو کرده است. تا {2} اولین پیام را ارسال کنید؛ بعد از مهلت، رزرو برای رسیدگی ادمین متوقف می‌شود.',
                    N'/consultations/manage',N'consultation-chat-agent-{0}',1
                FROM dbo.PushTypes t WHERE t.Label=N'PushConsultationChatReservedAgent'
                    AND NOT EXISTS (SELECT 1 FROM dbo.PushPatterns p WHERE p.PushTypeId=t.Id);
            INSERT dbo.PushPatterns(PushTypeId,Title,Body,Url,Tag,IsActive)
                SELECT t.Id,N'{3}',N'رزرو چت شما نزد {4} ثبت شد. مرکز تا {2} فرصت دارد اولین پیام را بفرستد. در صورت تأخیر، پشتیبانی برای جابه‌جایی یا لغو رسیدگی می‌کند.',
                    N'/consultations/{1}',N'consultation-chat-user-{0}',1
                FROM dbo.PushTypes t WHERE t.Label=N'PushConsultationChatReservedUser'
                    AND NOT EXISTS (SELECT 1 FROM dbo.PushPatterns p WHERE p.PushTypeId=t.Id);
            INSERT dbo.PushSettings(PushPatternId,IsEnabled)
                SELECT p.Id,1 FROM dbo.PushPatterns p JOIN dbo.PushTypes t ON t.Id=p.PushTypeId
                WHERE t.Label IN (N'PushConsultationChatReservedAgent',N'PushConsultationChatReservedUser')
                    AND NOT EXISTS (SELECT 1 FROM dbo.PushSettings s WHERE s.PushPatternId=p.Id);
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable("ConsultationChatTransfers");
        migrationBuilder.DropColumn("IsChatReservation", "ConsultationPurchases");
        migrationBuilder.DropColumn("ChatReservationRevision", "ConsultationPurchases");
        migrationBuilder.Sql("""
            UPDATE dbo.NoticeTypes SET IsActive=0 WHERE Label=N'Consultation.ChatResponseOverdue';
            UPDATE dbo.PushPatterns SET IsActive=0 WHERE PushTypeId IN
                (SELECT Id FROM dbo.PushTypes WHERE Label IN (N'PushConsultationChatReservedAgent',N'PushConsultationChatReservedUser'));
            """);
    }
}
