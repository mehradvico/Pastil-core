using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Persistence.Context;

namespace Persistence.Migrations;

[DbContext(typeof(DataBaseContext))]
[Migration("20261217120000_AddClubYalda")]
public sealed class AddClubYalda : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>("RemainingAiMessages", "ClubRewardRedemptions", nullable: true);
        // Multiple earned chances may independently give the same reward.
        migrationBuilder.DropIndex("IX_ClubRewardOffers_UserId_RewardTemplateId", "ClubRewardOffers");
        migrationBuilder.CreateIndex("IX_ClubRewardOffers_UserId_RewardTemplateId", "ClubRewardOffers",
            new[] { "UserId", "RewardTemplateId" }, unique: true, filter: "[SourceType] <> 3");
        migrationBuilder.Sql("""
            CREATE TABLE [ClubYaldaParticipations] (
                [Year] int NOT NULL,
                [UserId] bigint NOT NULL,
                [Chance] int NOT NULL,
                [SessionId] uniqueidentifier NOT NULL,
                [DrawTicket] int NULL,
                [OpenedAt] datetimeoffset NOT NULL,
                [DismissedAt] datetimeoffset NULL,
                [DrawnAt] datetimeoffset NULL,
                [Slice] int NULL,
                [Prize] int NULL,
                [RewardRedemptionId] bigint NULL,
                CONSTRAINT [PK_ClubYaldaParticipations] PRIMARY KEY ([Year], [UserId], [Chance]),
                CONSTRAINT [CK_ClubYaldaParticipation_Ticket] CHECK (
                    ([Chance] = 0 AND [DrawTicket] IS NULL) OR
                    ([Chance] > 0 AND [DrawTicket] IS NOT NULL AND [DrawTicket] BETWEEN 0 AND 999)),
                CONSTRAINT [FK_ClubYaldaParticipations_Users_UserId] FOREIGN KEY ([UserId]) REFERENCES [Users] ([Id]),
                CONSTRAINT [FK_ClubYaldaParticipations_ClubRewardRedemptions_RewardRedemptionId]
                    FOREIGN KEY ([RewardRedemptionId]) REFERENCES [ClubRewardRedemptions] ([Id]),
                CONSTRAINT [CK_ClubYaldaParticipation_Result] CHECK (
                    ([DrawnAt] IS NULL AND [Slice] IS NULL AND [Prize] IS NULL AND [RewardRedemptionId] IS NULL)
                    OR ([Chance] > 0 AND [DrawnAt] IS NOT NULL AND [DismissedAt] IS NULL AND [Slice] IS NOT NULL AND [Slice] BETWEEN 1 AND 8
                        AND [Prize] IS NOT NULL AND (([Prize] = 8 AND [RewardRedemptionId] IS NULL)
                        OR ([Prize] BETWEEN 3 AND 7 AND [RewardRedemptionId] IS NOT NULL))))
            );
            CREATE INDEX [IX_ClubYaldaParticipations_UserId] ON [ClubYaldaParticipations] ([UserId]);
            CREATE UNIQUE INDEX [IX_ClubYaldaParticipations_Year_UserId_SessionId] ON [ClubYaldaParticipations] ([Year], [UserId], [SessionId]);
            CREATE INDEX [IX_ClubYaldaParticipations_RewardRedemptionId] ON [ClubYaldaParticipations] ([RewardRedemptionId]);

            DECLARE @expiry datetimeoffset = '2026-12-29T00:00:00+03:30';
            INSERT INTO [ClubRewardTemplates]
                ([Name], [Title], [RewardType], [ApplicationMethod], [BenefitValue], [PointCost],
                 [ExpirationType], [FixedExpirationDate], [EndDate], [FundingType], [IsAutomationAllowed],
                 [IsManualAllowed], [Active], [NotificationLevel], [CreateDate], [StartDate])
            SELECT t.Name, t.Title, t.Kind, t.Method, t.Amount, 0, 5, @expiry, @expiry, 1, 0, 0, 1, 1, SYSUTCDATETIME(), SYSDATETIMEOFFSET()
            FROM (VALUES
                (N'Yalda1405-3', N'یک رزرو رایگان پت‌رسان', 2, 10, 100),
                (N'Yalda1405-4', N'کد تخفیف ۵ درصدی خرید محصول', 2, 1, 5),
                (N'Yalda1405-5', N'۱۰۰ هزار تومان اعتبار کیف پول', 4, 1, 100000),
                (N'Yalda1405-6', N'۵۰ هزار تومان اعتبار کیف پول', 4, 1, 50000),
                (N'Yalda1405-7', N'۱۰ پیام هوش مصنوعی پاستیل', 10, 4, 10)
            ) AS t(Name, Title, Kind, Method, Amount)
            WHERE NOT EXISTS (SELECT 1 FROM [ClubRewardTemplates] r WHERE r.Name = t.Name);
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            IF EXISTS (SELECT 1 FROM [ClubYaldaParticipations])
                THROW 51000, 'Cannot remove recorded Yalda participations.', 1;
            DELETE t FROM [ClubRewardTemplates] t WHERE t.Name LIKE 'Yalda1405-[3-7]'
                AND NOT EXISTS (SELECT 1 FROM [ClubRewardOffers] o WHERE o.RewardTemplateId = t.Id);
            """);
        migrationBuilder.DropTable("ClubYaldaParticipations");
        migrationBuilder.DropIndex("IX_ClubRewardOffers_UserId_RewardTemplateId", "ClubRewardOffers");
        migrationBuilder.CreateIndex("IX_ClubRewardOffers_UserId_RewardTemplateId", "ClubRewardOffers",
            new[] { "UserId", "RewardTemplateId" }, unique: true);
        migrationBuilder.DropColumn("RemainingAiMessages", "ClubRewardRedemptions");
    }
}
