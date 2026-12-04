using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Persistence.Context;

namespace Persistence.Migrations;

[DbContext(typeof(DataBaseContext))]
[Migration("20261202130000_SeedPetShopStockRequestPush")]
public class SeedPetShopStockRequestPush : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            DECLARE @label nvarchar(100) = N'PushPetShopStockRequest',
                    @title nvarchar(100) = N'درخواست موجودی محصول';

            IF NOT EXISTS (SELECT 1 FROM dbo.PushTypes WHERE Label = @label)
                INSERT dbo.PushTypes (Name, Label) VALUES (@title, @label);

            INSERT dbo.PushPatterns (PushTypeId, Title, Body, Url, Tag, IsActive)
                SELECT t.Id, @title,
                       N'یک کاربر «{1}» را درخواست کرده است. اگر این محصول را در انبار دارید، لطفاً آن را در پاستیل موجود کنید.',
                       N'/sellerProfile/allProduct/insert{0}', N'pet-shop-stock-request-{0}', 1
                FROM dbo.PushTypes t WHERE t.Label = @label
                    AND NOT EXISTS (SELECT 1 FROM dbo.PushPatterns p WHERE p.PushTypeId = t.Id);

            INSERT dbo.PushSettings (PushPatternId, IsEnabled)
                SELECT p.Id, 1 FROM dbo.PushPatterns p JOIN dbo.PushTypes t ON t.Id = p.PushTypeId
                WHERE t.Label = @label AND NOT EXISTS (SELECT 1 FROM dbo.PushSettings s WHERE s.PushPatternId = p.Id);
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // Queued notifications and inbox history still reference this pattern.
    }
}
