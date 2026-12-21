using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Persistence.Context;

namespace Persistence.Migrations
{
    [DbContext(typeof(DataBaseContext))]
    [Migration("20261214210000_SeparateMainMenuCards")]
    public class SeparateMainMenuCards : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "MainMenus",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false).Annotation("SqlServer:Identity", "1, 1"),
                    Name = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    Label = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    Summary = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    Description = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    Url = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    PictureId = table.Column<long>(type: "bigint", nullable: true),
                    Priority = table.Column<int>(type: "int", nullable: false),
                    Active = table.Column<bool>(type: "bit", nullable: false),
                    Deleted = table.Column<bool>(type: "bit", nullable: false),
                    UpdateDate = table.Column<System.DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MainMenus", row => row.Id);
                    table.ForeignKey("FK_MainMenus_Pictures_PictureId", row => row.PictureId, "Pictures", "Id", onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(name: "IX_MainMenus_PictureId", table: "MainMenus", column: "PictureId");

            migrationBuilder.Sql("""
                SET IDENTITY_INSERT [dbo].[MainMenus] ON;
                INSERT INTO [dbo].[MainMenus]
                    ([Id], [Name], [Label], [Summary], [Description], [Url], [PictureId], [Priority], [Active], [Deleted], [UpdateDate])
                SELECT banner.[Id], banner.[Name], banner.[Label], banner.[Summary], banner.[Description],
                    COALESCE(NULLIF(NULLIF(LTRIM(RTRIM(banner.[Url])), N''), N'#'), NULLIF(banner.[Slug], N'#')),
                    banner.[PictureId], banner.[Priority], banner.[Active], 0, banner.[UpdateDate]
                FROM [dbo].[Banners] AS banner
                JOIN [dbo].[Categories] AS category ON category.[Id] = banner.[CategoryId]
                JOIN [dbo].[Categories] AS parent ON parent.[Id] = category.[ParentId]
                WHERE category.[Label] = N'main-category' AND category.[Deleted] = 0
                    AND parent.[Label] = N'sliders-and-banner' AND parent.[ParentId] IS NULL AND parent.[Deleted] = 0
                    AND banner.[ShowToApp] = 1 AND banner.[Deleted] = 0;
                SET IDENTITY_INSERT [dbo].[MainMenus] OFF;

                -- The old API still serves these rows until the new API is deployed.
                """);

            migrationBuilder.Sql("""
                DECLARE @GroupId bigint = (
                    SELECT TOP (1) [Id] FROM [dbo].[Permissions]
                    WHERE [ParentId] IS NULL AND [Deleted] = 0 AND [Label] IN (N'ContentManagement', N'ContentManagment')
                    ORDER BY CASE WHEN [Label] = N'ContentManagement' THEN 0 ELSE 1 END, [Id]
                );
                IF @GroupId IS NOT NULL
                BEGIN

                DECLARE @Actions TABLE ([Action] nvarchar(10), [Name] nvarchar(80), [Priority] int);
                INSERT INTO @Actions VALUES
                    (N'Get', N'صفحه اصلی', 0),
                    (N'Post', N'افزودن کارت صفحه اصلی', 1),
                    (N'Put', N'ویرایش کارت صفحه اصلی', 2),
                    (N'Delete', N'حذف کارت صفحه اصلی', 3);

                INSERT INTO [dbo].[Permissions] ([Name], [Label], [Area], [Controller], [Action], [ParentId], [IsMenu], [Deleted], [Priority])
                SELECT action.[Name], N'MainMenu', N'Admin', N'MainMenu', N'Get', @GroupId, 1, 0, action.[Priority]
                FROM @Actions AS action WHERE action.[Action] = N'Get' AND NOT EXISTS (
                    SELECT 1 FROM [dbo].[Permissions] WHERE [Area] = N'Admin' AND [Controller] = N'MainMenu' AND [Action] = N'Get'
                );

                DECLARE @MenuId bigint = (
                    SELECT TOP (1) [Id] FROM [dbo].[Permissions]
                    WHERE [Area] = N'Admin' AND [Controller] = N'MainMenu' AND [Action] = N'Get'
                    ORDER BY [Deleted], [Id]
                );
                UPDATE [dbo].[Permissions] SET [ParentId] = @GroupId, [IsMenu] = 1, [Deleted] = 0 WHERE [Id] = @MenuId;

                INSERT INTO [dbo].[Permissions] ([Name], [Label], [Area], [Controller], [Action], [ParentId], [IsMenu], [Deleted], [Priority])
                SELECT action.[Name], N'MainMenu', N'Admin', N'MainMenu', action.[Action], @MenuId, 0, 0, action.[Priority]
                FROM @Actions AS action WHERE action.[Action] <> N'Get' AND NOT EXISTS (
                    SELECT 1 FROM [dbo].[Permissions] WHERE [Area] = N'Admin' AND [Controller] = N'MainMenu' AND [Action] = action.[Action]
                );
                UPDATE [dbo].[Permissions] SET [Deleted] = 0 WHERE [ParentId] = @MenuId AND [Controller] = N'MainMenu';

                INSERT INTO [dbo].[PermissionRole] ([PermissionsId], [RolesId])
                SELECT DISTINCT target.[Id], grantRow.[RolesId]
                FROM [dbo].[Permissions] AS source
                JOIN [dbo].[PermissionRole] AS grantRow ON grantRow.[PermissionsId] = source.[Id]
                JOIN [dbo].[Permissions] AS target ON target.[Area] = N'Admin' AND target.[Controller] = N'MainMenu'
                    AND target.[Action] = source.[Action] AND target.[Deleted] = 0
                WHERE source.[Area] = N'Admin' AND source.[Controller] = N'Banner' AND source.[Deleted] = 0
                    AND NOT EXISTS (SELECT 1 FROM [dbo].[PermissionRole] AS existing
                        WHERE existing.[PermissionsId] = target.[Id] AND existing.[RolesId] = grantRow.[RolesId]);
                END;
                """);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DECLARE @CategoryId bigint = (
                    SELECT TOP (1) category.[Id] FROM [dbo].[Categories] AS category
                    JOIN [dbo].[Categories] AS parent ON parent.[Id] = category.[ParentId]
                    WHERE category.[Label] = N'main-category' AND parent.[Label] = N'sliders-and-banner'
                        AND parent.[ParentId] IS NULL AND parent.[Deleted] = 0 AND category.[Deleted] = 0
                    ORDER BY category.[Id]
                );
                IF @CategoryId IS NULL AND EXISTS (SELECT 1 FROM [dbo].[MainMenus] WHERE [Deleted] = 0)
                    THROW 51000, 'The homepage banner category is required to restore the homepage cards.', 1;

                UPDATE banner SET [Deleted] = 1
                FROM [dbo].[Banners] AS banner
                JOIN [dbo].[Categories] AS category ON category.[Id] = banner.[CategoryId]
                JOIN [dbo].[Categories] AS parent ON parent.[Id] = category.[ParentId]
                WHERE category.[Label] = N'main-category' AND category.[Deleted] = 0
                    AND parent.[Label] = N'sliders-and-banner' AND parent.[ParentId] IS NULL AND parent.[Deleted] = 0
                    AND banner.[ShowToApp] = 1 AND banner.[Deleted] = 0;

                INSERT INTO [dbo].[Banners]
                    ([CategoryId], [Name], [Label], [Url], [Summary], [Description], [PictureId], [Priority], [Active], [Deleted], [ShowToApp], [ShowToSite], [ClickCount])
                SELECT @CategoryId, card.[Name], card.[Label], card.[Url], card.[Summary], card.[Description],
                    card.[PictureId], card.[Priority], card.[Active], 0, 1, 0, 0
                FROM [dbo].[MainMenus] AS card
                WHERE card.[Deleted] = 0;

                UPDATE [dbo].[Permissions] SET [IsMenu] = 0, [Deleted] = 1
                WHERE [Area] = N'Admin' AND [Controller] = N'MainMenu';
                """);
            migrationBuilder.DropTable(name: "MainMenus");
        }
    }
}
