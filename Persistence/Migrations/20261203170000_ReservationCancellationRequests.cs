using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Persistence.Context;

namespace Persistence.Migrations;

[DbContext(typeof(DataBaseContext)), Migration("20261203170000_ReservationCancellationRequests")]
public class ReservationCancellationRequests : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            CREATE TABLE dbo.ReservationCancellationRequests (
                Id bigint IDENTITY CONSTRAINT PK_ReservationCancellationRequests PRIMARY KEY, Kind nvarchar(16) NOT NULL, ReserveId bigint NOT NULL,
                SourceVenueId bigint NOT NULL, ProviderUserId bigint NOT NULL, Status nvarchar(16) NOT NULL, Reason nvarchar(1000) NOT NULL,
                CreatedAt datetime2 NOT NULL, DecidedAt datetime2 NULL, DecidedByUserId bigint NULL, DecisionReason nvarchar(2000) NULL
            );
            CREATE UNIQUE INDEX IX_ReservationCancellationRequests_Kind_ReserveId
                ON dbo.ReservationCancellationRequests(Kind,ReserveId) WHERE Status=N'pending';
            CREATE INDEX IX_ReservationCancellationRequests_Kind_ReserveId_Id
                ON dbo.ReservationCancellationRequests(Kind,ReserveId,Id);
            CREATE INDEX IX_ReservationCancellationRequests_Status_CreatedAt
                ON dbo.ReservationCancellationRequests(Status,CreatedAt);
            IF NOT EXISTS (SELECT 1 FROM dbo.NoticeTypes WHERE Label=N'ReservationCancellation.Pending')
                INSERT dbo.NoticeTypes(Label,Title,Name,NavigationTemplate,Importance,IsActive)
                VALUES(N'ReservationCancellation.Pending',N'درخواست لغو رزرو {kind} #{reserveId}',N'{reason}',N'{url}',3,1);
            ELSE UPDATE dbo.NoticeTypes SET IsActive=1 WHERE Label=N'ReservationCancellation.Pending';
            IF NOT EXISTS (SELECT 1 FROM dbo.PushTypes WHERE Label=N'PushReservationCancellationDecision')
                INSERT dbo.PushTypes(Name,Label) VALUES(N'تصمیم مدیر درباره درخواست لغو مرکز',N'PushReservationCancellationDecision');
            DECLARE @type bigint=(SELECT Id FROM dbo.PushTypes WHERE Label=N'PushReservationCancellationDecision');
            IF NOT EXISTS (SELECT 1 FROM dbo.PushPatterns WHERE PushTypeId=@type)
                INSERT dbo.PushPatterns(PushTypeId,Title,Body,Url,Icon,Tag,IsActive)
                VALUES(@type,N'{0}',N'{1}',N'{2}',NULL,N'reservation-cancellation-decision',1);
            ELSE UPDATE dbo.PushPatterns SET IsActive=1 WHERE PushTypeId=@type;
            INSERT dbo.PushSettings(PushPatternId,IsEnabled) SELECT p.Id,1 FROM dbo.PushPatterns p
                WHERE p.PushTypeId=@type AND NOT EXISTS (SELECT 1 FROM dbo.PushSettings s WHERE s.PushPatternId=p.Id);
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable("ReservationCancellationRequests");
        migrationBuilder.Sql("""
            UPDATE dbo.NoticeTypes SET IsActive=0 WHERE Label=N'ReservationCancellation.Pending';
            UPDATE dbo.PushPatterns SET IsActive=0 WHERE PushTypeId IN (SELECT Id FROM dbo.PushTypes WHERE Label=N'PushReservationCancellationDecision');
            """);
    }
}
