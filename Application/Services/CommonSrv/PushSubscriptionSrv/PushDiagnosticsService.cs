using Application.Common.Enumerable;
using Application.Services.CommonSrv.PushNotificationSrv.Iface;
using Application.Services.CommonSrv.PushSubscriptionSrv.Dto;
using Microsoft.Extensions.Options;
using System;
using Application.Common.Interface;
using Application.Services.CommonSrv.PushSubscriptionSrv.Iface;
using Microsoft.EntityFrameworkCore;
using System.Linq;
using System.Threading.Tasks;

namespace Application.Services.CommonSrv.PushSubscriptionSrv;

public sealed class PushDiagnosticsService(IDataBaseContext _context, IFcmSender _fcmSender, IOptions<VapidKeysOption> _vapid) : IPushDiagnosticsService
{
    public async Task<object> GetAsync(long? userId)
    {
        var all = _context.PushSubscriptions.AsNoTracking();
        var subs = all.Where(x => x.IsActive);

        var webPushCount = await subs.CountAsync(x => x.Provider != (long)PushProviderEnum.Fcm);
        var fcmCount = await subs.CountAsync(x => x.Provider == (long)PushProviderEnum.Fcm);
        var unlinkedCount = await subs.CountAsync(x => x.UserId == null);
        var inactiveCount = await all.CountAsync(x => !x.IsActive);

        object? forUser = null;
        if (userId.HasValue && userId.Value > 0)
        {
            var userSubs = subs.Where(x => x.UserId == userId.Value);
            forUser = new
            {
                userId = userId.Value,
                total = await userSubs.CountAsync(),
                webPush = await userSubs.CountAsync(x => x.Provider != (long)PushProviderEnum.Fcm),
                fcm = await userSubs.CountAsync(x => x.Provider == (long)PushProviderEnum.Fcm),
                platforms = await userSubs
                    .GroupBy(x => x.Platform)
                    .Select(g => new { platform = g.Key ?? "web", count = g.Count() })
                    .ToListAsync(),
                lastTokenSyncAtUtc = await userSubs.MaxAsync(x => (DateTime?)x.LastSeen)
            };
        }

        return new
        {
            fcmConfigured = _fcmSender.IsConfigured,
            webPushConfigured = !string.IsNullOrWhiteSpace(_vapid.Value?.PublicKey) &&
                                !string.IsNullOrWhiteSpace(_vapid.Value?.PrivateKey),
            activeSubscriptions = new
            {
                webPush = webPushCount,
                fcm = fcmCount,
                inactive = inactiveCount,
                notLinkedToAnyUser = unlinkedCount
            },
            forUser
        };
    }
}
