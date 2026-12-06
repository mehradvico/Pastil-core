using Application.Common.Configuration;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using System.Data;
using System.Security.Cryptography;
using System.Text.Json;

DotEnvLoader.Load();
var value = Environment.GetEnvironmentVariable("PASTIL_API_CONNECTION");
if (string.IsNullOrWhiteSpace(value)) throw new InvalidOperationException("PASTIL_API_CONNECTION is not configured.");
var builder = new SqlConnectionStringBuilder(value) { ConnectTimeout = 15 };
await using var connection = new SqlConnection(builder.ConnectionString);
try { await connection.OpenAsync(); }
catch (SqlException e)
{
    Console.Error.WriteLine($"Database connection failed. SQL error {e.Number} (credentials suppressed).");
    return 1;
}
Console.WriteLine(JsonSerializer.Serialize(new { server = builder.DataSource, database = builder.InitialCatalog, mode = args.FirstOrDefault() ?? "inspect" }));
var mode = args.FirstOrDefault() ?? "inspect";
if (mode == "schema-check") return await CheckSchema();
if (mode is "prepare" or "apply")
{
    try { await Rollout(mode == "apply"); }
    catch (SqlException e) { Console.Error.WriteLine($"Rollout rolled back. SQL error {e.Number}; inspect the scoped backup and retry after resolving the database error."); return 1; }
    catch (InvalidOperationException e) { Console.Error.WriteLine(e.Message); return 1; }
}
else if (mode != "inspect") throw new ArgumentException("Supported modes: inspect, prepare, apply, schema-check.");
await Query("migration", "SELECT MigrationId FROM dbo.__EFMigrationsHistory ORDER BY MigrationId DESC OFFSET 0 ROWS FETCH NEXT 8 ROWS ONLY");
await Query("clubTables", "SELECT name FROM sys.tables WHERE name LIKE 'Club%' ORDER BY name");
await Query("rules", "SELECT Id,Name,EventType,PointAmount,DailyLimit,MonthlyLimit,LifetimeLimit,Active FROM dbo.ClubPointRules ORDER BY Id");
await Query("templates", "SELECT Id,Name,Title,RewardType,PointCost,BenefitValue,ExpirationType,IsAutomationAllowed,Active FROM dbo.ClubRewardTemplates WHERE Active=1 OR Id IN(1,2,3,4,5,10002,10003,10004,10005,10006,10007,10008,10009,20010) ORDER BY Id");
await Query("balances", "SELECT COUNT_BIG(*) Accounts,COALESCE(SUM(AvailablePoint),0) AvailablePoints,COALESCE(SUM(DebtPoint),0) DebtPoints FROM dbo.ClubPointAccounts");
await Query("permissions", "SELECT Id,Name,Area,Controller,Action,ParentId FROM dbo.Permissions WHERE Controller LIKE 'PastilClub%' OR Name LIKE N'%کلاب%' ORDER BY Id");
if (await Scalar("SELECT COUNT(*) FROM sys.tables WHERE name='ClubLoyaltySettings'") > 0)
{
    await Query("settings", "SELECT * FROM dbo.ClubLoyaltySettings");
    await Query("snapshots", "SELECT SourceType,SettingsVersion,COUNT_BIG(*) Rows,COUNT(CompletedAtUtc) Completed FROM dbo.ClubOrderPointSnapshots GROUP BY SourceType,SettingsVersion ORDER BY SourceType,SettingsVersion");
}
return 0;

async Task<int> CheckSchema()
{
    var actual = (await Rows("SELECT SCHEMA_NAME(o.schema_id) SchemaName,o.name ObjectName,c.name ColumnName FROM sys.objects o JOIN sys.columns c ON c.object_id=o.object_id WHERE o.type IN('U','V')"))
        .Select(r => $"{r["SchemaName"]}.{r["ObjectName"]}.{r["ColumnName"]}").ToHashSet(StringComparer.OrdinalIgnoreCase);
    var options = new DbContextOptionsBuilder<Persistence.Context.DataBaseContext>()
        .UseSqlServer(builder.ConnectionString,
            sql => sql.UseNetTopologySuite().UseParameterizedCollectionMode(ParameterTranslationMode.Parameter)).Options;
    using var context = new Persistence.Context.DataBaseContext(options);
    var expected = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    foreach (var entity in context.Model.GetEntityTypes())
    {
        var store = StoreObjectIdentifier.Create(entity, entity.GetViewName() != null ? StoreObjectType.View : StoreObjectType.Table);
        if (store == null) continue;
        foreach (var property in entity.GetProperties())
        {
            var column = property.GetColumnName(store.Value);
            if (column != null) expected.Add($"{store.Value.Schema ?? "dbo"}.{store.Value.Name}.{column}");
        }
    }
    var missing = expected.Where(column => !actual.Contains(column)).OrderBy(column => column).ToArray();
    Console.WriteLine(JsonSerializer.Serialize(new { checkedColumns = expected.Count, missingColumns = missing, isCompatible = missing.Length == 0 }));
    return missing.Length == 0 ? 0 : 2;
}

async Task Rollout(bool activate)
{
    const string migrationId = "20261118180000_ClubLoyaltyPolicy";
    var operations = new Persistence.Migrations.ClubLoyaltyPolicy().UpOperations.Cast<SqlOperation>().Select(o => o.Sql).ToArray();
    var backupDir = Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "..", "backups", "club-loyalty", DateTime.UtcNow.ToString("yyyyMMdd-HHmmss") + "-" + mode));
    Directory.CreateDirectory(backupDir);
    await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(IsolationLevel.Serializable);
    await Execute("SET XACT_ABORT ON; SET LOCK_TIMEOUT 15000; DECLARE @r int; EXEC @r=sp_getapplock @Resource=N'PastilClubLoyaltyRollout',@LockMode=N'Exclusive',@LockOwner=N'Transaction',@LockTimeout=15000; IF @r<0 THROW 51000,'Club rollout lock unavailable',1;", transaction);
    if (await Scalar($"SELECT COUNT(*) FROM dbo.__EFMigrationsHistory WHERE MigrationId=N'{migrationId}'", transaction) > 0)
    {
        Console.WriteLine("Club migration is already recorded; no catalog/settings were overwritten.");
        await transaction.CommitAsync();
        return;
    }
    var protectedTables = new[] { "ClubPointAccounts", "ClubPointTransactions", "ClubRewardRedemptions", "ClubCoupons", "ClubFreeDeliveryBenefits", "ClubPromotionalWalletCredits", "ClubPromotionalCreditUsages", "ClubRewardCostTransactions" };
    var fingerprints = new Dictionary<string, string>();
    foreach (var table in protectedTables) fingerprints[table] = await Fingerprint(table, transaction);
    var before = new Dictionary<string, object?>
    {
        ["targetMigration"] = migrationId, ["mode"] = mode, ["database"] = builder.InitialCatalog,
        ["capturedAtUtc"] = DateTime.UtcNow, ["planSha256"] = Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(string.Join("\n", operations)))),
        ["financialFingerprints"] = fingerprints
    };
    foreach (var table in new[] { "ClubPointRules", "ClubRewardTemplates", "ClubRewardTargets", "ClubRewardOffers" })
        before[table] = await Rows($"SELECT * FROM dbo.[{table}] ORDER BY Id", transaction);
    before["Permissions"] = await Rows("SELECT * FROM dbo.Permissions WHERE Controller LIKE 'PastilClub%' OR Label='PastilClubManagement' ORDER BY Id", transaction);
    before["PermissionRole"] = await Rows("SELECT r.* FROM dbo.PermissionRole r JOIN dbo.Permissions p ON p.Id=r.PermissionsId WHERE p.Controller LIKE 'PastilClub%' ORDER BY r.PermissionsId,r.RolesId", transaction);
    var backupPath = Path.Combine(backupDir, "before.json");
    await File.WriteAllTextAsync(backupPath, JsonSerializer.Serialize(before, new JsonSerializerOptions { WriteIndented = true }));
    Console.WriteLine($"Scoped before-image saved: {backupPath}");
    await Execute(operations[0], transaction);
    if (activate)
    {
        foreach (var sql in operations.Skip(1)) await Execute(sql, transaction);
        await Execute($"INSERT dbo.__EFMigrationsHistory(MigrationId,ProductVersion) VALUES(N'{migrationId}',N'9.0.0');", transaction);
    }
    foreach (var type in new[] { typeof(Entities.Entities.PastilClubField.ClubLoyaltySettings), typeof(Entities.Entities.PastilClubField.ClubOrderPointSnapshot) })
    {
        var table = type.Name == "ClubOrderPointSnapshot" ? "ClubOrderPointSnapshots" : type.Name;
        var columns = (await Rows($"SELECT name FROM sys.columns WHERE object_id=OBJECT_ID(N'dbo.{table}')", transaction)).Select(r => Convert.ToString(r["name"])).ToHashSet();
        if (type.GetProperties().Any(p => !columns.Contains(p.Name))) throw new InvalidOperationException("Loyalty schema verification failed; transaction will roll back.");
    }
    if (await Scalar("SELECT COUNT(*) FROM dbo.ClubLoyaltySettings WHERE Id=1 AND BronzeRateBps=150 AND SilverRateBps=200 AND GoldRateBps=300 AND PointValue=150", transaction) != 1)
        throw new InvalidOperationException("Initial loyalty settings verification failed; transaction will roll back.");
    if (activate)
    {
        if (await Scalar("SELECT COUNT(*) FROM dbo.ClubRewardTemplates WHERE Active=1 AND IsAutomationAllowed=1 AND ((Name=N'club-public-wallet-credit-50k' AND PointCost=350) OR (Name=N'club-global-wallet-credit-100000' AND PointCost=700) OR (Name=N'club-public-wallet-credit-150k' AND PointCost=1000) OR (Name=N'club-public-wallet-credit-320k' AND PointCost=2000) OR (Name=N'club-public-free-delivery' AND PointCost=300))", transaction) != 5)
            throw new InvalidOperationException("Permanent catalog verification failed; transaction will roll back.");
        if (await Scalar("SELECT COUNT(*) FROM dbo.ClubRewardTemplates WHERE Name IN(N'PetProfileGift',N'PetProfileGiftUserReferral',N'PetProfileGiftPartnerReferral') AND (PointCost<>0 OR IsAutomationAllowed=1 OR IsManualAllowed=1 OR ExpirationType<>6)", transaction) != 0)
            throw new InvalidOperationException("Welcome gift verification failed; transaction will roll back.");
    }
    foreach (var table in protectedTables)
        if (fingerprints[table] != await Fingerprint(table, transaction)) throw new InvalidOperationException($"Protected financial data changed in {table}; transaction will roll back.");
    await transaction.CommitAsync();
    var receipt = new { migrationId, status = activate ? "Applied" : "SchemaPreparedAwaitingApiDeployment", database = builder.InitialCatalog, completedAtUtc = DateTime.UtcNow, financialDataUnchanged = true, backupPath };
    await File.WriteAllTextAsync(Path.Combine(backupDir, "receipt.json"), JsonSerializer.Serialize(receipt, new JsonSerializerOptions { WriteIndented = true }));
    Console.WriteLine(JsonSerializer.Serialize(receipt));
}

async Task<string> Fingerprint(string table, SqlTransaction transaction) =>
    Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(await Rows($"SELECT * FROM dbo.[{table}] ORDER BY Id", transaction))));

async Task<long> Scalar(string sql, SqlTransaction? transaction = null)
{
    await using var command = connection.CreateCommand(); command.Transaction = transaction;
    command.CommandText = sql; command.CommandTimeout = 120;
    return Convert.ToInt64(await command.ExecuteScalarAsync());
}

async Task Execute(string sql, SqlTransaction transaction)
{
    await using var command = connection.CreateCommand(); command.Transaction = transaction;
    command.CommandText = sql; command.CommandTimeout = 120; await command.ExecuteNonQueryAsync();
}

async Task<List<Dictionary<string, object?>>> Rows(string sql, SqlTransaction? transaction = null)
{
    await using var command = connection.CreateCommand(); command.Transaction = transaction;
    command.CommandText = sql; command.CommandTimeout = 120;
    await using var reader = await command.ExecuteReaderAsync();
    var rows = new List<Dictionary<string, object?>>();
    while (await reader.ReadAsync())
    {
        var row = new Dictionary<string, object?>();
        for (var i = 0; i < reader.FieldCount; i++) row[reader.GetName(i)] = reader.IsDBNull(i) ? null : reader.GetValue(i);
        rows.Add(row);
    }
    return rows;
}

async Task Query(string name, string sql)
{
    await using var command = connection.CreateCommand();
    command.CommandText = sql;
    command.CommandTimeout = 60;
    await using var reader = await command.ExecuteReaderAsync();
    var rows = new List<Dictionary<string, object?>>();
    while (await reader.ReadAsync())
    {
        var row = new Dictionary<string, object?>();
        for (var i = 0; i < reader.FieldCount; i++) row[reader.GetName(i)] = reader.IsDBNull(i) ? null : reader.GetValue(i);
        rows.Add(row);
    }
    Console.WriteLine(JsonSerializer.Serialize(new { section = name, rows }, new JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
}
