using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Persistence.Context;

#nullable disable

namespace Persistence.Migrations
{
    [DbContext(typeof(DataBaseContext))]
    [Migration("20261129080000_RemoveStoreProductImageRestriction")]
    public class RemoveStoreProductImageRestriction : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"DROP TRIGGER IF EXISTS dbo.TR_ProductItems_RequireStoreImage;
DROP TRIGGER IF EXISTS dbo.TR_ProductImageSuggestions_RefreshAvailability;
DROP TRIGGER IF EXISTS dbo.TR_MissingProducts_RefreshAvailability;
DROP TRIGGER IF EXISTS dbo.TR_Products_RefreshStoreImageAvailability;
DECLARE @ids nvarchar(max) = (
    SELECT STRING_AGG(CONVERT(nvarchar(max), ProductId), N',')
    FROM (SELECT DISTINCT ProductId FROM dbo.ProductItems WHERE Deleted = 0) products);
IF @ids IS NOT NULL
    EXEC dbo.UpdateProductPrice @FilterType = N'Product', @FilterIds = @ids;");
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Deliberately do not reinstate the restriction that disabled existing sellers.
        }
    }
}
