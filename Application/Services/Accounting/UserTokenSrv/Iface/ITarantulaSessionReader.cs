using System.Threading;
using System.Threading.Tasks;

namespace Application.Services.Accounting.UserTokenSrv.Iface;

public interface ITarantulaSessionReader
{
    Task<string> FindVerifiedAdminNameAsync(long userId, string tokenHash, CancellationToken ct);
}
