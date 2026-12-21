using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Persistence.Context;

namespace Persistence.Migrations;

[DbContext(typeof(DataBaseContext))]
[Migration("20261216120000_ProductDiscountExpiration")]
public class ProductDiscountExpiration : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql($"EXEC(N'{PastilDiscountProcedure.SqlWithExclusiveEndDate.Replace("'", "''")}');");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql($"EXEC(N'{PastilDiscountProcedure.Sql.Replace("'", "''")}');");
    }
}
