using System.Threading.Tasks;

namespace Application.Services.CommonSrv.PushNotificationSrv.Iface
{
    public interface ISignalRPushSender
    {
        Task SendAsync(
            long userId,
            string title,
            string body,
            string url,
            string icon,
            string tag,
            string notificationId = null,
            string type = null);
    }
}
