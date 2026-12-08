using System.Threading;
using Application.Common.Security;
using Microsoft.Extensions.Configuration;
using System;
using Application.Common.Interface;
using Application.Services.Accounting.UserTokenSrv.Iface;
using Microsoft.EntityFrameworkCore;
using System.Linq;
using System.Threading.Tasks;

namespace Application.Services.Accounting.UserTokenSrv;

public sealed class TarantulaSessionReader(IDataBaseContext db, IConfiguration configuration) : ITarantulaSessionReader
{
    public async Task<string> FindVerifiedAdminNameAsync(long userId, string tokenHash, CancellationToken ct)
    {
        var token = await db.UserTokens.AsNoTracking().Include(row => row.User)
            .FirstOrDefaultAsync(row => row.UserId == userId && row.TokenHash == tokenHash &&
                !row.Deleted && row.TokenExp > DateTime.UtcNow, ct);
        if (token is null || !SuperAdminIdentity.Matches(token.User, configuration))
            return null;

        var name = ((token.User.FirstName ?? "") + " " + (token.User.LastName ?? "")).Trim();
        return name.Length > 0 ? name : "ادمین اصلی";
    }
}
