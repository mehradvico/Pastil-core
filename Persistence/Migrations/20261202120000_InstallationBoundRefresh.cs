using System;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Persistence.Context;

namespace Persistence.Migrations;

[DbContext(typeof(DataBaseContext))]
[Migration("20261202120000_InstallationBoundRefresh")]
public class InstallationBoundRefresh : Migration
{
    protected override void Up(MigrationBuilder db)
    {
        db.AddColumn<Guid>("SessionId", "UserTokens", nullable: true);
        db.AddColumn<string>("InstallationKeyHash", "UserTokens", maxLength: 64, nullable: true);
        db.AddColumn<Guid>("RefreshOperationId", "UserTokens", nullable: true);
        db.AddColumn<string>("RefreshInputHash", "UserTokens", maxLength: 64, nullable: true);
        db.AddColumn<DateTime>("RecoverUntilUtc", "UserTokens", nullable: true);
        db.AddColumn<string>("EncryptedReplacement", "UserTokens", nullable: true);
        db.CreateIndex("IX_UserTokens_InstallationKeyHash_RefreshOperationId", "UserTokens",
            new[] { "InstallationKeyHash", "RefreshOperationId" }, unique: true, filter: "[RefreshOperationId] IS NOT NULL");
        db.CreateIndex("IX_UserTokens_SessionId", "UserTokens", "SessionId", filter: "[SessionId] IS NOT NULL");
        db.CreateIndex("IX_UserTokens_RotatedFromTokenId", "UserTokens", "RotatedFromTokenId");
        db.CreateIndex("IX_UserTokens_RecoverUntilUtc", "UserTokens", "RecoverUntilUtc", filter: "[EncryptedReplacement] IS NOT NULL");
        db.CreateTable("UsedInstallationProofs", columns: t => new
        {
            Id = t.Column<Guid>(nullable: false),
            ExpiresUtc = t.Column<DateTime>(nullable: false)
        }, constraints: t => t.PrimaryKey("PK_UsedInstallationProofs", x => x.Id));
        db.CreateIndex("IX_UsedInstallationProofs_ExpiresUtc", "UsedInstallationProofs", "ExpiresUtc");
    }

    protected override void Down(MigrationBuilder db)
    {
        db.DropTable("UsedInstallationProofs");
        foreach (var index in new[] { "InstallationKeyHash_RefreshOperationId", "SessionId", "RotatedFromTokenId", "RecoverUntilUtc" })
            db.DropIndex("IX_UserTokens_" + index, "UserTokens");
        foreach (var column in new[] { "SessionId", "InstallationKeyHash", "RefreshOperationId", "RefreshInputHash", "RecoverUntilUtc", "EncryptedReplacement" })
            db.DropColumn(column, "UserTokens");
    }
}
