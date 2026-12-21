using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Persistence.Context;

namespace Persistence.Migrations;

[DbContext(typeof(DataBaseContext))]
[Migration("20261221100000_PansionServicePrices")]
public sealed class PansionServicePrices : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint("CK_Pansions_BoardingServices", "Pansions");
        migrationBuilder.AlterColumn<bool>("IsDaycare", "Pansions", type: "bit", nullable: true,
            oldClrType: typeof(bool), oldType: "bit");
        migrationBuilder.AddColumn<bool>("DaycareInfectiousOnly", "Pansions", type: "bit", nullable: false, defaultValue: false);
        migrationBuilder.AddColumn<double>("InfectiousPrice", "Pansions", type: "float", nullable: false, defaultValue: 0d);
        migrationBuilder.AddColumn<double>("TherapeuticPrice", "Pansions", type: "float", nullable: false, defaultValue: 0d);
        migrationBuilder.AddColumn<double>("InfectiousPrice", "PansionPets", type: "float", nullable: true);
        migrationBuilder.AddColumn<double>("TherapeuticPrice", "PansionPets", type: "float", nullable: true);
        migrationBuilder.AddColumn<int>("ServiceKind", "PansionReserves", type: "int", nullable: true);
        SetCacheTrigger(migrationBuilder, includePrices: true);

        migrationBuilder.Sql("""
            UPDATE [Pansions]
            SET [InfectiousPrice] = CASE WHEN [IsInfectious] = 1 THEN [PansionPrice] ELSE 0 END,
                [TherapeuticPrice] = CASE WHEN [IsNonInfectiousCare] = 1 THEN [PansionPrice] ELSE 0 END
            WHERE [IsDaycare] = 0 AND ([IsInfectious] = 1 OR [IsNonInfectiousCare] = 1);

            UPDATE [Pansions]
            SET [DaycareInfectiousOnly] = 1, [IsInfectious] = 0
            WHERE [IsDaycare] = 1 AND [IsInfectious] = 1;

            UPDATE rate
            SET [InfectiousPrice] = CASE WHEN profile.[IsInfectious] = 1 THEN rate.[PansionPrice] END,
                [TherapeuticPrice] = CASE WHEN profile.[IsNonInfectiousCare] = 1 THEN rate.[PansionPrice] END
            FROM [PansionPets] rate
            JOIN [Pansions] profile ON profile.[Id] = rate.[PansionId]
            WHERE profile.[IsDaycare] = 0 AND rate.[PansionPrice] > 0
                AND (profile.[IsInfectious] = 1 OR profile.[IsNonInfectiousCare] = 1);
            """);

        migrationBuilder.AddCheckConstraint("CK_Pansions_Services", "Pansions",
            "([IsDaycare] IS NOT NULL AND [IsDaycare] = 1 AND [OffersNormalBoarding] = 0 AND [IsInfectious] = 0 AND [IsNonInfectiousCare] = 0) OR (([IsDaycare] IS NULL OR [IsDaycare] = 0) AND ([OffersNormalBoarding] = 1 OR [IsInfectious] = 1 OR [IsNonInfectiousCare] = 1))");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            IF EXISTS (
                SELECT 1 FROM [Pansions]
                WHERE [IsDaycare] IS NULL
                   OR ([IsInfectious] = 1 AND [InfectiousPrice] <> [PansionPrice])
                   OR ([IsNonInfectiousCare] = 1 AND [TherapeuticPrice] <> [PansionPrice])
            ) OR EXISTS (
                SELECT 1 FROM [PansionPets] p JOIN [Pansions] v ON v.[Id] = p.[PansionId]
                WHERE (v.[IsInfectious] = 1 AND ISNULL(p.[InfectiousPrice], 0) <> ISNULL(p.[PansionPrice], 0))
                   OR (v.[IsNonInfectiousCare] = 1 AND ISNULL(p.[TherapeuticPrice], 0) <> ISNULL(p.[PansionPrice], 0))
            )
                THROW 51000, 'Reconcile combined profiles and independent tariffs before downgrading.', 1;
            """);
        migrationBuilder.DropCheckConstraint("CK_Pansions_Services", "Pansions");
        SetCacheTrigger(migrationBuilder, includePrices: false);
        migrationBuilder.Sql("""
            UPDATE [Pansions] SET [IsInfectious] = [DaycareInfectiousOnly] WHERE [IsDaycare] = 1;
            """);
        migrationBuilder.DropColumn("ServiceKind", "PansionReserves");
        migrationBuilder.DropColumn("InfectiousPrice", "PansionPets");
        migrationBuilder.DropColumn("TherapeuticPrice", "PansionPets");
        migrationBuilder.DropColumn("InfectiousPrice", "Pansions");
        migrationBuilder.DropColumn("TherapeuticPrice", "Pansions");
        migrationBuilder.DropColumn("DaycareInfectiousOnly", "Pansions");
        migrationBuilder.AlterColumn<bool>("IsDaycare", "Pansions", type: "bit", nullable: false,
            oldClrType: typeof(bool), oldType: "bit", oldNullable: true);
        migrationBuilder.AddCheckConstraint("CK_Pansions_BoardingServices", "Pansions",
            "([IsDaycare] = 1 AND [OffersNormalBoarding] = 0 AND [IsNonInfectiousCare] = 0) OR ([IsDaycare] = 0 AND ([OffersNormalBoarding] = 1 OR [IsInfectious] = 1 OR [IsNonInfectiousCare] = 1))");
    }

    private static void SetCacheTrigger(MigrationBuilder migrationBuilder, bool includePrices)
    {
        string Values(string row) => $"""
            {row}.[Active], CONVERT(varbinary(max), {row}.[AddressValue]), CONVERT(varbinary(max), {row}.[ApprovalValue]),
            {row}.[Approve], {row}.[CityId], CONVERT(varbinary(max), {row}.[CloseHour]), {row}.[CommentCount],
            {row}.[CommissionPercent], {row}.[DailyCommissionPercent], {row}.[DeleteDate], {row}.[Deleted], {row}.[DeletedByUserId],
            CONVERT(varbinary(max), {row}.[Discription]), {row}.[HourlyCommissionPercent], {row}.[IsDaycare], {row}.[IsInfectious],
            {row}.[Location].STSrid, {row}.[Location].STAsBinary(), CONVERT(varbinary(max), {row}.[Name]),
            CONVERT(varbinary(max), {row}.[OpenHour]), {row}.[PansionPrice], {row}.[PictureId], {row}.[ProviderId],
            {row}.[RateAvg], {row}.[RateCount], CONVERT(varbinary(max), {row}.[Regulations]), {row}.[SchoolPrice],
            {row}.[ShowToSite], {row}.[StateId], {row}.[Suggested],
            {row}.[OffersNormalBoarding], {row}.[IsNonInfectiousCare], {row}.[SplitFromPansionId]
            """ + (includePrices ? $", {row}.[DaycareInfectiousOnly], {row}.[InfectiousPrice], {row}.[TherapeuticPrice]" : "");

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
