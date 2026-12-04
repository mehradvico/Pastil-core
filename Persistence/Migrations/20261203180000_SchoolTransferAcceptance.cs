using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Persistence.Context;

namespace Persistence.Migrations;

[DbContext(typeof(DataBaseContext)), Migration("20261203180000_SchoolTransferAcceptance")]
public sealed class SchoolTransferAcceptance : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            IF COL_LENGTH('dbo.SchoolReserves', 'OwnerDecision') IS NULL
                ALTER TABLE dbo.SchoolReserves ADD OwnerDecision int NOT NULL
                    CONSTRAINT DF_SchoolReserves_OwnerDecision DEFAULT (0) WITH VALUES;
            IF COL_LENGTH('dbo.SchoolReserves', 'OwnerDecisionDate') IS NULL
                ALTER TABLE dbo.SchoolReserves ADD OwnerDecisionDate datetime2 NULL;
            DECLARE @label nvarchar(100) = N'PushSchoolTransferAccepted';
            IF NOT EXISTS (SELECT 1 FROM dbo.PushTypes WHERE Label = @label)
                INSERT dbo.PushTypes (Name, Label) VALUES (N'تأیید ثبت‌نام منتقل‌شده توسط مدرسه مقصد', @label);
            DECLARE @type bigint = (SELECT Id FROM dbo.PushTypes WHERE Label = @label);
            IF NOT EXISTS (SELECT 1 FROM dbo.PushPatterns WHERE PushTypeId = @type)
                INSERT dbo.PushPatterns (PushTypeId, Title, Body, Url, Tag, IsActive)
                VALUES (@type, N'مدرسه ثبت‌نام شما را تأیید کرد', N'مدرسهٔ مقصد ثبت‌نام {0} را پذیرفت. جزئیات دوره را در پاستیل ببینید.',
                    N'/school/reserve-{1}', N'school-transfer-accepted', 1);
            INSERT dbo.PushSettings (PushPatternId, IsEnabled)
                SELECT p.Id, 1 FROM dbo.PushPatterns p WHERE p.PushTypeId = @type
                AND NOT EXISTS (SELECT 1 FROM dbo.PushSettings s WHERE s.PushPatternId = p.Id);
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn("OwnerDecision", "SchoolReserves");
        migrationBuilder.DropColumn("OwnerDecisionDate", "SchoolReserves");
    }
}
