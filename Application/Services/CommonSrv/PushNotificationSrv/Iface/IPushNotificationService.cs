using Application.Common.Enumerable.Code;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Application.Services.CommonSrv.PushNotificationSrv.Iface
{
    public interface IPushNotificationService
    {
        Task SendPushAsync(PushTypeEnum pushType, long userId, string token1 = null, string token2 = null, string token3 = null, string token4 = null, string token5 = null, DateTime? sendDate = null);
        Task SendPushAsync(string pushPatternLabel, long userId, string token1 = null, string token2 = null, string token3 = null, string token4 = null, string token5 = null, DateTime? sendDate = null);
        Task SendPushGroupAsync(int pageSize = 100);
        // ارسال یک پوشِ از‌قبل‌ذخیره‌شده (IsSend=false) بعد از Commit؛ هر چیزی که به هر دلیل از این مسیر نرود job (SendPushGroupAsync) می‌فرستد
        Task DeliverAsync(long pushNotificationId);
    }
}
