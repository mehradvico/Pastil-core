using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Persistence.Context;

namespace Persistence.Migrations;

[DbContext(typeof(DataBaseContext))]
[Migration("20261201160000_CoachCompletionReceipt")]
public class CoachCompletionReceipt : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            DECLARE @sms nvarchar(100) = N'CoachReserveFinalAmount',
                    @push nvarchar(100) = N'PushCoachReserveFinalAmount',
                    @title nvarchar(100) = N'تکمیل رزرو مربی',
                    @body nvarchar(500) = N'رزرو مربی شما در پاستیل به شماره %token با مبلغ نهایی %token2 تومان تکمیل شد. مشاهده جزئیات رزرو %token20';
            IF NOT EXISTS (SELECT 1 FROM dbo.MessageTypes WHERE Label = @sms)
                INSERT dbo.MessageTypes(Name, Label, Body, Description, Pattern) VALUES (@title, @sms, @body, @title, @body);
            INSERT dbo.SmsSettings(SmsTypeId, SmsNumberId)
                SELECT t.Id, n.Id FROM dbo.MessageTypes t
                CROSS JOIN (SELECT TOP (1) n.Id FROM dbo.SmsNumbers n JOIN dbo.SmsProviders p ON p.Id = n.SmsProviderId
                            WHERE p.Label = N'KavenegarLookup' ORDER BY n.Id) n
                WHERE t.Label = @sms AND NOT EXISTS (SELECT 1 FROM dbo.SmsSettings s WHERE s.SmsTypeId = t.Id);

            IF NOT EXISTS (SELECT 1 FROM dbo.PushTypes WHERE Label = @push)
                INSERT dbo.PushTypes(Name, Label) VALUES (@title, @push);
            INSERT dbo.PushPatterns(PushTypeId, Title, Body, Url, Tag, IsActive)
                SELECT t.Id, @title, N'رزرو مربی شما به شماره {0} با مبلغ نهایی {1} تومان تکمیل شد. لطفاً مبلغ را در جزئیات رزرو تأیید کنید.',
                       N'{4}', N'coach-completion-{0}', 1
                FROM dbo.PushTypes t WHERE t.Label = @push AND NOT EXISTS (SELECT 1 FROM dbo.PushPatterns p WHERE p.PushTypeId = t.Id);
            INSERT dbo.PushSettings(PushPatternId, IsEnabled)
                SELECT p.Id, 1 FROM dbo.PushPatterns p JOIN dbo.PushTypes t ON t.Id = p.PushTypeId
                WHERE t.Label = @push AND NOT EXISTS (SELECT 1 FROM dbo.PushSettings s WHERE s.PushPatternId = p.Id);
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // Queued receipts and their delivery history still reference these catalog entries.
    }
}
