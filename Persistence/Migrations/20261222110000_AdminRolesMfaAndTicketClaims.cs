using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Persistence.Context;

namespace Persistence.Migrations;

[DbContext(typeof(DataBaseContext))]
[Migration("20261222110000_AdminRolesMfaAndTicketClaims")]
public sealed class AdminRolesMfaAndTicketClaims : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>("AdminMfaVerified", "UserTokens", nullable: false, defaultValue: false);
        migrationBuilder.AddColumn<bool>("IsAdminLoginCode", "OtpVerifies", nullable: false, defaultValue: false);
        migrationBuilder.AddColumn<long>("FirstClaimedById", "Tickets", nullable: true);
        migrationBuilder.AddColumn<string>("FirstClaimedByName", "Tickets", nullable: true);

        migrationBuilder.Sql("""
            IF EXISTS (SELECT 1 FROM dbo.Roles WHERE Id = 900001 OR Label = N'PrimaryAdmin')
                THROW 51000, 'The reserved primary admin role already exists.', 1;
            IF NOT EXISTS (SELECT 1 FROM dbo.Roles WHERE Id = 2)
            BEGIN
                SET IDENTITY_INSERT dbo.Roles ON;
                INSERT INTO dbo.Roles (Id, [Name], Label, Slug)
                VALUES (2, N'ادمین عادی', N'Admin', N'admin');
                SET IDENTITY_INSERT dbo.Roles OFF;
            END

            UPDATE dbo.Roles SET [Name] = N'ادمین عادی' WHERE Id = 2;
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            UPDATE dbo.Users SET RoleId = 2 WHERE RoleId = 900001;
            DELETE FROM dbo.PermissionRole WHERE RolesId = 900001;
            DELETE FROM dbo.Roles WHERE Id = 900001;
            UPDATE dbo.Roles SET [Name] = N'ادمین' WHERE Id = 2 AND [Name] = N'ادمین عادی';
            """);

        migrationBuilder.DropColumn("AdminMfaVerified", "UserTokens");
        migrationBuilder.DropColumn("IsAdminLoginCode", "OtpVerifies");
        migrationBuilder.DropColumn("FirstClaimedById", "Tickets");
        migrationBuilder.DropColumn("FirstClaimedByName", "Tickets");
    }
}
