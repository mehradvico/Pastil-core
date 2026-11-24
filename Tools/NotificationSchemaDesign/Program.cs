using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Persistence.Context;

// Scaffolding-only host: does not load production settings, run jobs, connect or apply migrations.
Console.WriteLine("Notification schema design host. Use dotnet ef migrations add/script; no database changes are applied by this program.");
public class NotificationDesignContextFactory : IDesignTimeDbContextFactory<DataBaseContext>
{
    public DataBaseContext CreateDbContext(string[] args) => new(new DbContextOptionsBuilder<DataBaseContext>()
        .UseSqlServer(@"Server=(localdb)\MSSQLLocalDB;Database=PastilSchemaDesignOnly;Trusted_Connection=True;TrustServerCertificate=True", sql => sql.UseNetTopologySuite()).Options);
}
