using Application.Services.CommonSrv.PushNotificationSrv.Iface;
using System.Threading.Tasks;

namespace Application.Services.CommonSrv.PushNotificationSrv
{
    public class NullSignalRPushSender : ISignalRPushSender
    {
        public Task SendAsync(long userId, string title, string body, string url, string icon, string tag, string notificationId = null, string type = null)
            => Task.CompletedTask;
    }
}
