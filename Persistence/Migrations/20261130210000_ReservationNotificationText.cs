using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Persistence.Context;

namespace Persistence.Migrations;

[DbContext(typeof(DataBaseContext))]
[Migration("20261130210000_ReservationNotificationText")]
public class ReservationNotificationText : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("ALTER TABLE dbo.Trips ADD ReserveCode nvarchar(40) NULL;");
        migrationBuilder.Sql("""
            UPDATE dbo.Trips SET ReserveCode =
                N'TRP-' + FORMAT(CreateDate, N'yyyyMMdd-HHmm', N'fa-IR') + N'-' + CONVERT(nvarchar(4), 1000 + (((NEXT VALUE FOR dbo.BusinessCodeSequence) % 9000) * 3571 + 1877) % 9000)
            WHERE ReserveCode IS NULL;
            ALTER TABLE dbo.Trips ALTER COLUMN ReserveCode nvarchar(40) NOT NULL;
            ALTER TABLE dbo.Trips ADD CONSTRAINT DF_Trips_ReserveCode DEFAULT (
                N'TRP-' + FORMAT(CAST(SYSDATETIMEOFFSET() AT TIME ZONE N'Iran Standard Time' AS datetime2), N'yyyyMMdd-HHmm', N'fa-IR') + N'-' + CONVERT(nvarchar(4), 1000 + (((NEXT VALUE FOR dbo.BusinessCodeSequence) % 9000) * 3571 + 1877) % 9000)
            ) FOR ReserveCode;
            CREATE UNIQUE INDEX IX_Trips_ReserveCode ON dbo.Trips(ReserveCode);
            """);
        migrationBuilder.Sql("""
            UPDATE p SET Body = N'رزرو جدید {1} برای {0} منتظر تأیید شماست.'
            FROM dbo.PushPatterns p JOIN dbo.PushTypes t ON t.Id = p.PushTypeId
            WHERE t.Label = N'PushCoachReserveApprovalRequired'
              AND p.Body = N'رزرو جدید {1} در {0} منتظر تأیید شماست.';

            -- A delivery belongs to just one channel. Preserve all attempted messages and navigation tokens.
            WITH Queued AS (
                SELECT d.CaseId, d.Label, d.SmsId, CAST(NULL AS bigint) PushNotificationId, s.Token1, s.Token2, s.Token3
                FROM dbo.ReservationAutomationDeliveries d JOIN dbo.Smses s WITH (UPDLOCK) ON s.Id = d.SmsId
                WHERE s.IsSend = 0 AND s.Status IS NULL AND s.SentDate IS NULL AND d.AttemptedAt IS NULL
                UNION ALL
                SELECT d.CaseId, d.Label, NULL, d.PushNotificationId, p.Token1, p.Token2, p.Token3
                FROM dbo.ReservationAutomationDeliveries d JOIN dbo.PushNotifications p WITH (UPDLOCK) ON p.Id = d.PushNotificationId
                WHERE p.IsSend = 0 AND p.Status IS NULL AND p.SentDate IS NULL AND p.AttemptCount = 0 AND d.AttemptedAt IS NULL
            )
            SELECT q.SmsId, q.PushNotificationId,
                CASE WHEN q.Token1 = CONVERT(nvarchar(30), c.ReserveId)
                          AND (q.Label LIKE N'ReserveFlow%' OR q.Label LIKE N'PushReserveFlow%')
                     THEN COALESCE(ref.Code, N'کد ثبت نشده') ELSE q.Token1 END AS Token1,
                CASE WHEN q.Token2 = CONVERT(nvarchar(30), c.ReserveId)
                          AND q.Label IN (N'ProviderReserveDecisionReminder', N'ProviderReserveCompletionReminder')
                     THEN COALESCE(ref.Code, N'کد ثبت نشده')
                     WHEN q.Label = N'PushAutomationAdminEscalation' AND q.Token2 = CONCAT(c.Kind, ':', c.ReserveId)
                     THEN COALESCE(ref.Code, N'کد ثبت نشده')
                     WHEN q.Label = N'PushAutomationPRV1' AND YEAR(dt.SecondDate) >= 1900
                     THEN FORMAT(dt.SecondDate, N'yyyy/MM/dd HH:mm', 'fa-IR') ELSE q.Token2 END AS Token2,
                CASE WHEN (q.Label LIKE N'ReserveFlow%' OR q.Label LIKE N'PushReserveFlow%'
                          OR q.Label IN (N'PushAutomationPRV1', N'ProviderReserveDecisionReminder'))
                          AND YEAR(dt.ThirdDate) >= 1900
                     THEN FORMAT(dt.ThirdDate, N'yyyy/MM/dd HH:mm', 'fa-IR') ELSE q.Token3 END AS Token3
            INTO #ReservationMessageTokens
            FROM Queued q JOIN dbo.ReservationAutomationCases c ON c.Id = q.CaseId
            LEFT JOIN dbo.CoachReserves coach ON c.Kind = 'coach' AND coach.Id = c.ReserveId
            LEFT JOIN dbo.ClinicReserves clinic ON c.Kind = 'clinic' AND clinic.Id = c.ReserveId
            LEFT JOIN dbo.GroomerReserves groomer ON c.Kind = 'groomer' AND groomer.Id = c.ReserveId
            LEFT JOIN dbo.PansionReserves pansion ON c.Kind = 'pansion' AND pansion.Id = c.ReserveId
            LEFT JOIN dbo.Trips trip ON c.Kind = 'trip' AND trip.Id = c.ReserveId
            CROSS APPLY (VALUES (COALESCE(NULLIF(coach.ReserveCode, ''), NULLIF(clinic.ReserveCode, ''),
                NULLIF(groomer.ReserveCode, ''), NULLIF(pansion.ReserveCode, ''), trip.ReserveCode))) ref(Code)
            CROSS APPLY (VALUES (
                TRY_CONVERT(datetime2, CASE WHEN LEN(q.Token2) = 16 THEN q.Token2 END, 111),
                TRY_CONVERT(datetime2, CASE WHEN LEN(q.Token3) = 16 THEN q.Token3 END, 111)
            )) dt(SecondDate, ThirdDate);

            UPDATE s SET Token1 = q.Token1, Token2 = q.Token2, Token3 = q.Token3
            FROM dbo.Smses s JOIN #ReservationMessageTokens q ON q.SmsId = s.Id
            WHERE s.IsSend = 0 AND s.Status IS NULL AND s.SentDate IS NULL
              AND EXISTS (SELECT q.Token1, q.Token2, q.Token3 EXCEPT SELECT s.Token1, s.Token2, s.Token3);
            UPDATE p SET Token1 = q.Token1, Token2 = q.Token2, Token3 = q.Token3
            FROM dbo.PushNotifications p JOIN #ReservationMessageTokens q ON q.PushNotificationId = p.Id
            WHERE p.IsSend = 0 AND p.Status IS NULL AND p.SentDate IS NULL AND p.AttemptCount = 0
              AND EXISTS (SELECT q.Token1, q.Token2, q.Token3 EXCEPT SELECT p.Token1, p.Token2, p.Token3);
            DROP TABLE #ReservationMessageTokens;

            UPDATE s SET Token1 = t.ReserveCode
            FROM dbo.Smses s JOIN dbo.MessageTypes m ON m.Id = s.SmsTypeId AND m.Label = N'AdminNewPetResanTrip'
            JOIN dbo.Trips t ON s.Token1 = CONVERT(nvarchar(30), t.Id)
            WHERE s.IsSend = 0 AND s.Status IS NULL AND s.SentDate IS NULL;

            -- Close unpaid reminders that are still in the queue after the same customer's payment was applied.
            SELECT d.SmsId, d.PushNotificationId INTO #PaidReminders
            FROM dbo.ReservationAutomationDeliveries d JOIN dbo.ReservationAutomationCases c ON c.Id = d.CaseId
            WHERE d.Label IN (N'UnpaidReserveReminder', N'PushUnpaidReserve') AND d.AttemptedAt IS NULL
              AND EXISTS (SELECT 1 FROM dbo.Payments p WHERE p.IsSuccess = 1 AND p.AppliedDate IS NOT NULL
                          AND p.UserId = d.UserId AND p.CallBackId = CONVERT(nvarchar(30), c.ReserveId)
                          AND p.CallBackTypeLabel = CASE c.Kind WHEN 'coach' THEN 'CoachReserve'
                              WHEN 'clinic' THEN 'ClinicReserve' WHEN 'groomer' THEN 'GroomerReserve'
                              WHEN 'pansion' THEN 'PansionReserve' WHEN 'trip' THEN 'Trip' END);
            UPDATE s SET IsSend = 1, Status = 0, StatusText = N'RESERVATION_AUTOMATION_NO_LONGER_CURRENT'
            FROM dbo.Smses s JOIN #PaidReminders d ON d.SmsId = s.Id
            WHERE s.IsSend = 0 AND s.Status IS NULL AND s.SentDate IS NULL;
            UPDATE p SET IsSend = 1, Status = 0, StatusText = N'RESERVATION_AUTOMATION_NO_LONGER_CURRENT'
            FROM dbo.PushNotifications p JOIN #PaidReminders d ON d.PushNotificationId = p.Id
            WHERE p.IsSend = 0 AND p.Status IS NULL AND p.SentDate IS NULL AND p.AttemptCount = 0;
            DROP TABLE #PaidReminders;
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            DROP INDEX IX_Trips_ReserveCode ON dbo.Trips;
            ALTER TABLE dbo.Trips DROP CONSTRAINT DF_Trips_ReserveCode;
            ALTER TABLE dbo.Trips DROP COLUMN ReserveCode;
            UPDATE p SET Body = N'رزرو جدید {1} در {0} منتظر تأیید شماست.'
            FROM dbo.PushPatterns p JOIN dbo.PushTypes t ON t.Id = p.PushTypeId
            WHERE t.Label = N'PushCoachReserveApprovalRequired'
              AND p.Body = N'رزرو جدید {1} برای {0} منتظر تأیید شماست.';
            """);
    }
}
