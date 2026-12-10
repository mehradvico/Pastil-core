using System;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Persistence.Context;

namespace Persistence.Migrations;

[DbContext(typeof(DataBaseContext))]
[Migration("20261209150000_ReserveVenueInvoicesAndAmountReview")]
public class ReserveVenueInvoicesAndAmountReview : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>("PerformedQuantity", "ClinicReserveItems", type: "int", nullable: true);
        migrationBuilder.AddColumn<int>("PerformedQuantity", "GroomerReserveItems", type: "int", nullable: true);
        migrationBuilder.AddColumn<bool>("IsAdditional", "ReserveInvoices", type: "bit", nullable: false, defaultValue: false);
        migrationBuilder.AddColumn<long>("ParentInvoiceId", "ReserveInvoices", type: "bigint", nullable: true);
        migrationBuilder.AddColumn<string>("InvoiceNumber", "ReserveInvoices", type: "nvarchar(100)", maxLength: 100, nullable: true);
        migrationBuilder.DropIndex("IX_ReserveInvoices_Kind_ReserveId", "ReserveInvoices");
        migrationBuilder.CreateIndex("IX_ReserveInvoices_Kind_ReserveId", "ReserveInvoices",
            new[] { "Kind", "ReserveId" }, unique: true, filter: "[IsAdditional] = 0");
        migrationBuilder.CreateIndex("IX_ReserveInvoices_Kind_ReserveId_ParentInvoiceId", "ReserveInvoices",
            new[] { "Kind", "ReserveId", "ParentInvoiceId" });
        migrationBuilder.CreateIndex("IX_ReserveInvoices_Kind_ReserveId_InvoiceNumber", "ReserveInvoices",
            new[] { "Kind", "ReserveId", "InvoiceNumber" }, unique: true, filter: "[ParentInvoiceId] IS NULL AND [InvoiceNumber] IS NOT NULL");
        migrationBuilder.CreateIndex("IX_ReserveInvoices_ParentInvoiceId", "ReserveInvoices", "ParentInvoiceId");
        migrationBuilder.AddForeignKey("FK_ReserveInvoices_ReserveInvoices_ParentInvoiceId", "ReserveInvoices",
            "ParentInvoiceId", "ReserveInvoices", principalColumn: "Id", onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddColumn<DateTime>("AmountConfirmedAt", "ReservationAutomationFacts", type: "datetime2", nullable: true);
        migrationBuilder.AddColumn<DateTime>("AmountRejectedAt", "ReservationAutomationFacts", type: "datetime2", nullable: true);
        migrationBuilder.AddColumn<decimal>("ReviewedFinalAmount", "ReservationAutomationFacts", type: "decimal(18,2)", precision: 18, scale: 2, nullable: true);
        migrationBuilder.AddColumn<string>("AmountDisputeReason", "ReservationAutomationFacts", type: "nvarchar(1000)", maxLength: 1000, nullable: true);

        migrationBuilder.Sql("""
            DECLARE @sms nvarchar(100) = N'ReserveVenueFinalAmount',
                    @push nvarchar(100) = N'PushReserveVenueFinalAmount',
                    @title nvarchar(100) = N'تأیید مبلغ رزرو',
                    @body nvarchar(500) = N'مبلغ نهایی رزرو %token در %token10، %token2 تومان است. لطفاً مبلغ را بررسی کنید. %token20';

            IF NOT EXISTS (SELECT 1 FROM dbo.MessageTypes WHERE Label = @sms)
                INSERT dbo.MessageTypes (Name, Label, Body, Description, Pattern) VALUES (@title, @sms, @body, @title, @body);

            INSERT dbo.SmsSettings (SmsTypeId, SmsNumberId)
                SELECT t.Id, n.Id FROM dbo.MessageTypes t
                CROSS JOIN (SELECT TOP (1) n.Id FROM dbo.SmsNumbers n
                    JOIN dbo.SmsProviders p ON p.Id = n.SmsProviderId
                    WHERE p.Label = N'Kavenegar' ORDER BY n.Id) n
                WHERE t.Label = @sms AND NOT EXISTS (SELECT 1 FROM dbo.SmsSettings s WHERE s.SmsTypeId = t.Id);

            IF NOT EXISTS (SELECT 1 FROM dbo.PushTypes WHERE Label = @push)
                INSERT dbo.PushTypes (Name, Label) VALUES (@title, @push);
            INSERT dbo.PushPatterns (PushTypeId, Title, Body, Url, Tag, IsActive)
                SELECT t.Id, @title, N'مبلغ نهایی رزرو {0} در {3}، {1} تومان است. لطفاً مبلغ را بررسی کنید.',
                       N'{4}', N'venue-final-amount-{0}', 1
                FROM dbo.PushTypes t WHERE t.Label = @push AND NOT EXISTS (SELECT 1 FROM dbo.PushPatterns p WHERE p.PushTypeId = t.Id);
            INSERT dbo.PushSettings (PushPatternId, IsEnabled)
                SELECT p.Id, 1 FROM dbo.PushPatterns p JOIN dbo.PushTypes t ON t.Id = p.PushTypeId
                WHERE t.Label = @push AND NOT EXISTS (SELECT 1 FROM dbo.PushSettings s WHERE s.PushPatternId = p.Id);
            """);

        migrationBuilder.Sql("""
            DECLARE @label nvarchar(100) = N'PushClinicReserveItemRemoved';
            IF NOT EXISTS (SELECT 1 FROM dbo.PushTypes WHERE Label = @label)
                INSERT dbo.PushTypes (Name, Label) VALUES (N'حذف بسته از رزرو کلینیک', @label);
            INSERT dbo.PushPatterns (PushTypeId, Title, Body, Url, Tag, IsActive)
                SELECT t.Id, N'بسته از رزرو حذف شد', N'بستهٔ «{0}» از رزرو کلینیک شما حذف شد. جزئیات خدمات را در صفحهٔ رزرو ببینید.',
                       N'/clinic/reserve-center-{2}', N'clinic-reserve-item-removed-{1}', 1
                FROM dbo.PushTypes t WHERE t.Label = @label AND NOT EXISTS (SELECT 1 FROM dbo.PushPatterns p WHERE p.PushTypeId = t.Id);
            INSERT dbo.PushSettings (PushPatternId, IsEnabled)
                SELECT p.Id, 1 FROM dbo.PushPatterns p JOIN dbo.PushTypes t ON t.Id = p.PushTypeId
                WHERE t.Label = @label AND NOT EXISTS (SELECT 1 FROM dbo.PushSettings s WHERE s.PushPatternId = p.Id);
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            IF EXISTS (SELECT 1 FROM dbo.ReserveInvoices WHERE IsAdditional = 1)
                OR EXISTS (SELECT 1 FROM dbo.ClinicReserveItems WHERE PerformedQuantity IS NOT NULL)
                OR EXISTS (SELECT 1 FROM dbo.GroomerReserveItems WHERE PerformedQuantity IS NOT NULL)
                OR EXISTS (SELECT 1 FROM dbo.ReservationAutomationFacts WHERE ReviewedFinalAmount IS NOT NULL)
                THROW 51000, 'Venue completion data must be exported and migrated before rollback.', 1;
            """);
        migrationBuilder.DropForeignKey("FK_ReserveInvoices_ReserveInvoices_ParentInvoiceId", "ReserveInvoices");
        migrationBuilder.DropIndex("IX_ReserveInvoices_ParentInvoiceId", "ReserveInvoices");
        migrationBuilder.DropIndex("IX_ReserveInvoices_Kind_ReserveId_InvoiceNumber", "ReserveInvoices");
        migrationBuilder.DropIndex("IX_ReserveInvoices_Kind_ReserveId_ParentInvoiceId", "ReserveInvoices");
        migrationBuilder.DropIndex("IX_ReserveInvoices_Kind_ReserveId", "ReserveInvoices");
        migrationBuilder.CreateIndex("IX_ReserveInvoices_Kind_ReserveId", "ReserveInvoices", new[] { "Kind", "ReserveId" }, unique: true);
        migrationBuilder.DropColumn("InvoiceNumber", "ReserveInvoices");
        migrationBuilder.DropColumn("ParentInvoiceId", "ReserveInvoices");
        migrationBuilder.DropColumn("IsAdditional", "ReserveInvoices");
        migrationBuilder.DropColumn("PerformedQuantity", "GroomerReserveItems");
        migrationBuilder.DropColumn("PerformedQuantity", "ClinicReserveItems");
        migrationBuilder.DropColumn("AmountConfirmedAt", "ReservationAutomationFacts");
        migrationBuilder.DropColumn("AmountRejectedAt", "ReservationAutomationFacts");
        migrationBuilder.DropColumn("ReviewedFinalAmount", "ReservationAutomationFacts");
        migrationBuilder.DropColumn("AmountDisputeReason", "ReservationAutomationFacts");
    }
}
