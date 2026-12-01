using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Persistence.Context;

namespace Persistence.Migrations
{
    [DbContext(typeof(DataBaseContext))]
    [Migration("20261201120000_RegistrationReferralSources")]
    public class RegistrationReferralSources : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>("RegistrationReferralOtherText", "Users", "nvarchar(200)", maxLength: 200, nullable: true);
            AddVenueReference(migrationBuilder, "ReferredByGroomerId", "Groomers");
            AddVenueReference(migrationBuilder, "ReferredByCoachId", "Coaches");
            BackfillCodes(migrationBuilder, "Clinics", "1");
            BackfillCodes(migrationBuilder, "Stores", "2");
            BackfillCodes(migrationBuilder, "Groomers", "3");
            BackfillCodes(migrationBuilder, "Coaches", "4");
            UpdateUsersView(migrationBuilder, includeNewVenues: true);
            migrationBuilder.Sql("""
                IF SCHEMA_ID(N'tarantula') IS NOT NULL
                    EXEC(N'CREATE OR ALTER VIEW [tarantula].[RegistrationOtherResponses] AS
                        SELECT u.Id AS ResponseId, u.RegistrationReferralOtherText AS ResponseText
                        FROM dbo.Users AS u
                        WHERE u.Deleted = 0 AND u.RegistrationReferralSource = 5
                          AND NULLIF(u.RegistrationReferralOtherText, N'''') IS NOT NULL;');
                """);
        }

        private static void AddVenueReference(MigrationBuilder migrationBuilder, string column, string table)
        {
            migrationBuilder.AddColumn<long>(column, "Users", "bigint", nullable: true);
            migrationBuilder.CreateIndex($"IX_Users_{column}", "Users", column);
            migrationBuilder.AddForeignKey($"FK_Users_{table}_{column}", "Users", column, table,
                principalColumn: "Id", onDelete: ReferentialAction.Restrict);
        }

        private static void BackfillCodes(MigrationBuilder migrationBuilder, string table, string prefix)
        {
            migrationBuilder.Sql($"""
                DECLARE @id bigint, @code nvarchar(10);
                DECLARE missing_codes CURSOR LOCAL FAST_FORWARD FOR
                    SELECT Id FROM dbo.[{table}] WITH (UPDLOCK, HOLDLOCK) WHERE NULLIF(ReferralCode, N'') IS NULL;
                OPEN missing_codes;
                FETCH NEXT FROM missing_codes INTO @id;
                WHILE @@FETCH_STATUS = 0
                BEGIN
                    WHILE 1 = 1
                    BEGIN
                        SET @code = '{prefix}' + RIGHT('000000000' +
                            CONVERT(varchar(9), CONVERT(bigint, CRYPT_GEN_RANDOM(4)) % 1000000000), 9);
                        IF NOT EXISTS (SELECT 1 FROM dbo.Clinics WHERE ReferralCode = @code)
                           AND NOT EXISTS (SELECT 1 FROM dbo.Stores WHERE ReferralCode = @code)
                           AND NOT EXISTS (SELECT 1 FROM dbo.Groomers WHERE ReferralCode = @code)
                           AND NOT EXISTS (SELECT 1 FROM dbo.Coaches WHERE ReferralCode = @code)
                            BREAK;
                    END;
                    UPDATE dbo.[{table}] SET ReferralCode = @code WHERE Id = @id;
                    FETCH NEXT FROM missing_codes INTO @id;
                END;
                CLOSE missing_codes;
                DEALLOCATE missing_codes;
                """);
        }

        private static void UpdateUsersView(MigrationBuilder migrationBuilder, bool includeNewVenues)
        {
            var newReferences = includeNewVenues ? "AND u.ReferredByGroomerId IS NULL AND u.ReferredByCoachId IS NULL" : "";
            migrationBuilder.Sql($"""
                IF OBJECT_ID(N'tarantula.Users', N'V') IS NOT NULL
                    EXEC(N'ALTER VIEW [tarantula].[Users] AS
                        SELECT u.Id AS UserId, LTRIM(RTRIM(CONCAT(u.FirstName, N'' '', u.LastName))) AS DisplayName,
                               u.CreateDate AS CreatedAt, u.RoleId, u.IsProvider, u.Locked, u.Deleted, u.IsFemale,
                               CAST(u.RegistrationReferralSource AS int) AS RegistrationSource,
                               CAST(CASE WHEN u.ReferredByUserId IS NULL AND u.ReferredByClinicId IS NULL
                                              AND u.ReferredByStoreId IS NULL {newReferences}
                                         THEN 0 ELSE 1 END AS bit) AS WasReferred, u.CurrentScore
                        FROM dbo.Users AS u;');
                """);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP VIEW IF EXISTS [tarantula].[RegistrationOtherResponses];");
            UpdateUsersView(migrationBuilder, includeNewVenues: false);
            migrationBuilder.DropForeignKey("FK_Users_Groomers_ReferredByGroomerId", "Users");
            migrationBuilder.DropForeignKey("FK_Users_Coaches_ReferredByCoachId", "Users");
            migrationBuilder.DropIndex("IX_Users_ReferredByGroomerId", "Users");
            migrationBuilder.DropIndex("IX_Users_ReferredByCoachId", "Users");
            migrationBuilder.DropColumn("ReferredByGroomerId", "Users");
            migrationBuilder.DropColumn("ReferredByCoachId", "Users");
            migrationBuilder.DropColumn("RegistrationReferralOtherText", "Users");
        }
    }
}
