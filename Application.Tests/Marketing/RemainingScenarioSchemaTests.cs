using Application.Tests.Coach;
using Microsoft.EntityFrameworkCore;
using System.Text.RegularExpressions;
using Xunit;

namespace Application.Tests.Marketing;

public class RemainingScenarioSchemaTests : IClassFixture<CoachLocalDbFixture>
{
    private readonly CoachLocalDbFixture _db;
    public RemainingScenarioSchemaTests(CoachLocalDbFixture db) => _db = db;

    [Fact]
    public async Task SchemaScript_IsRepeatable_AndSnapshotMatchesTheModel()
    {
        Assert.True(_db.Available, "LocalDB is required.");
        using var db = _db.NewContext();
        Assert.False(db.Database.HasPendingModelChanges());
        await db.Database.OpenConnectionAsync();
        Assert.StartsWith("CoachTests_", db.Database.GetDbConnection().Database);
        await using var command = db.Database.GetDbConnection().CreateCommand();
        // Only the dedicated disposable test database is changed. Existing domain tables stay intact.
        command.CommandText = "DROP TABLE [CoachTrainingSessions], [NotificationCampaigns], [OrderDeliveryResolutions], [PansionStayEvents]";
        await command.ExecuteNonQueryAsync();
        // EnsureCreated does not create history. Model the already-migrated deployment baseline.
        command.CommandText = "CREATE TABLE [__EFMigrationsHistory] ([MigrationId] nvarchar(150) NOT NULL PRIMARY KEY, [ProductVersion] nvarchar(32) NOT NULL); INSERT INTO [__EFMigrationsHistory] VALUES ('20261118180000_ClubLoyaltyPolicy', '9.0.5')";
        await command.ExecuteNonQueryAsync();
        var path = System.IO.Path.GetFullPath(System.IO.Path.Combine(AppContext.BaseDirectory, "../../../../scripts/NotificationWorkflows.sql"));
        var sql = await System.IO.File.ReadAllTextAsync(path);
        var batches = Regex.Split(sql, @"^\s*GO\s*$", RegexOptions.Multiline | RegexOptions.IgnoreCase).Where(b => !string.IsNullOrWhiteSpace(b)).ToList();
        for (var pass = 0; pass < 2; pass++)
            foreach (var batch in batches) { command.CommandText = batch; await command.ExecuteNonQueryAsync(); }
        command.CommandText = "SELECT COUNT(*) FROM sys.tables WHERE name IN ('CoachTrainingSessions','NotificationCampaigns','OrderDeliveryResolutions','PansionStayEvents')";
        Assert.Equal(4, Convert.ToInt32(await command.ExecuteScalarAsync()));
        command.CommandText = "SELECT COUNT(*) FROM sys.check_constraints WHERE name LIKE 'CK_NotificationCampaigns_%' AND is_disabled=0";
        Assert.Equal(3, Convert.ToInt32(await command.ExecuteScalarAsync()));
    }
}
