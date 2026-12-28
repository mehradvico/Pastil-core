using System;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Persistence.Context;

namespace Persistence.Migrations;

[DbContext(typeof(DataBaseContext))]
[Migration("20261225120000_AddCustomerBirthday")]
public sealed class AddCustomerBirthday : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<DateTime>(name: "BirthDate", table: "Users", type: "date", nullable: true);
        migrationBuilder.AddColumn<int>(name: "LastBirthdayGreetingYear", table: "Users", nullable: true);
        migrationBuilder.CreateIndex(name: "IX_Users_BirthDate", table: "Users", column: "BirthDate",
            filter: "[BirthDate] IS NOT NULL");
        migrationBuilder.Sql("""
            DECLARE @label nvarchar(100) = N'PushCustomerBirthday';
            IF NOT EXISTS (SELECT 1 FROM dbo.PushTypes WHERE Label = @label)
                INSERT dbo.PushTypes (Name, Label) VALUES (N'تبریک تولد کاربر از طرف پت', @label);
            DECLARE @id bigint = (SELECT Id FROM dbo.PushTypes WHERE Label = @label);
            IF NOT EXISTS (SELECT 1 FROM dbo.PushPatterns WHERE PushTypeId = @id)
                INSERT dbo.PushPatterns (PushTypeId, Title, Body, Url, Tag, IsActive)
                VALUES (@id, N'تولدت مبارک {0} 🎂❤️', N'{1} از طرف اپلیکیشن پاستیل تولدتو تبریک می‌گه، مرسی که کنارمی ❤️',
                    N'/profile', N'customer-birthday-{2}-{3}', 1);
            UPDATE dbo.PushPatterns SET IsActive = 1 WHERE PushTypeId = @id;
            INSERT dbo.PushSettings (PushPatternId, IsEnabled)
                SELECT p.Id, 1 FROM dbo.PushPatterns p WHERE p.PushTypeId = @id
                AND NOT EXISTS (SELECT 1 FROM dbo.PushSettings s WHERE s.PushPatternId = p.Id);
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            UPDATE dbo.PushPatterns SET IsActive = 0
            WHERE PushTypeId IN (SELECT Id FROM dbo.PushTypes WHERE Label = N'PushCustomerBirthday');
            """);
        migrationBuilder.DropIndex(name: "IX_Users_BirthDate", table: "Users");
        migrationBuilder.DropColumn(name: "BirthDate", table: "Users");
        migrationBuilder.DropColumn(name: "LastBirthdayGreetingYear", table: "Users");
    }
}
