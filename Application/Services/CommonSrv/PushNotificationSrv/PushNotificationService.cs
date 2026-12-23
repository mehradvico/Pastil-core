using Application.Common.Security;
using AngleSharp.Dom;
using Microsoft.Extensions.DependencyInjection;
using Application.Common.Enumerable;
using Application.Common.Enumerable.Code;
using Application.Common.Helpers;
using Application.Services.CommonSrv.PushNotificationSrv.Iface;
using Application.Services.CommonSrv.PushSubscriptionSrv.Dto;
using Entities.Entities;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Logging;
using Application.Common.Interface;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using WebPush;

namespace Application.Services.CommonSrv.PushNotificationSrv
{
    public class PushNotificationService : IPushNotificationService
    {
        private readonly IDataBaseContext _context;
        private readonly VapidKeysOption _vapid;
        private readonly IFcmSender _fcmSender;
        private readonly ISignalRPushSender _signalRPushSender;
        private readonly ILogger<PushNotificationService> _logger;
        private readonly Application.Common.PostCommit.IPostCommitQueue _postCommit;
        private readonly IServiceProvider _services;
        private const int MaxAttemptCount = 3;
        private static readonly TimeSpan WebPushTimeout = TimeSpan.FromSeconds(15);
        private const string DefaultPushIcon = "/icon-192x192.png";

        public PushNotificationService(
            IDataBaseContext context,
            IOptions<VapidKeysOption> vapid,
            IFcmSender fcmSender,
            ISignalRPushSender signalRPushSender,
            ILogger<PushNotificationService> logger,
            Application.Common.PostCommit.IPostCommitQueue postCommit,
            IServiceProvider services = null)
        {
            _services = services;
            _postCommit = postCommit;
            _context = context;
            _vapid = vapid.Value;
            _fcmSender = fcmSender;
            _signalRPushSender = signalRPushSender;
            _logger = logger;
        }

        public async Task SendPushAsync(
            string pushPatternLabel,
            long userId,
            string token1 = null,
            string token2 = null,
            string token3 = null,
            string token4 = null,
            string token5 = null,
            DateTime? sendDate = null)
        {

            if (string.IsNullOrWhiteSpace(pushPatternLabel))
                return;

            var pushType = await _context.PushTypes.AsNoTracking().FirstOrDefaultAsync(x => x.Label == pushPatternLabel);
            if (pushType == null)
                return;

            await SendPushCoreAsync(pushType.Id, userId, token1, token2, token3, token4, token5, sendDate);
        }

        public async Task SendPushAsync(
            PushTypeEnum pushType,
            long userId,
            string token1 = null,
            string token2 = null,
            string token3 = null,
            string token4 = null,
            string token5 = null,
            DateTime? sendDate = null)
        {
            var label = Enum.GetName(typeof(PushTypeEnum), pushType);
            var actualType = label != null
                ? await _context.PushTypes.AsNoTracking().FirstOrDefaultAsync(type => type.Label == label)
                : await _context.PushTypes.AsNoTracking().FirstOrDefaultAsync(type => type.Id == (long)pushType);
            if (actualType == null)
                return;
            await SendPushCoreAsync(actualType.Id, userId, token1, token2, token3, token4, token5, sendDate);
        }

        private async Task SendPushCoreAsync(
            long actualPushTypeId,
            long userId,
            string token1,
            string token2,
            string token3,
            string token4,
            string token5,
            DateTime? sendDate)
        {
            var pattern = await GetActivePatternAsync(actualPushTypeId);
            if (pattern == null)
                return;
            var logicalType = LogicalPushType(pattern.PushType?.Label);
            var isMarketing = Application.Services.MarketingSrv.MarketingPushPolicy.Applies((long?)logicalType ?? 0L, pattern.Tag);

            var notif = new PushNotification
            {
                UserId = userId,
                PushPatternId = pattern.Id,
                IsSend = false,
                Status = null,
                StatusText = null,
                CreateDate = DateTime.Now,
                SendDate = sendDate,
                AttemptCount = 0,
                NextAttemptDate = null,

                Token1 = token1,
                Token2 = token2,
                Token3 = token3,
                Token4 = token4,
                Token5 = token5
            };

            var allowanceTransaction = isMarketing && _context.CurrentTransaction == null
                ? await _context.BeginTransactionAsync(System.Data.IsolationLevel.ReadCommitted) : null;
            try
            {
                if (isMarketing)
                {
                    await _context.AcquireTransactionLockAsync(Application.Services.MarketingSrv.MarketingPushPolicy.UserLockKey(userId));
                    if (!await Application.Services.MarketingSrv.MarketingPushPolicy.CanSendAsync(_context, userId))
                        return;
                }
                await _context.PushNotifications.AddAsync(notif);
                await _context.SaveChangesAsync();
                if (allowanceTransaction != null) await allowanceTransaction.CommitAsync();
            }
            finally
            {
                if (allowanceTransaction != null) await allowanceTransaction.DisposeAsync();
            }

            if (sendDate == null)
            {
                if (_postCommit.IsActive && _context.CurrentTransaction != null)
                {
                    var notificationId = notif.Id;
                    _postCommit.Add($"push:{notificationId}", sp =>
                        sp.GetRequiredService<IPushNotificationService>().DeliverAsync(notificationId));
                }
                else
                {
                    await SendSingleAsync(pattern, notif);
                }
            }
        }

        public async Task DeliverAsync(long pushNotificationId)
        {
            var notif = await _context.PushNotifications
                .Include(x => x.PushPattern).ThenInclude(x => x.PushType)
                .Where(x => x.Id == pushNotificationId && !x.IsSend && x.Status == null)
                .AsTracking()
                .FirstOrDefaultAsync();
            if (notif?.PushPattern == null)
                return;

            await SendSingleAsync(notif.PushPattern, notif);
        }

        public async Task SendPushGroupAsync(int pageSize = 100)
        {
            var now = DateTime.Now;

            var items = await _context.PushNotifications
                .Include(x => x.PushPattern).ThenInclude(x => x.PushType)
                .Where(x =>
                    x.IsSend == false &&
                    x.Status == null &&
                    (x.SendDate == null || x.SendDate.Value <= now) &&
                    (x.NextAttemptDate == null || x.NextAttemptDate.Value <= now))
                .OrderBy(x => x.Id)
                .Take(pageSize)
                .AsTracking()
                .ToListAsync();

            if (items.Count == 0)
                return;

            foreach (var group in items.GroupBy(x => x.PushPatternId))
            {
                var pattern = group.First().PushPattern;

                if (pattern == null || !pattern.IsActive || !await IsEnabledAsync(pattern.Id))
                {
                    foreach (var n in group)
                        await MarkFailedAsync(n, Resource.Notification.SettingsAreNotComplete);

                    continue;
                }

                foreach (var n in group)
                    await SendSingleAsync(pattern, n);
            }
        }

        private async Task<PushPattern> GetActivePatternAsync(long actualPushTypeId)
        {
            var pattern = await _context.PushPatterns
                .Include(x => x.PushType)
                .AsTracking()
                .FirstOrDefaultAsync(x => x.PushTypeId == actualPushTypeId && x.IsActive);

            if (pattern == null)
                return null;

            var enabled = await IsEnabledAsync(pattern.Id);
            return enabled ? pattern : null;
        }

        private static PushTypeEnum? LogicalPushType(string label)
        {
            return Enum.TryParse<PushTypeEnum>(label, out var value)
                && string.Equals(Enum.GetName(typeof(PushTypeEnum), value), label, StringComparison.Ordinal)
                ? value : null;
        }

        private async Task<bool> IsEnabledAsync(long pushPatternId)
        {
            var setting = await _context.PushSettings
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.PushPatternId == pushPatternId);

            return setting == null || setting.IsEnabled;
        }

        private async Task SendSingleAsync(PushPattern pattern, PushNotification notif)
        {
            if (await Application.Services.ReservationAutomationSrv.ReservationAutomationGuard.DeferAsync(_context, pushId: notif.Id))
            {
                notif.NextAttemptDate = DateTime.Now.AddMinutes(15);
                await _context.SaveChangesAsync();
                return;
            }
            if (!await Application.Services.ReservationAutomationSrv.ReservationAutomationGuard.AllowAsync(_context, pushId: notif.Id))
            {
                notif.IsSend = true;
                notif.Status = false;
                notif.StatusText = "RESERVATION_AUTOMATION_NO_LONGER_CURRENT";
                await _context.SaveChangesAsync();
                return;
            }
            var logicalType = LogicalPushType(pattern.PushType?.Label);
            if (logicalType == PushTypeEnum.PushReserveTimeChange && notif.Token5 == "offer" &&
                !await new Application.Services.ReserveRescheduleSrv.ReservationTimeChanges(_context).IsOfferCurrentAsync(notif))
            {
                notif.IsSend = true;
                notif.Status = false;
                notif.StatusText = "RESCHEDULE_OFFER_NO_LONGER_CURRENT";
                await _context.SaveChangesAsync();
                return;
            }
            if (pattern.Tag?.StartsWith("automation-", StringComparison.Ordinal) == true &&
                !await Application.Services.MarketingSrv.MessageAutomationDeliveryGuard.IsCurrentAsync(_context, notif,
                    notif.AttemptCount > 0 && notif.Token5?.Contains("capacity-week%3A", StringComparison.OrdinalIgnoreCase) == true
                        ? _services?.GetService<Application.Services.MarketingSrv.Workflows.IUpcomingCapacityProbe>() : null))
            {
                notif.IsSend = true;
                notif.Status = false;
                notif.StatusText = "AUTOMATION_EVENT_NO_LONGER_CURRENT";
                await _context.SaveChangesAsync();
                return;
            }
            if (!await _context.ReservationAutomationDeliveries.AnyAsync(x => x.PushNotificationId == notif.Id) &&
                Application.Services.MarketingSrv.MarketingPushPolicy.Applies((long?)logicalType ?? 0L, pattern.Tag) &&
                !Application.Services.MarketingSrv.MarketingQuietHours.IsPushAllowed(Application.Services.MarketingSrv.MarketingQuietHours.TehranNow()))
            {
                notif.NextAttemptDate = DateTime.Now.AddMinutes(30);
                await _context.SaveChangesAsync();
                return;
            }
            var unpaidReminderUserId = logicalType == PushTypeEnum.PushUnpaidReserve ? (long?)notif.UserId : null;
            if (!await Application.Services.ReservationAutomationSrv.ReservationAutomationGuard.TryClaimAsync(
                _context, pushId: notif.Id, pushAttempt: notif.AttemptCount, unpaidReminderUserId: unpaidReminderUserId)) return;
            notif.IsSend = true;
            notif.AttemptCount++;
            notif.NextAttemptDate = null;
            await _context.SaveChangesAsync();

            try
            {
                var titleTpl = PersianPushTextHelper.ResolvePattern(pattern.Title, PersianPushTextHelper.DefaultTitle);
                var bodyTpl = PersianPushTextHelper.ResolvePattern(pattern.Body, PersianPushTextHelper.DefaultBody);

                var title = FormatTokens(titleTpl, notif.Token1, notif.Token2, notif.Token3, notif.Token4, notif.Token5);
                var body = FormatTokens(bodyTpl, notif.Token1, notif.Token2, notif.Token3, notif.Token4, notif.Token5);

                notif.Title = title;
                notif.Body = body;
                notif.Url = FormatTokens(pattern.Url, notif.Token1, notif.Token2, notif.Token3, notif.Token4, notif.Token5);
                if (logicalType == PushTypeEnum.PushTripRequestAvailable &&
                    (notif.Token2 is "instant" or "scheduled") &&
                    long.TryParse(notif.Token1, out var offerTripId) && offerTripId > 0)
                {
                    var offerUrl = string.IsNullOrWhiteSpace(notif.Url) ? "/driverProfile/suggestedTrips" : notif.Url;
                    notif.Url = QueryHelpers.AddQueryString(offerUrl, new Dictionary<string, string>
                    {
                        ["tripId"] = notif.Token1,
                        ["offerKind"] = notif.Token2
                    });
                }
                var isAdmin = await _context.Users.AsNoTracking()
                    .AnyAsync(user => user.Id == notif.UserId && SuperAdminIdentity.AdminRoleIds.Contains(user.RoleId));
                notif.Icon = isAdmin
                    ? AdminPushBranding.IconUrl
                    : string.IsNullOrWhiteSpace(pattern.Icon) ? DefaultPushIcon : pattern.Icon;
                notif.Tag = pattern.Tag?.Replace("{0}", notif.Token1 ?? string.Empty);

                var payloadDto = new PushPayloadDto
                {
                    Title = notif.Title,
                    Body = notif.Body,
                    Url = notif.Url,
                    Icon = notif.Icon,
                    Tag = notif.Tag
                };

                var isSessionVideoCall = logicalType == PushTypeEnum.PushOnlineSessionVideoCallStarted;
                var isSessionCall = logicalType == PushTypeEnum.PushOnlineSessionCallStarted || isSessionVideoCall;
                if (logicalType == PushTypeEnum.PushInAppCallStarted || isSessionCall)
                {
                    payloadDto.Type = "call";
                    payloadDto.RequireInteraction = true;
                    if (isSessionCall) payloadDto.SessionId = notif.Token2;
                    else payloadDto.ReserveId = notif.Token2;
                    payloadDto.CallerName = notif.Token1;
                    if (isSessionVideoCall) payloadDto.IsVideo = true;
                    payloadDto.Actions = new List<PushActionDto>
                    {
                        new PushActionDto { Action = "answer", Title = "پاسخ" },
                        new PushActionDto { Action = "decline", Title = "رد تماس" }
                    };
                }

                if (logicalType == PushTypeEnum.PushCompleteReserveUser)
                {
                    payloadDto.Actions = new List<PushActionDto>
                    {
                        new PushActionDto { Action = "confirmReserve", Title = "بله تایید می‌کنم" }
                    };
                }

                if (logicalType == PushTypeEnum.PushOrderAskReceived)
                {
                    payloadDto.RequireInteraction = true;
                    payloadDto.Actions = new List<PushActionDto>
                    {
                        new PushActionDto { Action = "deliveryReceived", Title = "بله، تحویل گرفتم" },
                        new PushActionDto { Action = "deliveryNotReceived", Title = "خیر، تحویل نگرفتم" }
                    };
                }

                if (logicalType == PushTypeEnum.PushTripOngoing)
                {
                    payloadDto.Type = "tripOngoing";
                    payloadDto.RequireInteraction = true;
                }
                else if (logicalType == PushTypeEnum.PushTripOngoingEnd)
                {
                    payloadDto.Type = "tripOngoingEnd";
                }

                var payload = JsonSerializer.Serialize(payloadDto, new JsonSerializerOptions
                {
                    PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
                    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
                });

                try
                {
                    await _signalRPushSender.SendAsync(
                        notif.UserId, notif.Title, notif.Body, notif.Url, notif.Icon, notif.Tag,
                        notificationId: notif.Id.ToString(),
                        type: pattern.PushType?.Label);
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "SignalR live push delivery failed for user {UserId}.", notif.UserId);
                }

                var subs = await _context.PushSubscriptions
                    .Where(x => x.IsActive && x.UserId == notif.UserId && x.Platform != "panel")
                    .AsTracking()
                    .ToListAsync();

                if (subs.Count == 0)
                {
                    await MarkFailedAsync(notif, Resource.Notification.NothingFound);
                    return;
                }

                var client = new WebPushClient();
                var vapid = new VapidDetails("mailto:admin@pastil.pet", _vapid.PublicKey, _vapid.PrivateKey);

                int sent = 0;
                int transientFailures = 0;
                var toDelete = new List<Entities.Entities.PushSubscription>();

                foreach (var s in subs)
                {
                    var result = s.Provider == (long)PushProviderEnum.Fcm
                        ? await _fcmSender.SendAsync(
                            s.FcmToken, notif.Title, notif.Body, notif.Url, notif.Icon, notif.Tag,
                            notificationId: notif.Id.ToString(),
                            type: pattern.PushType?.Label)
                        : await TrySendAsync(client, vapid, payload, s);

                    if (result == PushSendResult.Success)
                    {
                        sent++;
                        s.LastSeen = DateTime.UtcNow;
                    }
                    else if (result == PushSendResult.Expired)
                    {
                        toDelete.Add(s);
                    }
                    else
                    {
                        transientFailures++;
                    }
                }

                if (toDelete.Count > 0)
                    _context.PushSubscriptions.RemoveRange(toDelete);

                if (sent > 0)
                {
                    notif.SentDate = DateTime.Now;
                    notif.Status = true;
                    notif.StatusText = "OK";
                    notif.NextAttemptDate = null;
                    await _context.SaveChangesAsync();
                }
                else if (transientFailures > 0 && notif.AttemptCount < MaxAttemptCount)
                {
                    await MarkForRetryAsync(notif);
                }
                else
                {
                    await MarkFailedAsync(notif, Resource.Notification.Unsuccess);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Sending push notification {PushNotificationId} failed", notif.Id);
                if (notif.AttemptCount < MaxAttemptCount)
                    await MarkForRetryAsync(notif);
                else
                    await MarkFailedAsync(notif, ex.Message);
            }
        }

        private async Task<PushSendResult> TrySendAsync(
            WebPushClient client,
            VapidDetails vapid,
            string payload,
            Entities.Entities.PushSubscription subscription)
        {
            try
            {
                var sub = new WebPush.PushSubscription(
                    subscription.Endpoint,
                    subscription.P256dh,
                    subscription.Auth);
                using var timeout = new System.Threading.CancellationTokenSource(WebPushTimeout);
                await client.SendNotificationAsync(sub, payload, vapid, timeout.Token);
                return PushSendResult.Success;
            }
            catch (WebPushException exception) when (
                exception.StatusCode == HttpStatusCode.Gone ||
                exception.StatusCode == HttpStatusCode.NotFound)
            {
                _logger.LogInformation(
                    "Removing expired push subscription {PushSubscriptionId}; endpoint returned {StatusCode}",
                    subscription.Id,
                    exception.StatusCode);
                return PushSendResult.Expired;
            }
            catch (WebPushException exception)
            {
                _logger.LogWarning(
                    exception,
                    "Web push delivery failed for subscription {PushSubscriptionId} with status {StatusCode}",
                    subscription.Id,
                    exception.StatusCode);
                return PushSendResult.TransientFailure;
            }
            catch (Exception exception)
            {
                _logger.LogWarning(
                    exception,
                    "Web push delivery failed for subscription {PushSubscriptionId}",
                    subscription.Id);
                return PushSendResult.TransientFailure;
            }
        }

        private async Task MarkForRetryAsync(PushNotification notif)
        {
            notif.IsSend = false;
            notif.Status = null;
            notif.StatusText = $"RETRY {notif.AttemptCount}/{MaxAttemptCount}";
            notif.SentDate = null;
            notif.NextAttemptDate = DateTime.Now.AddMinutes(5 * notif.AttemptCount);

            await _context.SaveChangesAsync();
        }

        private async Task MarkFailedAsync(PushNotification notif, string statusText)
        {
            notif.Status = false;
            notif.StatusText = statusText;
            notif.SentDate = DateTime.Now;
            notif.IsSend = true;
            notif.NextAttemptDate = null;

            await _context.SaveChangesAsync();
        }

        private static string FormatTokens(string template, string t1, string t2, string t3, string t4, string t5)
        {
            if (string.IsNullOrWhiteSpace(template))
                return string.Empty;

            return string.Format(template,
                (object)t1 ?? string.Empty,
                (object)t2 ?? string.Empty,
                (object)t3 ?? string.Empty,
                (object)t4 ?? string.Empty,
                (object)t5 ?? string.Empty);
        }

        private class PushPayloadDto
        {
            public string Title { get; set; }
            public string Body { get; set; }
            public string Url { get; set; }
            public string Icon { get; set; }
            public string Tag { get; set; }
            public string Type { get; set; }
            public bool? RequireInteraction { get; set; }
            public string ReserveId { get; set; }
            public string SessionId { get; set; }
            public bool? IsVideo { get; set; }
            public string CallerName { get; set; }
            public List<PushActionDto> Actions { get; set; }
        }

        private class PushActionDto
        {
            public string Action { get; set; }
            public string Title { get; set; }
        }
    }
}
