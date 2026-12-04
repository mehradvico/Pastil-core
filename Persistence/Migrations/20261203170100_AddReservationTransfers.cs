using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Persistence.Context;

namespace Persistence.Migrations;

[DbContext(typeof(DataBaseContext))]
[Migration("20261203170100_AddReservationTransfers")]
public class AddReservationTransfers : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE TABLE [ReservationTransfers] (
            [Id] bigint IDENTITY NOT NULL PRIMARY KEY,
            [Kind] nvarchar(16) NOT NULL, [ReserveId] bigint NOT NULL,
            [FromVenueId] bigint NOT NULL, [ToVenueId] bigint NOT NULL, [AdminId] bigint NOT NULL,
            [CreatedAt] datetime2 NOT NULL, [Reason] nvarchar(2000) NOT NULL,
            [PreviewToken] nvarchar(64) NOT NULL, [SourceRebateId] bigint NULL, [SourceJson] nvarchar(max) NOT NULL,
            [DestinationJson] nvarchar(max) NOT NULL, [PreviewJson] nvarchar(max) NOT NULL
        );
        CREATE UNIQUE INDEX [IX_ReservationTransfers_PreviewToken] ON [ReservationTransfers] ([PreviewToken]);
        CREATE INDEX [IX_ReservationTransfers_Kind_ReserveId_Id] ON [ReservationTransfers] ([Kind], [ReserveId], [Id]);

        DECLARE @label nvarchar(100) = N'PushReservationTransferred';
        IF NOT EXISTS (SELECT 1 FROM dbo.PushTypes WHERE Label = @label)
            INSERT dbo.PushTypes (Name, Label) VALUES (N'انتقال رزرو به مرکز جدید', @label);
        INSERT dbo.PushPatterns (PushTypeId, Title, Body, Url, Tag, IsActive)
            SELECT t.Id, N'{0}', N'{1}', N'{2}', N'reservation-transfer-{3}', 1
            FROM dbo.PushTypes t WHERE t.Label = @label
              AND NOT EXISTS (SELECT 1 FROM dbo.PushPatterns p WHERE p.PushTypeId = t.Id);
        INSERT dbo.PushSettings (PushPatternId, IsEnabled)
            SELECT p.Id, 1 FROM dbo.PushPatterns p JOIN dbo.PushTypes t ON t.Id = p.PushTypeId
            WHERE t.Label = @label AND NOT EXISTS (SELECT 1 FROM dbo.PushSettings s WHERE s.PushPatternId = p.Id);
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.DropTable("ReservationTransfers");
}
