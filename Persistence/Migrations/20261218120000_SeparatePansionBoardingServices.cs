using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Persistence.Context;

namespace Persistence.Migrations;

[DbContext(typeof(DataBaseContext))]
[Migration("20261218120000_SeparatePansionBoardingServices")]
public sealed class SeparatePansionBoardingServices : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint("CK_Pansions_NonInfectiousCareMode", "Pansions");
        migrationBuilder.AddColumn<bool>("OffersNormalBoarding", "Pansions", type: "bit", nullable: false, defaultValue: false);
        migrationBuilder.AddColumn<long>("SplitFromPansionId", "Pansions", type: "bigint", nullable: true);
        migrationBuilder.CreateIndex("IX_Pansions_SplitFromPansionId", "Pansions", "SplitFromPansionId",
            unique: true, filter: "[SplitFromPansionId] IS NOT NULL");
        migrationBuilder.AddForeignKey("FK_Pansions_Pansions_SplitFromPansionId", "Pansions", "SplitFromPansionId",
            "Pansions", principalColumn: "Id", onDelete: ReferentialAction.Restrict);
        SetUpdateDateTrigger(migrationBuilder, includeServices: true);

        migrationBuilder.Sql("""
            DECLARE @split TABLE (BoardingId bigint PRIMARY KEY, DaycareId bigint NOT NULL);

            INSERT INTO [Pansions] (
                [SplitFromPansionId], [IsDaycare], [OffersNormalBoarding], [IsInfectious], [IsNonInfectiousCare],
                [Name], [ProviderId], [StateId], [CityId], [AddressValue], [Location], [PictureId],
                [Discription], [Regulations], [OpenHour], [CloseHour], [SchoolPrice], [PansionPrice],
                [CommissionPercent], [HourlyCommissionPercent], [DailyCommissionPercent],
                [Active], [Approve], [ApprovalValue], [ShowToSite], [Suggested], [Deleted],
                [CommentCount], [RateAvg], [RateCount])
            OUTPUT inserted.[SplitFromPansionId], inserted.[Id] INTO @split (BoardingId, DaycareId)
            SELECT s.[Id], 1, 0, s.[IsInfectious], 0,
                   s.[Name], s.[ProviderId], s.[StateId], s.[CityId], s.[AddressValue], s.[Location], s.[PictureId],
                   s.[Discription], s.[Regulations], s.[OpenHour], s.[CloseHour], s.[SchoolPrice], 0,
                   s.[CommissionPercent], s.[HourlyCommissionPercent], 0,
                   s.[Active], s.[Approve], s.[ApprovalValue], s.[ShowToSite], s.[Suggested], 0, 0, 0, 0
            FROM [Pansions] s
            WHERE s.[IsDaycare] IS NULL AND s.[Deleted] = 0 AND s.[PansionPrice] > 0 AND s.[SchoolPrice] > 0;

            INSERT INTO [PansionPets] ([PansionId], [PetId], [PetSize], [SchoolPrice], [PansionPrice], [Deleted])
            SELECT s.DaycareId, p.[PetId], p.[PetSize], p.[SchoolPrice], NULL, 0
            FROM @split s JOIN [PansionPets] p ON p.[PansionId] = s.BoardingId AND p.[Deleted] = 0;

            INSERT INTO [PansionPictures] ([PansionId], [PictureId], [Label], [Deleted])
            SELECT s.DaycareId, p.[PictureId], p.[Label], 0
            FROM @split s JOIN [PansionPictures] p ON p.[PansionId] = s.BoardingId AND p.[Deleted] = 0;

            -- Reservation IDs, venue references, settlement history and historical rates stay on the original rows.
            UPDATE [Pansions]
            SET [IsDaycare] = CASE WHEN [SchoolPrice] > 0 AND [PansionPrice] <= 0 THEN 1 ELSE 0 END
            WHERE [IsDaycare] IS NULL;

            UPDATE [Pansions] SET [IsNonInfectiousCare] = 0 WHERE [IsDaycare] = 1 AND [IsNonInfectiousCare] = 1;
            UPDATE [Pansions] SET [OffersNormalBoarding] = 1
            WHERE [IsDaycare] = 0 AND [IsInfectious] = 0 AND [IsNonInfectiousCare] = 0;
            """);

        migrationBuilder.AlterColumn<bool>("IsDaycare", "Pansions", type: "bit", nullable: false,
            oldClrType: typeof(bool), oldType: "bit", oldNullable: true);
        migrationBuilder.AddCheckConstraint("CK_Pansions_BoardingServices", "Pansions",
            "([IsDaycare] = 1 AND [OffersNormalBoarding] = 0 AND [IsNonInfectiousCare] = 0) OR ([IsDaycare] = 0 AND ([OffersNormalBoarding] = 1 OR [IsInfectious] = 1 OR [IsNonInfectiousCare] = 1))");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            IF EXISTS (SELECT 1 FROM [Pansions] WHERE [SplitFromPansionId] IS NOT NULL
                       OR CAST([OffersNormalBoarding] AS int) + CAST([IsInfectious] AS int) + CAST([IsNonInfectiousCare] AS int) > 1)
                THROW 51000, 'Reconcile split daycare histories and multi-service boarding profiles before downgrading.', 1;
            """);
        SetUpdateDateTrigger(migrationBuilder, includeServices: false);
        migrationBuilder.DropCheckConstraint("CK_Pansions_BoardingServices", "Pansions");
        migrationBuilder.DropForeignKey("FK_Pansions_Pansions_SplitFromPansionId", "Pansions");
        migrationBuilder.DropIndex("IX_Pansions_SplitFromPansionId", "Pansions");
        migrationBuilder.DropColumn("SplitFromPansionId", "Pansions");
        migrationBuilder.DropColumn("OffersNormalBoarding", "Pansions");
        migrationBuilder.AlterColumn<bool>("IsDaycare", "Pansions", type: "bit", nullable: true,
            oldClrType: typeof(bool), oldType: "bit");
        migrationBuilder.AddCheckConstraint("CK_Pansions_NonInfectiousCareMode", "Pansions",
            "[IsNonInfectiousCare] = 0 OR ([IsInfectious] = 0 AND ([IsDaycare] IS NULL OR [IsDaycare] = 0))");
    }

    private static void SetUpdateDateTrigger(MigrationBuilder migrationBuilder, bool includeServices)
    {
        string Values(string row) => $"""
            {row}.[Active], CONVERT(varbinary(max), {row}.[AddressValue]), CONVERT(varbinary(max), {row}.[ApprovalValue]),
            {row}.[Approve], {row}.[CityId], CONVERT(varbinary(max), {row}.[CloseHour]), {row}.[CommentCount],
            {row}.[CommissionPercent], {row}.[DailyCommissionPercent], {row}.[DeleteDate], {row}.[Deleted], {row}.[DeletedByUserId],
            CONVERT(varbinary(max), {row}.[Discription]), {row}.[HourlyCommissionPercent], {row}.[IsDaycare], {row}.[IsInfectious],
            {row}.[Location].STSrid, {row}.[Location].STAsBinary(), CONVERT(varbinary(max), {row}.[Name]),
            CONVERT(varbinary(max), {row}.[OpenHour]), {row}.[PansionPrice], {row}.[PictureId], {row}.[ProviderId],
            {row}.[RateAvg], {row}.[RateCount], CONVERT(varbinary(max), {row}.[Regulations]), {row}.[SchoolPrice],
            {row}.[ShowToSite], {row}.[StateId], {row}.[Suggested]
            """ + (includeServices ? $", {row}.[OffersNormalBoarding], {row}.[IsNonInfectiousCare], {row}.[SplitFromPansionId]" : "");
        var trigger = $"""
            CREATE OR ALTER TRIGGER [dbo].[TR_Pansions_CacheUpdateDate]
            ON [dbo].[Pansions] AFTER INSERT, UPDATE AS
            BEGIN
                SET NOCOUNT ON;
                IF TRIGGER_NESTLEVEL(OBJECT_ID(N'[dbo].[TR_Pansions_CacheUpdateDate]')) > 1 RETURN;
                DECLARE @now datetime2(7) = SYSDATETIME();
                UPDATE target SET [UpdateDate] = CASE WHEN previous.[UpdateDate] >= @now
                    THEN DATEADD(NANOSECOND, 100, previous.[UpdateDate]) ELSE @now END
                FROM [dbo].[Pansions] target JOIN inserted changed ON changed.[Id] = target.[Id]
                LEFT JOIN deleted previous ON previous.[Id] = changed.[Id]
                WHERE previous.[Id] IS NULL OR EXISTS (SELECT changed.[UpdateDate] EXCEPT SELECT previous.[UpdateDate])
                    OR EXISTS (SELECT {Values("changed")} EXCEPT SELECT {Values("previous")});
            END
            """;
        migrationBuilder.Sql("EXEC(N'" + trigger.Replace("'", "''") + "');");
    }
}
