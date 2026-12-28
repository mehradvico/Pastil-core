using Application.Common.Security;
using Application.Services.ReservationReviewSrv;
using AngleSharp.Dom;
using Microsoft.Extensions.DependencyInjection;
using Application.Common.Enumerable;
using Application.Common.Enumerable.Code;
using Application.Common.Helpers;
using Application.Services.CommonSrv.PushNotificationSrv.Iface;
using Application.Services.SchoolSrvs.SchoolReserveSrv;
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

        private async Task<string> CustomerAndroidUrlAsync(PushNotification notice, PushTypeEnum? type)
        {
            if (CustomerBookingReviews.IsInvitation(notice.PushPattern?.PushType?.Label))
            {
                var (kind, id) = CustomerBookingReviews.InvitationTarget(notice.PushPattern.PushType.Label, notice);
                if (kind != null) return CustomerBookingReviews.ReviewPath(kind, id);
            }
            if (type == PushTypeEnum.PushOrderAskReceived)
            {
                var id = await _context.ProductOrders.Where(o => o.UserId == notice.UserId && !o.Deleted &&
                    (o.Id == notice.Token2 || o.OrderCode == notice.Token1)).Select(o => o.Id).FirstOrDefaultAsync();
                if (id != null) return "/orders/" + Uri.EscapeDataString(id);
            }
            if ((type is PushTypeEnum.PushRegisterReserveUser or PushTypeEnum.PushCancelReserveUser or PushTypeEnum.PushCompleteReserveUser) &&
                Application.Services.MarketingSrv.MessageAutomationRules.IsLocalPath(notice.Token5) &&
                await _context.ReservationAutomationDeliveries.AnyAsync(d => d.PushNotificationId == notice.Id))
                return notice.Token5;

            if (type == PushTypeEnum.PushUnpaidReserve && notice.Url == "/reserve" && notice.Token3 != null)
            {
                var key = notice.Token3.Split(':');
                if (key.Length == 2 && long.TryParse(key[1], out var id) && id > 0)
                    return key[0] switch
                    {
                        "coach" or "clinic" => $"/{key[0]}/reserve-center-{id}",
                        "pansion" or "groomer" or "school" => $"/{key[0]}/reserve-{id}",
                        _ => notice.Url
                    };
            }

            if (long.TryParse(notice.Token2, out var reserveId) && reserveId > 0)
            {
                if (type == PushTypeEnum.PushClinicInAppCallStarted) return $"/clinic/reserve-center-{reserveId}";
                if (type == PushTypeEnum.PushCoachInAppCallStarted) return $"/coach/reserve-center-{reserveId}";
            }
    
            if ((type is PushTypeEnum.PushSchoolClassStarting or PushTypeEnum.PushSchoolClassReminder5Min) &&
                notice.Url?.StartsWith("/schoolSession/", StringComparison.Ordinal) == true &&
                long.TryParse(notice.Token2, out var sessionId))
            {
                var enrollment = await (from session in _context.SchoolCourseSessions
                    join booking in _context.SchoolReserves.WithServiceAccess() on session.SchoolCourseId equals booking.SchoolCourseId
                    where session.Id == sessionId && booking.BookerId == notice.UserId && booking.IsReserved && !booking.IsCancel
                    orderby booking.Id
                    select (long?)booking.Id).FirstOrDefaultAsync();
                return enrollment.HasValue ? $"/school/reserve-{enrollment}?sessionId={sessionId}" : "/reserve?section=school";
            }
    
            if ((type is PushTypeEnum.PushTripOngoing or PushTypeEnum.PushTripOngoingEnd) &&
                Application.Services.TripSrv.TripOngoingSrv.TripOngoingRules.TryParseTripId(notice.Token3, out var tripId))
                return type == PushTypeEnum.PushTripOngoing ? $"/transportation?activeTripId={tripId}" : $"/trip/{tripId}";
    
            return notice.Url;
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
            var ownerBirthday = pattern.PushType?.Label == Application.Services.Accounting.UserPetSrv.UserPetService.OwnerBirthdayLabel;
            if (ownerBirthday)
            {
                var now = Application.Services.MarketingSrv.MarketingQuietHours.TehranNow();
                if (now.Hour < 9 || now.Hour >= 12 ||
                    notif.Token5 != now.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture))
                {
                    await MarkFailedAsync(notif, "BIRTHDAY_GREETING_EXPIRED");
                    return;
                }
            }
            if (logicalType == PushTypeEnum.PushOrderAskReceived &&
                !await _context.ProductOrders.AnyAsync(o => !o.Deleted && o.IsPaid && o.CancelledDate == null &&
                    o.UserId == notif.UserId && (o.Id == notif.Token2 || o.OrderCode == notif.Token1) &&
                    o.ReceiptAskedAtUtc != null && (o.UserReceived == null || o.UserReceivedAuto && o.UserReceived == true) &&
                    o.ProductOrderState.Label != nameof(ProductOrderStateEnum.ProductOrderState_Canceled)))
            {
                notif.IsSend = true;
                notif.Status = false;
                notif.StatusText = "ORDER_RECEIPT_NO_LONGER_PENDING";
                await _context.SaveChangesAsync();
                return;
            }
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
            if (CustomerBookingReviews.IsInvitation(pattern.PushType?.Label))
            {
                if (!await new CustomerBookingReviews(_context).TryClaimInvitationAsync(pattern.PushType.Label, notif)) return;
            }
            else
            {
                notif.IsSend = true;
                notif.AttemptCount++;
                notif.NextAttemptDate = null;
                await _context.SaveChangesAsync();
            }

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
                notif.Tag = (ownerBirthday || pattern.PushType?.Label == Application.Services.ReservationReviewSrv.CustomerBookingReviews.PushLabel)
                    ? FormatTokens(pattern.Tag, notif.Token1, notif.Token2, notif.Token3, notif.Token4, notif.Token5)
                    : pattern.Tag?.Replace("{0}", notif.Token1 ?? string.Empty);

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
                    .Where(x => x.IsActive && x.UserId == notif.UserId && x.Platform != "panel" &&
                        (!ownerBirthday || x.Provider == (long)PushProviderEnum.WebPush || x.UserAgent == FcmSender.CustomerApp))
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

                var customerUrl = subs.Any(s => s.UserAgent == FcmSender.CustomerApp)
                    ? await CustomerAndroidUrlAsync(notif, logicalType) : notif.Url;
                foreach (var s in subs)
                {
                    var result = s.Provider == (long)PushProviderEnum.Fcm
                        ? await _fcmSender.SendAsync(
                            s.FcmToken, notif.Title, notif.Body,
                            s.UserAgent == FcmSender.CustomerApp ? customerUrl : notif.Url, notif.Icon, notif.Tag,
                            notificationId: notif.Id.ToString(),
                            type: pattern.PushType?.Label,
                            customerUserId: s.UserAgent == FcmSender.CustomerApp ? notif.UserId : null,
                            customerPayload: s.UserAgent == FcmSender.CustomerApp && (payloadDto.Actions != null || payloadDto.RequireInteraction == true || payloadDto.Type != null)
                                ? JsonSerializer.Serialize(new { type = payloadDto.Type, requireInteraction = payloadDto.RequireInteraction,
                                    tripId = isSessionCall ? notif.Token3 : null, sessionId = payloadDto.SessionId,
                                    actions = payloadDto.Actions?.Select(a => a.Action) }) : null)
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
