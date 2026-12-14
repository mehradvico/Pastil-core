using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Persistence.Context;

namespace Persistence.Migrations
{
    [DbContext(typeof(DataBaseContext))]
    [Migration("20261214200000_SeparateBannerPlacements")]
    public class SeparateBannerPlacements : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "BannerRoute",
                table: "Categories",
                type: "nvarchar(160)",
                maxLength: 160,
                nullable: true);

            migrationBuilder.Sql("""
                DECLARE @ParentId bigint = (
                    SELECT TOP (1) [Id] FROM [Categories]
                    WHERE [Label] = N'sliders-and-banner' AND [ParentId] IS NULL AND [Deleted] = 0
                    ORDER BY [Id]
                );
                IF @ParentId IS NULL
                BEGIN
                    INSERT INTO [Categories] ([Name], [Label], [Slug], [Priority], [Active], [Deleted], [SeoNoFollow], [SeoNoIndex])
                    VALUES (N'بنرها و اسلایدرها', N'sliders-and-banner', N'sliders-and-banner', 0, 1, 0, 0, 1);
                    SET @ParentId = CONVERT(bigint, SCOPE_IDENTITY());
                END;

                DECLARE @Placements TABLE (
                    [Code] nvarchar(80) PRIMARY KEY,
                    [Name] nvarchar(160) NOT NULL,
                    [Route] nvarchar(160) NOT NULL,
                    [Order] int NOT NULL,
                    [CopyFrom] nvarchar(80) NULL,
                    [FirstRow] int NULL,
                    [LastRow] int NULL
                );

                INSERT INTO @Placements VALUES
                    (N'mainslider', N'صفحه اصلی · اسلایدر بالای صفحه', N'/', 10, NULL, NULL, NULL),
                    (N'main-category', N'صفحه اصلی · میانبرهای خدمات', N'/', 11, NULL, NULL, NULL),
                    (N'adsbanner1', N'صفحه اصلی · بنر بعد از میانبرهای خدمات', N'/', 12, NULL, NULL, NULL),
                    (N'homepage-secondslider', N'صفحه اصلی · بنر بعد از کلینیک‌ها', N'/', 13, NULL, NULL, NULL),
                    (N'homepage-thirdslider', N'صفحه اصلی · بنر بعد از آرایشگاه‌ها', N'/', 14, NULL, NULL, NULL),
                    (N'homepage-fifthslider', N'صفحه اصلی · بنر بعد از مدارس', N'/', 15, NULL, NULL, NULL),
                    (N'homepage-forthslider', N'صفحه اصلی · بنر بعد از مربی‌ها', N'/', 16, NULL, NULL, NULL),
                    (N'groomer-main-banner', N'آرایشگاه · اسلایدر بالای صفحه', N'/groomer', 20, N'clinic-main-banner', 1, NULL),
                    (N'product-main-banner', N'فروشگاه · اسلایدر بالای صفحه', N'/store', 30, NULL, NULL, NULL),
                    (N'shop-second-banner', N'فروشگاه · بنرهای دوستونه', N'/store', 31, NULL, NULL, NULL),
                    (N'shop-forth-banner', N'فروشگاه · بنر عریض بعد از پت‌شاپ‌ها', N'/store', 32, NULL, NULL, NULL),
                    (N'petshop-main-banner', N'پت‌شاپ‌ها · اسلایدر فهرست', N'/store/petshop', 33, N'product-main-banner', 1, NULL),
                    (N'shop-search-banner', N'فروشگاه · بنر پنجرهٔ جست‌وجو', N'/store/**', 34, NULL, NULL, NULL),
                    (N'clinic-main-banner', N'کلینیک · اسلایدر بالای صفحه', N'/clinic', 40, NULL, NULL, NULL),
                    (N'clinic-first-banner', N'کلینیک · اولین بنر میان صفحه', N'/clinic', 41, NULL, NULL, NULL),
                    (N'clinic-second-banner', N'کلینیک · دومین بنر میان صفحه', N'/clinic', 42, NULL, NULL, NULL),
                    (N'clinic-list-slider', N'کلینیک · اسلایدر صفحهٔ فهرست', N'/clinic/total-[tid]', 43, N'clinic-main-banner', 1, NULL),
                    (N'pansion-main-banner', N'پانسیون · اسلایدر بالای صفحه', N'/pansion', 50, N'clinic-main-banner', 1, NULL),
                    (N'coach-main-banner', N'مربی · اسلایدر بالای صفحه', N'/coach', 60, N'clinic-main-banner', 1, NULL),
                    (N'store-category-slider', N'دسته‌بندی فروشگاه · اسلایدر بالا', N'/store/[catId]', 70, N'product-main-banner', 1, 5),
                    (N'store-category-tiles', N'دسته‌بندی فروشگاه · بنرهای دوستونه', N'/store/[catId]', 71, N'product-main-banner', 1, 2),
                    (N'store-category-wide-banner', N'دسته‌بندی فروشگاه · بنر عریض میان صفحه', N'/store/[catId]', 72, N'product-main-banner', 3, 3),
                    (N'product-search-banner', N'محصولات · اسلایدر فهرست محصولات', N'/store/products', 80, NULL, NULL, NULL),
                    (N'product-inner-Banner', N'محصول · بنر صفحهٔ جزئیات', N'/store/products/[id]', 81, NULL, NULL, NULL),
                    (N'school-main-banner', N'مدرسه · اسلایدر بالای صفحه', N'/school', 90, N'clinic-main-banner', 1, NULL),
                    (N'reserve-main-category', N'رزرو · میانبرهای خدمات', N'/reserve', 100, N'main-category', 1, 8);

                UPDATE category
                    SET [Name] = slot.[Name], [BannerRoute] = slot.[Route]
                FROM [Categories] AS category
                JOIN @Placements AS slot ON LOWER(category.[Label]) = LOWER(slot.[Code])
                WHERE category.[ParentId] = @ParentId AND category.[Deleted] = 0;

                DECLARE @Added TABLE ([Code] nvarchar(80) NOT NULL, [Id] bigint NOT NULL);
                INSERT INTO [Categories] ([ParentId], [Name], [Label], [Slug], [BannerRoute], [Priority], [Active], [Deleted], [SeoNoFollow], [SeoNoIndex])
                OUTPUT inserted.[Label], inserted.[Id] INTO @Added
                SELECT @ParentId, slot.[Name], slot.[Code], LOWER(slot.[Code]), slot.[Route], slot.[Order], 1, 0, 0, 1
                FROM @Placements AS slot
                WHERE NOT EXISTS (
                    SELECT 1 FROM [Categories] AS category
                    WHERE category.[ParentId] = @ParentId AND category.[Deleted] = 0
                        AND LOWER(category.[Label]) = LOWER(slot.[Code])
                );

                -- Seed independent copies only for placements created by this migration.
                WITH [SourceBanners] AS (
                    SELECT banner.*, LOWER(category.[Label]) AS [PlacementCode],
                        ROW_NUMBER() OVER (PARTITION BY LOWER(category.[Label]) ORDER BY banner.[Priority], banner.[Id]) AS [Position]
                    FROM [Banners] AS banner
                    JOIN [Categories] AS category ON category.[Id] = banner.[CategoryId]
                    WHERE category.[ParentId] = @ParentId AND category.[Deleted] = 0
                        AND banner.[Active] = 1 AND banner.[Deleted] = 0 AND banner.[ShowToApp] = 1
                )
                INSERT INTO [Banners] ([CategoryId], [Name], [Label], [Url], [Description], [Summary], [Priority], [PictureId], [Picture2Id], [ClickCount], [Active], [ShowToApp], [ShowToSite], [Deleted])
                SELECT added.[Id], source.[Name], source.[Label], COALESCE(NULLIF(NULLIF(LTRIM(RTRIM(source.[Url])), N''), N'#'), source.[Slug]),
                    source.[Description], source.[Summary], source.[Priority], source.[PictureId], source.[Picture2Id], 0, 1, 1, 0, 0
                FROM @Added AS added
                JOIN @Placements AS slot ON slot.[Code] = added.[Code]
                JOIN [SourceBanners] AS source ON source.[PlacementCode] = LOWER(slot.[CopyFrom])
                    AND source.[Position] >= slot.[FirstRow] AND (slot.[LastRow] IS NULL OR source.[Position] <= slot.[LastRow]);
                """);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Keep placements and banners because administrators can have edited them after rollout.
            migrationBuilder.DropColumn(name: "BannerRoute", table: "Categories");
        }
    }
}
