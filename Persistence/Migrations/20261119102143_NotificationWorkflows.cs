using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Persistence.Migrations
{
    /// <inheritdoc />
    public partial class NotificationWorkflows : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "CoachTrainingSessions",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    CoachReserveId = table.Column<long>(type: "bigint", nullable: false),
                    SessionNumber = table.Column<int>(type: "int", nullable: false),
                    ScheduledAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CompletedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    Cancelled = table.Column<bool>(type: "bit", nullable: false),
                    RecordedByUserId = table.Column<long>(type: "bigint", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CoachTrainingSessions", x => x.Id);
                    table.CheckConstraint("CK_CoachTrainingSessions_Number", "[SessionNumber] > 0");
                    table.ForeignKey(
                        name: "FK_CoachTrainingSessions_CoachReserves_CoachReserveId",
                        column: x => x.CoachReserveId,
                        principalTable: "CoachReserves",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CoachTrainingSessions_Users_RecordedByUserId",
                        column: x => x.RecordedByUserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "NotificationCampaigns",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Kind = table.Column<int>(type: "int", nullable: false),
                    DeduplicationKey = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    Title = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Body = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    StartsAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    EndsAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    HolidayFrom = table.Column<DateTime>(type: "date", nullable: true),
                    HolidayTo = table.Column<DateTime>(type: "date", nullable: true),
                    PetTypeId = table.Column<long>(type: "bigint", nullable: true),
                    Active = table.Column<bool>(type: "bit", nullable: false),
                    CreatedByAdminId = table.Column<long>(type: "bigint", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ApprovedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ApprovedByAdminId = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_NotificationCampaigns", x => x.Id);
                    table.CheckConstraint("CK_NotificationCampaigns_Approval", "[Active] = 0 OR ([ApprovedAtUtc] IS NOT NULL AND [ApprovedByAdminId] IS NOT NULL)");
                    table.CheckConstraint("CK_NotificationCampaigns_Kind", "([Kind] = 1 AND [HolidayFrom] IS NOT NULL AND [HolidayTo] IS NOT NULL AND [HolidayTo] >= [HolidayFrom]) OR ([Kind] = 2 AND [PetTypeId] IS NOT NULL)");
                    table.CheckConstraint("CK_NotificationCampaigns_Window", "[EndsAtUtc] > [StartsAtUtc]");
                    table.ForeignKey(
                        name: "FK_NotificationCampaigns_Pets_PetTypeId",
                        column: x => x.PetTypeId,
                        principalTable: "Pets",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_NotificationCampaigns_Users_ApprovedByAdminId",
                        column: x => x.ApprovedByAdminId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_NotificationCampaigns_Users_CreatedByAdminId",
                        column: x => x.CreatedByAdminId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "OrderDeliveryResolutions",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ProductOrderId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    ReportedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Result = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    ResolvedByAdminId = table.Column<long>(type: "bigint", nullable: false),
                    ResolvedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OrderDeliveryResolutions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_OrderDeliveryResolutions_ProductOrders_ProductOrderId",
                        column: x => x.ProductOrderId,
                        principalTable: "ProductOrders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_OrderDeliveryResolutions_Users_ResolvedByAdminId",
                        column: x => x.ResolvedByAdminId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PansionStayEvents",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    PansionReserveId = table.Column<long>(type: "bigint", nullable: false),
                    Kind = table.Column<int>(type: "int", nullable: false),
                    ReportDate = table.Column<DateTime>(type: "date", nullable: false),
                    Text = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    PictureId = table.Column<long>(type: "bigint", nullable: true),
                    RecordedByUserId = table.Column<long>(type: "bigint", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PansionStayEvents", x => x.Id);
                    table.CheckConstraint("CK_PansionStayEvents_KindPicture", "[Kind] = 1 OR ([Kind] = 2 AND [PictureId] IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_PansionStayEvents_PansionReserves_PansionReserveId",
                        column: x => x.PansionReserveId,
                        principalTable: "PansionReserves",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PansionStayEvents_Pictures_PictureId",
                        column: x => x.PictureId,
                        principalTable: "Pictures",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PansionStayEvents_Users_RecordedByUserId",
                        column: x => x.RecordedByUserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_CoachTrainingSessions_Cancelled_ScheduledAt",
                table: "CoachTrainingSessions",
                columns: new[] { "Cancelled", "ScheduledAt" });

            migrationBuilder.CreateIndex(
                name: "IX_CoachTrainingSessions_CoachReserveId_SessionNumber",
                table: "CoachTrainingSessions",
                columns: new[] { "CoachReserveId", "SessionNumber" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CoachTrainingSessions_RecordedByUserId",
                table: "CoachTrainingSessions",
                column: "RecordedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_NotificationCampaigns_Active_StartsAtUtc_EndsAtUtc",
                table: "NotificationCampaigns",
                columns: new[] { "Active", "StartsAtUtc", "EndsAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_NotificationCampaigns_ApprovedByAdminId",
                table: "NotificationCampaigns",
                column: "ApprovedByAdminId");

            migrationBuilder.CreateIndex(
                name: "IX_NotificationCampaigns_CreatedByAdminId",
                table: "NotificationCampaigns",
                column: "CreatedByAdminId");

            migrationBuilder.CreateIndex(
                name: "IX_NotificationCampaigns_DeduplicationKey",
                table: "NotificationCampaigns",
                column: "DeduplicationKey",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_NotificationCampaigns_PetTypeId",
                table: "NotificationCampaigns",
                column: "PetTypeId");

            migrationBuilder.CreateIndex(
                name: "IX_OrderDeliveryResolutions_ProductOrderId_ReportedAt",
                table: "OrderDeliveryResolutions",
                columns: new[] { "ProductOrderId", "ReportedAt" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_OrderDeliveryResolutions_ResolvedAtUtc",
                table: "OrderDeliveryResolutions",
                column: "ResolvedAtUtc");

            migrationBuilder.CreateIndex(
                name: "IX_OrderDeliveryResolutions_ResolvedByAdminId",
                table: "OrderDeliveryResolutions",
                column: "ResolvedByAdminId");

            migrationBuilder.CreateIndex(
                name: "IX_PansionStayEvents_CreatedAtUtc",
                table: "PansionStayEvents",
                column: "CreatedAtUtc");

            migrationBuilder.CreateIndex(
                name: "IX_PansionStayEvents_OneArrival",
                table: "PansionStayEvents",
                column: "PansionReserveId",
                unique: true,
                filter: "[Kind] = 1");

            migrationBuilder.CreateIndex(
                name: "IX_PansionStayEvents_PansionReserveId_Kind_ReportDate",
                table: "PansionStayEvents",
                columns: new[] { "PansionReserveId", "Kind", "ReportDate" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PansionStayEvents_PictureId",
                table: "PansionStayEvents",
                column: "PictureId");

            migrationBuilder.CreateIndex(
                name: "IX_PansionStayEvents_RecordedByUserId",
                table: "PansionStayEvents",
                column: "RecordedByUserId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CoachTrainingSessions");

            migrationBuilder.DropTable(
                name: "NotificationCampaigns");

            migrationBuilder.DropTable(
                name: "OrderDeliveryResolutions");

            migrationBuilder.DropTable(
                name: "PansionStayEvents");
        }
    }
}
