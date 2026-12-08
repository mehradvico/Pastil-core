using System.Threading;
using System.Threading.Tasks;

namespace Application.Services.TripSrv.TripOngoingSrv
{
    public interface ITripOngoingNotificationService
    {
        Task SyncAsync(CancellationToken cancellationToken = default);
    }
}
