using System;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Persistence.Context;

namespace Persistence.Migrations
{
    [DbContext(typeof(DataBaseContext)), Migration("20261122160000_ReservationTimeChanges")]
    public class ReservationTimeChanges : Migration
    {
        protected override void Up(MigrationBuilder m)
        {
            m.CreateTable("ReservationTimeChanges", t => new
            {
                Id = t.Column<long>("bigint", nullable: false).Annotation("SqlServer:Identity", "1, 1"),
                Kind = t.Column<string>("nvarchar(16)", maxLength: 16, nullable: false),
                ReserveId = t.Column<long>("bigint", nullable: false),
                CurrentStart = t.Column<DateTime>("datetime2", nullable: true),
                ProposedStart = t.Column<DateTime>("datetime2", nullable: false),
                SlotId = t.Column<long>("bigint", nullable: true),
                Reason = t.Column<string>("nvarchar(200)", maxLength: 200, nullable: true),
                ProposedByUserId = t.Column<long>("bigint", nullable: true),
                RequestedAt = t.Column<DateTime>("datetime2", nullable: false),
                Status = t.Column<string>("nvarchar(16)", maxLength: 16, nullable: false),
                DecidedAt = t.Column<DateTime>("datetime2", nullable: true),
                CompanionHistoryId = t.Column<long>("bigint", nullable: true)
            }, constraints: t =>
            {
                t.PrimaryKey("PK_ReservationTimeChanges", x => x.Id);
                t.ForeignKey("FK_ReservationTimeChanges_CompanionReserveReschedules_CompanionHistoryId",
                    x => x.CompanionHistoryId, "CompanionReserveReschedules", "Id", onDelete: ReferentialAction.SetNull);
            });
            m.CreateIndex("IX_ReservationTimeChanges_Kind_ReserveId", "ReservationTimeChanges",
                new[] { "Kind", "ReserveId" }, unique: true, filter: "[Status] = N'pending'");
            m.CreateIndex("IX_ReservationTimeChanges_Kind_ReserveId_RequestedAt", "ReservationTimeChanges",
                new[] { "Kind", "ReserveId", "RequestedAt" });
            m.CreateIndex("IX_ReservationTimeChanges_CompanionHistoryId", "ReservationTimeChanges", "CompanionHistoryId");
            // Earlier versions stored only the first time and last applied change. The actor was not recorded.
            foreach (var venue in new[] { "Clinic", "Coach", "Groomer" })
                m.Sql($"""
                    INSERT INTO ReservationTimeChanges (Kind, ReserveId, CurrentStart, ProposedStart, RequestedAt, Status)
                    SELECT N'{venue.ToLowerInvariant()}', Id, OriginalDoDate, DoDate, LastRescheduleDate, N'applied'
                    FROM {venue}Reserves WHERE RescheduleCount > 0 AND OriginalDoDate IS NOT NULL AND LastRescheduleDate IS NOT NULL;
                    """);
            m.Sql("""
                IF EXISTS (SELECT 1 FROM PushTypes WHERE (Id = 262 AND Label <> N'PushReserveTimeChange')
                    OR (Id <> 262 AND Label = N'PushReserveTimeChange'))
                    THROW 51000, 'PushReserveTimeChange ID collision', 1;
                IF NOT EXISTS (SELECT 1 FROM PushTypes WHERE Id = 262)
                BEGIN
                    SET IDENTITY_INSERT PushTypes ON;
                    INSERT INTO PushTypes (Id, Name, Label) VALUES (262, N'پیشنهاد و پاسخ تغییر زمان رزرو', N'PushReserveTimeChange');
                    SET IDENTITY_INSERT PushTypes OFF;
                END;
                IF NOT EXISTS (SELECT 1 FROM PushPatterns WHERE PushTypeId = 262)
                    INSERT INTO PushPatterns (PushTypeId, Title, Body, Url, Tag, IsActive)
                    VALUES (262, N'تغییر زمان رزرو', N'{0}، {1}', N'{2}', N'reserve-time-change', 1);
                """);
        }

        protected override void Down(MigrationBuilder m)
        {
            m.DropTable("ReservationTimeChanges");
            // Existing inbox deliveries reference the push pattern, even after rollback.
        }
    }
}
