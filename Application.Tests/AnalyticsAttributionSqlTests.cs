using Application.Common.Analytics;
using Entities.Entities;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Persistence.Context;
using System.Text.RegularExpressions;
using Xunit;

public sealed class AttributionSqlFactAttribute : FactAttribute
{
    public AttributionSqlFactAttribute()
    {
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("TARANTULA_ATTRIBUTION_SQL_FILE")))
            Skip = "Opt-in local SQL fixture: set TARANTULA_ATTRIBUTION_SQL_FILE to the readonly view script.";
    }
}

public class AnalyticsAttributionSqlTests
{
    [AttributionSqlFact]
    public async Task Only_first_applied_paid_owned_and_uncancelled_targets_are_counted()
    {
        var database = "TarantulaAttributionTests_" + Guid.NewGuid().ToString("N");
        var masterString = @"Server=(localdb)\MSSQLLocalDB;Database=master;Trusted_Connection=True;TrustServerCertificate=True;Connect Timeout=10";
        await using var master = new SqlConnection(masterString); await master.OpenAsync();
        async Task Execute(SqlConnection connection, string sql)
        { await using var command = new SqlCommand(sql, connection) { CommandTimeout = 20 }; await command.ExecuteNonQueryAsync(); }
        await Execute(master, $"CREATE DATABASE [{database}]");
        try
        {
            var connectionString = new SqlConnectionStringBuilder(masterString) { InitialCatalog = database }.ConnectionString;
            await using var connection = new SqlConnection(connectionString); await connection.OpenAsync();
            await Execute(connection, """
                CREATE SCHEMA tarantula;
                """);
            await Execute(connection, """
                CREATE TABLE dbo.Payments (Id bigint NOT NULL PRIMARY KEY, CallBackTypeLabel nvarchar(64), CallBackId nvarchar(450), ProductOrderId nvarchar(450), IsSuccess bit, AppliedDate datetime2, Amount float DEFAULT 1, WalletAmount float DEFAULT 0);
                CREATE TABLE dbo.Wallets (Id bigint PRIMARY KEY, Name nvarchar(200), UserId bigint,CreateDate datetime2,Amount float,IsIncrease bit,Painding bit,Deleted bit,ProductOrderId nvarchar(450));
                CREATE TABLE dbo.ProductOrderItems (Id bigint PRIMARY KEY,ProductOrderStoreId bigint);
                CREATE TABLE dbo.ProductOrders (Id nvarchar(450) NOT NULL PRIMARY KEY, UserId bigint, IsPaid bit, Deleted bit, ProductOrderStateId bigint);
                CREATE TABLE dbo.ProductOrderStores (Id bigint PRIMARY KEY, ProductOrderId nvarchar(450), StoreId bigint, Deleted bit);
                CREATE TABLE dbo.Codes (Id bigint PRIMARY KEY, Label nvarchar(100));
                CREATE TABLE dbo.Products (Id bigint PRIMARY KEY, Name nvarchar(200));
                CREATE TABLE dbo.ProductItems (Id bigint PRIMARY KEY, ProductId bigint, StoreId bigint);
                CREATE TABLE dbo.Stores (Id bigint PRIMARY KEY, Active bit, Approved bit, Deleted bit);
                CREATE TABLE dbo.Clinics (Id bigint PRIMARY KEY, Active bit, Approved bit, Deleted bit);
                CREATE TABLE dbo.Groomers (Id bigint PRIMARY KEY, Active bit, Approved bit, Deleted bit);
                CREATE TABLE dbo.Coaches (Id bigint PRIMARY KEY, Active bit, Approved bit, Deleted bit);
                CREATE TABLE dbo.Pansions (Id bigint PRIMARY KEY, Active bit, Approve bit, Deleted bit);
                CREATE TABLE dbo.Schools (Id bigint PRIMARY KEY, Active bit, Approve bit, Deleted bit);
                CREATE TABLE dbo.ClinicReserves (Id bigint PRIMARY KEY, ClinicId bigint, BookerId bigint, IsReserved bit, IsCancel bit);
                CREATE TABLE dbo.GroomerReserves (Id bigint PRIMARY KEY, GroomerId bigint, BookerId bigint, IsReserved bit, IsCancel bit);
                CREATE TABLE dbo.CoachReserves (Id bigint PRIMARY KEY, CoachId bigint, BookerId bigint, IsReserved bit, IsCancel bit);
                CREATE TABLE dbo.SchoolCourses (Id bigint PRIMARY KEY, SchoolId bigint);
                CREATE TABLE dbo.SchoolReserves (Id bigint PRIMARY KEY, SchoolCourseId bigint, BookerId bigint, IsReserved bit, IsCancel bit);
                CREATE TABLE dbo.PansionReserves (Id bigint PRIMARY KEY, PansionId bigint, BookerId bigint, IsReserved bit, IsCancel bit);
                """);
            var root = new DirectoryInfo(Environment.GetEnvironmentVariable("PASTIL_BACKEND_TEST_ROOT") ?? AppContext.BaseDirectory);
            while (root != null && !System.IO.File.Exists(Path.Combine(root.FullName, "scripts", "AddAnalyticsAttribution.sql"))) root = root.Parent;
            Assert.NotNull(root);
            var tableSql = await System.IO.File.ReadAllTextAsync(Path.Combine(root!.FullName, "scripts", "AddAnalyticsAttribution.sql"));
            await Execute(connection, tableSql);
            await Execute(connection, tableSql); // additive script is idempotent
            var viewSql = await System.IO.File.ReadAllTextAsync(Environment.GetEnvironmentVariable("TARANTULA_ATTRIBUTION_SQL_FILE")!);
            var eligibilitySql = await System.IO.File.ReadAllTextAsync(Path.Combine(Path.GetDirectoryName(Environment.GetEnvironmentVariable("TARANTULA_ATTRIBUTION_SQL_FILE"))!, "eligible-vendors-readonly.sql"));
            foreach (var batch in Regex.Split(eligibilitySql, @"^\s*GO\s*$", RegexOptions.Multiline | RegexOptions.IgnoreCase))
                if (!string.IsNullOrWhiteSpace(batch)) await Execute(connection, batch);
            foreach (var batch in Regex.Split(viewSql, @"^\s*GO\s*$", RegexOptions.Multiline | RegexOptions.IgnoreCase))
                if (!string.IsNullOrWhiteSpace(batch)) await Execute(connection, batch);
            await Execute(connection, """
                INSERT dbo.Codes VALUES (1,'normal'), (2,'ProductOrderState_Canceled');
                INSERT dbo.ProductOrders VALUES ('one',7,1,0,1), ('pending',7,0,0,1), ('cancelled',7,1,0,2), ('debt',7,1,0,1), ('wrong-owner',7,1,0,1), ('multi',7,1,0,1);
                INSERT dbo.ProductOrderStores VALUES (1,'one',12,0),(2,'pending',12,0),(3,'cancelled',12,0),(4,'debt',12,0),(5,'wrong-owner',12,0),(6,'multi',12,0),(7,'multi',13,0);
                INSERT dbo.ClinicReserves VALUES (1,20,7,1,0), (2,20,7,1,1);
                INSERT dbo.GroomerReserves VALUES (1,30,7,1,0);
                INSERT dbo.CoachReserves VALUES (1,40,7,1,0);
                INSERT dbo.SchoolCourses VALUES (1,50);
                INSERT dbo.SchoolReserves VALUES (1,1,7,1,0);
                INSERT dbo.PansionReserves VALUES (1,60,7,1,0);
                INSERT dbo.Products VALUES (99,'Product'); INSERT dbo.ProductItems VALUES (501,99,12),(502,99,13);
                INSERT dbo.Stores VALUES (12,1,1,0),(13,0,1,0),(14,1,0,0),(15,1,NULL,0),(16,1,1,1);
                INSERT dbo.Clinics VALUES (20,1,1,0); INSERT dbo.Groomers VALUES (30,1,1,0); INSERT dbo.Coaches VALUES (40,1,1,0);
                INSERT dbo.Schools VALUES (50,1,1,0); INSERT dbo.Pansions VALUES (60,1,1,0);
                INSERT dbo.Payments(Id,CallBackTypeLabel,CallBackId,ProductOrderId,IsSuccess,AppliedDate) VALUES
                (1,'ProductOrder','one','one',1,DATEADD(minute,-10,SYSUTCDATETIME())),
                (2,'ProductOrder','one','one',1,SYSUTCDATETIME()),
                (3,'ProductOrder','pending','pending',NULL,NULL),
                (4,'ProductOrder','cancelled','cancelled',1,SYSUTCDATETIME()),
                (5,'ProductOrder','debt','debt',1,DATEADD(minute,-10,SYSUTCDATETIME())),
                (6,'ProductOrder','debt','debt',1,SYSUTCDATETIME()),
                (7,'ProductOrder','wrong-owner','wrong-owner',1,SYSUTCDATETIME()),
                (8,'ClinicReserve','1',NULL,1,SYSUTCDATETIME()),
                (9,'ClinicReserve','2',NULL,1,SYSUTCDATETIME()),
                (10,'GroomerReserve','1',NULL,1,SYSUTCDATETIME()),
                (11,'CoachReserve','1',NULL,1,SYSUTCDATETIME()),
                (12,'SchoolReserve','1',NULL,1,SYSUTCDATETIME()),
                (13,'PansionReserve','1',NULL,1,SYSUTCDATETIME());
                INSERT dbo.PaymentLinkAttributions VALUES
                (1,'store',12,'8aa0d2a0-a420-4b15-8b10-a858c06df441',SYSUTCDATETIME()),
                (2,'store',12,'9bb0d2a0-a420-4b15-8b10-a858c06df442',SYSUTCDATETIME()),
                (3,'store',12,'8aa0d2a0-a420-4b15-8b10-a858c06df441',SYSUTCDATETIME()),
                (4,'store',12,'8aa0d2a0-a420-4b15-8b10-a858c06df441',SYSUTCDATETIME()),
                (6,'store',12,'8aa0d2a0-a420-4b15-8b10-a858c06df441',SYSUTCDATETIME()),
                (7,'store',123,'8aa0d2a0-a420-4b15-8b10-a858c06df441',SYSUTCDATETIME()),
                (8,'clinic',20,'8aa0d2a0-a420-4b15-8b10-a858c06df441',SYSUTCDATETIME()),
                (9,'clinic',20,'8aa0d2a0-a420-4b15-8b10-a858c06df441',SYSUTCDATETIME()),
                (10,'groomer',30,'8aa0d2a0-a420-4b15-8b10-a858c06df441',SYSUTCDATETIME()),
                (11,'coach',40,'8aa0d2a0-a420-4b15-8b10-a858c06df441',SYSUTCDATETIME()),
                (12,'school',50,'8aa0d2a0-a420-4b15-8b10-a858c06df441',SYSUTCDATETIME()),
                (13,'pansion',60,'8aa0d2a0-a420-4b15-8b10-a858c06df441',SYSUTCDATETIME());
                """);
            await Execute(connection, """
                INSERT dbo.ProductOrders VALUES ('inactive',7,1,0,1),('unverified',7,1,0,1),('deleted-vendor',7,1,0,1),('unknown-verification',7,1,0,1);
                INSERT dbo.ProductOrderStores VALUES (8,'inactive',13,0),(9,'unverified',14,0),(10,'deleted-vendor',16,0),(11,'unknown-verification',15,0);
                INSERT dbo.Payments(Id,CallBackTypeLabel,CallBackId,ProductOrderId,IsSuccess,AppliedDate) VALUES (14,'ProductOrder','inactive','inactive',1,SYSUTCDATETIME()),(15,'ProductOrder','unverified','unverified',1,SYSUTCDATETIME()),(16,'ProductOrder','deleted-vendor','deleted-vendor',1,SYSUTCDATETIME()),(17,'ProductOrder','unknown-verification','unknown-verification',1,SYSUTCDATETIME());
                INSERT dbo.PaymentLinkAttributions VALUES (14,'store',13,'8aa0d2a0-a420-4b15-8b10-a858c06df441',SYSUTCDATETIME()),(15,'store',14,'8aa0d2a0-a420-4b15-8b10-a858c06df441',SYSUTCDATETIME()),(16,'store',16,'8aa0d2a0-a420-4b15-8b10-a858c06df441',SYSUTCDATETIME()),(17,'store',15,'8aa0d2a0-a420-4b15-8b10-a858c06df441',SYSUTCDATETIME());
                """);
            await using (var command = new SqlCommand("SELECT COUNT(*) FROM tarantula.AnalyticsVendorProducts", connection))
                Assert.Equal(1, Convert.ToInt32(await command.ExecuteScalarAsync()));
            await using (var command = new SqlCommand("SELECT COUNT(*) FROM tarantula.AnalyticsEligibleVendors", connection))
                Assert.Equal(6, Convert.ToInt32(await command.ExecuteScalarAsync()));
            await using (var command = new SqlCommand("SELECT VendorKind,COUNT(*) FROM tarantula.AnalyticsLinkPurchases GROUP BY VendorKind", connection))
            await using (var rows = await command.ExecuteReaderAsync())
            {
                var counts = new Dictionary<string, int>();
                while (await rows.ReadAsync()) counts[rows.GetString(0)] = rows.GetInt32(1);
                Assert.Equal(6, counts.Count); Assert.All(counts.Values, count => Assert.Equal(1, count));
            }
            var financialSql=await System.IO.File.ReadAllTextAsync(Path.Combine(Path.GetDirectoryName(Environment.GetEnvironmentVariable("TARANTULA_ATTRIBUTION_SQL_FILE"))!,"shop-commerce-readonly.sql"));
            foreach(var batch in Regex.Split(financialSql,@"^\s*GO\s*$",RegexOptions.Multiline|RegexOptions.IgnoreCase))
                if(!string.IsNullOrWhiteSpace(batch)) await Execute(connection,batch);
            await Execute(connection,"""
                INSERT dbo.ProductOrderItems VALUES(700,1),(701,8);
                INSERT dbo.Wallets VALUES
                  (1,'OrderCancelRefund:cancelled',7,SYSUTCDATETIME(),10,1,0,0,NULL),
                  (2,'OrderItemRefund:700:0',7,SYSUTCDATETIME(),20,1,0,0,NULL),
                  (3,'OrderCancelRefund:cancelled',8,SYSUTCDATETIME(),999,1,0,0,NULL),
                  (4,'OrderItemRefund:701:0',7,SYSUTCDATETIME(),999,1,0,0,NULL),
                  (5,'OrderCancelRefund:unverified',7,SYSUTCDATETIME(),999,1,0,0,NULL),
                  (6,'OrderItemRefund:700:bad',7,SYSUTCDATETIME(),999,1,0,0,NULL),
                  (7,'OrderItemRefund:700:0:extra',7,SYSUTCDATETIME(),999,1,0,0,NULL),
                  (8,'OrderCancelRefund:missing',7,SYSUTCDATETIME(),999,1,0,0,NULL),
                  (9,'WalletTopup:one',7,SYSUTCDATETIME(),999,1,0,0,NULL),
                  (10,'OrderItemRefund:700:-1',7,SYSUTCDATETIME(),999,1,0,0,NULL);
                """);
            await using(var command=new SqlCommand("SELECT COUNT(*),SUM(Amount) FROM tarantula.ShopRefunds",connection))
            await using(var rows=await command.ExecuteReaderAsync())
            { await rows.ReadAsync(); Assert.Equal(2,rows.GetInt32(0)); Assert.Equal(30d,rows.GetDouble(1)); }
            await using(var command=new SqlCommand("SELECT COUNT(*) FROM tarantula.ShopPayments",connection))
                Assert.Equal(6,Convert.ToInt32(await command.ExecuteScalarAsync()));
            await using var db = new DataBaseContext(new DbContextOptionsBuilder<DataBaseContext>().UseSqlServer(connectionString, sql => sql.UseNetTopologySuite()).Options);
            var header = "store:12:8aa0d2a0-a420-4b15-8b10-a858c06df441";
            Assert.NotNull(await PaymentAttributionCapture.CreateAsync(db, new Payment { UserId = 7, CallBackTypeLabel = "ProductOrder", ProductOrderId = "one" }, header));
            Assert.Null(await PaymentAttributionCapture.CreateAsync(db, new Payment { UserId = 8, CallBackTypeLabel = "ProductOrder", ProductOrderId = "one" }, header));
            Assert.Null(await PaymentAttributionCapture.CreateAsync(db, new Payment { UserId = 7, CallBackTypeLabel = "ProductOrder", ProductOrderId = "multi" }, header));
            Assert.Null(await PaymentAttributionCapture.CreateAsync(db, new Payment { UserId = 7, CallBackTypeLabel = "ClinicReserve", CallBackId = "1" }, header));
            foreach (var (label, kind, vendor) in new[] { ("ClinicReserve","clinic",20), ("GroomerReserve","groomer",30), ("CoachReserve","coach",40), ("SchoolReserve","school",50), ("PansionReserve","pansion",60) })
            {
                var claim = await PaymentAttributionCapture.CreateAsync(db, new Payment { UserId = 7, CallBackTypeLabel = label, CallBackId = "1" }, $"{kind}:{vendor}:8aa0d2a0-a420-4b15-8b10-a858c06df441");
                Assert.Equal(vendor, claim!.VendorId); Assert.Equal(kind, claim.VendorKind);
            }
        }
        finally
        {
            SqlConnection.ClearAllPools();
            await Execute(master, $"ALTER DATABASE [{database}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{database}]");
        }
    }
}
