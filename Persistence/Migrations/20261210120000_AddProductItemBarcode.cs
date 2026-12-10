using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Persistence.Context;

namespace Persistence.Migrations
{
    [DbContext(typeof(DataBaseContext))]
    [Migration("20261210120000_AddProductItemBarcode")]
    public class AddProductItemBarcode : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>("Barcode", "ProductItems", type: "nvarchar(64)", maxLength: 64, nullable: true);
            migrationBuilder.CreateIndex("IX_ProductItems_Barcode", "ProductItems", "Barcode",
                filter: "[Barcode] IS NOT NULL AND [Deleted] = 0");
            SetUpdateDateTrigger(migrationBuilder, includeBarcode: true);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            SetUpdateDateTrigger(migrationBuilder, includeBarcode: false);
            migrationBuilder.DropIndex("IX_ProductItems_Barcode", "ProductItems");
            migrationBuilder.DropColumn("Barcode", "ProductItems");
        }

        private static void SetUpdateDateTrigger(MigrationBuilder migrationBuilder, bool includeBarcode)
        {
            string Values(string row) => $"""
                {row}.[Id], {row}.[Active], {row}.[BasePrice], CONVERT(varbinary(max), {row}.[ConditionDescription]),
                {row}.[ConditionStatus], {row}.[Deleted], {row}.[DiscountEndDate], {row}.[DiscountGroupId], {row}.[DiscountPercent],
                {row}.[ExpiryRange], {row}.[PastilDiscountAmount], {row}.[PastilDiscountPercent], {row}.[Price], {row}.[ProductId],
                {row}.[Quantity], {row}.[StoreId], {row}.[SystemActive], {row}.[VarietyItem2Id], {row}.[VarietyItemId],
                CONVERT(varbinary(max), {row}.[Warranty])
                """ + (includeBarcode ? $", CONVERT(varbinary(128), {row}.[Barcode])" : "");
            var triggerSql = $"""
                CREATE OR ALTER TRIGGER [dbo].[TR_ProductItems_CacheUpdateDate]
                ON [dbo].[ProductItems] AFTER INSERT, UPDATE AS
                BEGIN
                    SET NOCOUNT ON;
                    IF TRIGGER_NESTLEVEL(OBJECT_ID(N'[dbo].[TR_ProductItems_CacheUpdateDate]')) > 1 RETURN;
                    DECLARE @now datetime2(7) = SYSDATETIME();
                    UPDATE target SET [UpdateDate] = CASE WHEN previous.[UpdateDate] >= @now
                        THEN DATEADD(NANOSECOND, 100, previous.[UpdateDate]) ELSE @now END
                    FROM [dbo].[ProductItems] target
                    INNER JOIN inserted changed ON changed.[Id] = target.[Id]
                    LEFT JOIN deleted previous ON previous.[Id] = changed.[Id]
                    WHERE previous.[Id] IS NULL OR EXISTS (SELECT changed.[UpdateDate] EXCEPT SELECT previous.[UpdateDate])
                        OR EXISTS (SELECT {Values("changed")} EXCEPT SELECT {Values("previous")});
                END
                """;
            // A trigger definition needs its own SQL batch, including inside an idempotent migration script.
            migrationBuilder.Sql("EXEC(N'" + triggerSql.Replace("'", "''") + "');");
        }
    }
}
