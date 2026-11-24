using Application.Common.Enumerable;
using Application.Common.Enumerable.Code;
using Application.Services.CommonSrv.PushNotificationSrv.Iface;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Persistence.Interface;
using System;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;

namespace Application.Services.CommonSrv.PushNotificationSrv
{
    /// <summary>پوش ثبت رزرو به حساب ادمین‌ها، مستقل از اعلان و اشتراک اختصاصی پنل (مانند ثبت سفارش فروشگاه).</summary>
    public static class ReservationAdminPush
    {
        public static async Task SendAsync(
            IDataBaseContext context, IPushNotificationService push, ILogger logger,
            PushTypeEnum pushType, long reserveId, string serviceName, string bookerName, string venueName)
        {
            try
            {
                var adminIds = await context.Users.AsNoTracking()
                    .Where(user => user.RoleId == (long)RoleEnum.Admin && !user.Deleted && !user.Locked)
                    .Select(user => user.Id)
                    .ToListAsync();

                foreach (var adminId in adminIds)
                {
                    try
                    {
                        // PushNotificationService در تراکنش پرداخت، تحویل شبکه‌ای را به بعد از Commit موکول می‌کند.
                        await push.SendPushAsync(pushType, adminId,
                            token1: serviceName, token2: bookerName, token3: venueName,
                            token4: reserveId.ToString(CultureInfo.InvariantCulture));
                    }
                    catch (Exception ex)
                    {
                        logger.LogWarning(ex, "Reservation {ReserveId} admin push {PushType} to user {UserId} failed.", reserveId, pushType, adminId);
                    }
                }
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Loading admin recipients for reservation {ReserveId} push {PushType} failed.", reserveId, pushType);
            }
        }
    }
}
