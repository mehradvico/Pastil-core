using System;
using System.IO;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Persistence.Context;

#nullable disable

namespace Persistence.Migrations
{
    [DbContext(typeof(DataBaseContext)), Migration("20261123140000_RetireLegacyCompanion")]
    public class RetireLegacyCompanion : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Every batch shares EF's migration transaction and connection.
            // Explicit release-session approval is checked by the SQL payload.
            using var stream = typeof(RetireLegacyCompanion).Assembly
                .GetManifestResourceStream("Pastil.RetireLegacyCompanion.sql")
                ?? throw new InvalidOperationException("Retirement migration payload is missing.");
            using var reader = new StreamReader(stream);
            foreach (var batch in Regex.Split(reader.ReadToEnd(), @"^\s*GO\s*$", RegexOptions.Multiline))
                if (!string.IsNullOrWhiteSpace(batch))
                    migrationBuilder.Sql(batch);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            throw new NotSupportedException(
                "Legacy retirement requires restoring the verified pre-release backup and the matching old application release. " +
                "Typed LegacyCompanionArchive copies and the resolution manifest are retained for reconciliation; " +
                "an automatic downgrade would overwrite modern writes and must not be attempted.");
        }
    }
}
