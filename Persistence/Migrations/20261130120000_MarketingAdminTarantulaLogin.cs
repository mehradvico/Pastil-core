using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Persistence.Context;

namespace Persistence.Migrations
{
    [DbContext(typeof(DataBaseContext))]
    [Migration("20261130120000_MarketingAdminTarantulaLogin")]
    public class MarketingAdminTarantulaLogin : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DECLARE @RoleId bigint = (
                    SELECT Id FROM dbo.Roles WITH (UPDLOCK, HOLDLOCK) WHERE Label = N'MarketingAdmin'
                );
                IF @RoleId IS NULL
                BEGIN
                    -- Reserve built-in role IDs 1..5 even in a database without the initial panel data.
                    DECLARE @LastRoleId bigint = IDENT_CURRENT('dbo.Roles');
                    SET @RoleId = CASE WHEN @LastRoleId < 5 THEN 6 ELSE @LastRoleId + 1 END;
                    SET IDENTITY_INSERT dbo.Roles ON;
                    INSERT dbo.Roles (Id, Name, Label, Slug)
                    VALUES (@RoleId, N'ادمین مارکتینگ', N'MarketingAdmin', N'marketingadmin');
                    SET IDENTITY_INSERT dbo.Roles OFF;
                END;
                IF @RoleId <= 5
                    THROW 51000, 'MarketingAdmin conflicts with a built-in Pastil role.', 1;
                IF EXISTS (
                    SELECT 1 FROM dbo.PermissionRole pr
                    JOIN dbo.Permissions p ON p.Id = pr.PermissionsId
                    WHERE pr.RolesId = @RoleId AND p.Area = N'Admin' AND p.Deleted = 0
                )
                    THROW 51002, 'The existing MarketingAdmin role already grants Pastil panel access.', 1;

                DECLARE @PermissionId bigint = (
                    SELECT Id FROM dbo.Permissions WITH (UPDLOCK, HOLDLOCK)
                    WHERE Area = N'Tarantula' AND Controller = N'Console' AND [Action] = N'Login' AND Deleted = 0
                );
                IF @PermissionId IS NULL
                BEGIN
                    -- The admin permission synchronizer owns IDs 1..14.
                    DECLARE @LastPermissionId bigint = IDENT_CURRENT('dbo.Permissions');
                    SET @PermissionId = CASE WHEN @LastPermissionId < 14 THEN 15 ELSE @LastPermissionId + 1 END;
                    SET IDENTITY_INSERT dbo.Permissions ON;
                    INSERT dbo.Permissions (Id, Name, Label, Area, Controller, [Action], IsMenu, Priority, ParentId, Deleted)
                    VALUES (@PermissionId, N'ورود مستقیم به تارانتولا', N'TarantulaDirectLogin',
                            N'Tarantula', N'Console', N'Login', 0, 15, NULL, 0);
                    SET IDENTITY_INSERT dbo.Permissions OFF;
                END;
                IF NOT EXISTS (SELECT 1 FROM dbo.PermissionRole WHERE RolesId = @RoleId AND PermissionsId = @PermissionId)
                    INSERT dbo.PermissionRole (RolesId, PermissionsId) VALUES (@RoleId, @PermissionId);

                -- Apply the assignment once, only to the identified existing account.
                DECLARE @UserId bigint = (
                    SELECT Id FROM dbo.Users WITH (UPDLOCK, HOLDLOCK)
                    WHERE Mobile = N'09376151118' AND Deleted = 0
                );
                IF @UserId IS NOT NULL
                BEGIN
                    IF NOT EXISTS (SELECT 1 FROM dbo.Users WHERE Id = @UserId AND FirstName = N'صادق' AND LastName = N'جلیلی')
                        THROW 51001, 'The account does not match the intended marketing admin.', 1;
                    UPDATE dbo.Users SET RoleId = @RoleId WHERE Id = @UserId AND RoleId <> @RoleId;
                END;
                """);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Previous user roles are not recorded. Preserve assignments and subsequent admin edits.
        }
    }
}
