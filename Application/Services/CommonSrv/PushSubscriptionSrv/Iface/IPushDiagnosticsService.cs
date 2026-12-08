using System.Threading.Tasks;

namespace Application.Services.CommonSrv.PushSubscriptionSrv.Iface;

public interface IPushDiagnosticsService
{
    Task<object> GetAsync(long? userId);
}
