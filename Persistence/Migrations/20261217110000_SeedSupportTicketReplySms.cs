using System;
using System.IO;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Persistence.Context;

namespace Persistence.Migrations;

[DbContext(typeof(DataBaseContext))]
[Migration("20261217110000_SeedSupportTicketReplySms")]
public sealed class SeedSupportTicketReplySms : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        using var script = typeof(SeedSupportTicketReplySms).Assembly
            .GetManifestResourceStream("Pastil.SeedSupportTicketReplySms.sql")
            ?? throw new InvalidOperationException("Support ticket reply SMS migration script is missing.");
        using var reader = new StreamReader(script);
        migrationBuilder.Sql(reader.ReadToEnd());
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // Keep the message type referenced by queued and historical SMS records.
        migrationBuilder.Sql("""
            DELETE setting FROM dbo.SmsSettings setting
            JOIN dbo.MessageTypes messageType ON messageType.Id = setting.SmsTypeId
            WHERE messageType.Label = N'SupportTicketReply';
            """);
    }
}
