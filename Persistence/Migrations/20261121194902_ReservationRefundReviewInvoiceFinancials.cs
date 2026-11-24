using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Persistence.Context;

#nullable disable

namespace Persistence.Migrations
{
    /// <inheritdoc />
    [DbContext(typeof(DataBaseContext)), Migration("20261121194902_ReservationRefundReviewInvoiceFinancials")]
    public partial class ReservationRefundReviewInvoiceFinancials : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<string>(name: "ContentType", table: "ReserveInvoices", type: "nvarchar(120)",
                maxLength: 120, nullable: false, oldClrType: typeof(string), oldType: "nvarchar(40)", oldMaxLength: 40);
            migrationBuilder.Sql("""
                IF NOT EXISTS(SELECT 1 FROM dbo.NoticeTypes WHERE Label=N'ReservationRefund.Pending')
                  INSERT dbo.NoticeTypes(Label,Title,Name,NavigationTemplate,Importance,IsActive)
                  VALUES(N'ReservationRefund.Pending',N'تأیید بازپرداخت رزرو {kind} #{reserveId}',
                    N'{elapsed}بازپرداخت {amount} تومان منتظر تأیید ادمین است. علت: {reason}',N'{url}',3,1);
                ELSE UPDATE dbo.NoticeTypes SET Importance=3,IsActive=1,NavigationTemplate=N'{url}' WHERE Label=N'ReservationRefund.Pending';
                """);
            migrationBuilder.AddColumn<decimal>(
                name: "DiscountAmount",
                table: "ReserveInvoices",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "FinalAmount",
                table: "ReserveInvoices",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "FinancialsConfirmedAt",
                table: "ReserveInvoices",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "FinancialsConfirmedByUserId",
                table: "ReserveInvoices",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "InvoiceCurrency",
                table: "ReserveInvoices",
                type: "nvarchar(3)",
                maxLength: 3,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LineItemsJson",
                table: "ReserveInvoices",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "Subtotal",
                table: "ReserveInvoices",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "TaxAmount",
                table: "ReserveInvoices",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "TaxPercent",
                table: "ReserveInvoices",
                type: "decimal(9,4)",
                precision: 9,
                scale: 4,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "ReservationRefundRequests",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Kind = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false),
                    ReserveId = table.Column<long>(type: "bigint", nullable: false),
                    UserId = table.Column<long>(type: "bigint", nullable: false),
                    Amount = table.Column<double>(type: "float", nullable: false),
                    SourceKey = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    Status = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    DueAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    DecidedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    DecidedByUserId = table.Column<long>(type: "bigint", nullable: true),
                    DecisionNote = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    WalletId = table.Column<long>(type: "bigint", nullable: true),
                    NoticeNotifiedAt = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ReservationRefundRequests", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ReservationRefundRequests_Kind_ReserveId_CreatedAt",
                table: "ReservationRefundRequests",
                columns: new[] { "Kind", "ReserveId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_ReservationRefundRequests_SourceKey",
                table: "ReservationRefundRequests",
                column: "SourceKey",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ReservationRefundRequests_Status_NoticeNotifiedAt",
                table: "ReservationRefundRequests",
                columns: new[] { "Status", "NoticeNotifiedAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("UPDATE dbo.NoticeTypes SET IsActive=0 WHERE Label=N'ReservationRefund.Pending';");
            migrationBuilder.AlterColumn<string>(name: "ContentType", table: "ReserveInvoices", type: "nvarchar(40)",
                maxLength: 40, nullable: false, oldClrType: typeof(string), oldType: "nvarchar(120)", oldMaxLength: 120);
            migrationBuilder.DropTable(
                name: "ReservationRefundRequests");

            migrationBuilder.DropColumn(
                name: "DiscountAmount",
                table: "ReserveInvoices");

            migrationBuilder.DropColumn(
                name: "FinalAmount",
                table: "ReserveInvoices");

            migrationBuilder.DropColumn(
                name: "FinancialsConfirmedAt",
                table: "ReserveInvoices");

            migrationBuilder.DropColumn(
                name: "FinancialsConfirmedByUserId",
                table: "ReserveInvoices");

            migrationBuilder.DropColumn(
                name: "InvoiceCurrency",
                table: "ReserveInvoices");

            migrationBuilder.DropColumn(
                name: "LineItemsJson",
                table: "ReserveInvoices");

            migrationBuilder.DropColumn(
                name: "Subtotal",
                table: "ReserveInvoices");

            migrationBuilder.DropColumn(
                name: "TaxAmount",
                table: "ReserveInvoices");

            migrationBuilder.DropColumn(
                name: "TaxPercent",
                table: "ReserveInvoices");
        }
    }
}
