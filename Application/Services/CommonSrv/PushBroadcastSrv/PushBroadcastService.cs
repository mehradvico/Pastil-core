using Application.Common.Dto.Result;
using Application.Common.Enumerable;
using Application.Common.Enumerable.Code;
using Application.Common.Helpers;
using Application.Services.CommonSrv.PushBroadcastSrv.Dto;
using Application.Services.CommonSrv.PushBroadcastSrv.Iface;
using Application.Services.CommonSrv.PushNotificationSrv;
using Application.Services.CommonSrv.PushNotificationSrv.Iface;
using Application.Services.CommonSrv.PushSubscriptionSrv.Dto;
using Application.Services.MarketingSrv;
using AutoMapper;
using Entities.Entities;
using Entities.Entities.ProviderField;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Persistence.Interface;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Text.Json;
using System.Threading.Tasks;
using WebPush;

namespace Application.Services.CommonSrv.PushBroadcastSrv
{
    public class PushBroadcastService : IPushBroadcastService
    {
        private readonly IDataBaseContext _context;
        private readonly VapidKeysOption _vapid;
        private readonly IMapper _mapper;
        private readonly IConfiguration _configuration;
        private readonly IFcmSender _fcmSender;
        private readonly ILogger<PushBroadcastService> _logger;

        public PushBroadcastService(
            IDataBaseContext context,
            IOptions<VapidKeysOption> vapid,
            IMapper mapper,
            IConfiguration configuration,
            IFcmSender fcmSender,
            ILogger<PushBroadcastService> logger)
        {
            _context = context;
            _vapid = vapid.Value;
            _mapper = mapper;
            _configuration = configuration;
            _fcmSender = fcmSender;
            _logger = logger;
        }

        public async Task<BaseResultDto> BroadcastAsync(PushBroadcastDto req)
        {
            var msg = await _context.PushMessages.Include(x => x.Picture).FirstOrDefaultAsync(x => x.Id == req.PushMessageId && !x.Deleted);

            if (msg == null)
                return new BaseResultDto(false, Resource.Notification.NothingFound);

            if (!PersianPushTextHelper.ContainsPersian(msg.Title) ||
                !PersianPushTextHelper.ContainsPersian(msg.Body))
                return new BaseResultDto(false, Resource.Notification.PushBroadcastTitleAndBodyMustBePersian);

            var client = new WebPushClient();
            var vapid = new VapidDetails("mailto:admin@pastil.pet", _vapid.PublicKey, _vapid.PrivateKey);

            var payloadDto = _mapper.Map<PushPayloadDto>(msg);
            // Icon مپ‌شده از AutoMapper همون Picture.Url خامه - یه مسیر نسبی روی فایل‌سرور
            // (مثلاً "/Media/2026/8/27")، بدون GuidName/Extension و بدون دامنه‌ی file.pastil.pet.
            // هر فرانت (پنل/وب‌اپ/سایت) قبل از نمایش این مسیر رو با showImageBaseUrl کامل می‌کنه،
            // ولی نوتیفیکیشن مستقیم توسط مرورگر/اندروید fetch میشه و کسی این کار رو براش
            // انجام نمی‌ده؛ در نتیجه آیکون‌های سفارشی آپلودشده از پنل همیشه ۴۰۴ می‌خوردن و
            // اندروید یه آواتار حرف اول دامنه ("A" از app.pastil.pet) نشون می‌داد.
            payloadDto.Icon = BuildAbsolutePictureUrl(msg.Picture);
            // Must match PushNotificationService's camelCase policy: the browser-side
            // service worker reads payload.url/icon/tag (lowercase) — without this,
            // Url/Icon/Tag serialize PascalCase and the SW's lookup silently misses
            // them, so every notification click falls back to the home route.
            var payload = JsonSerializer.Serialize(payloadDto, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });

            var subsQuery = _context.Set<Entities.Entities.PushSubscription>().Include(x => x.User).Where(x => x.IsActive);

            if (msg.UserId.HasValue)
            {
                subsQuery = subsQuery.Where(x => x.UserId == msg.UserId.Value);
            }
            else
            {
                // مخاطب از «Label» کد نوع پیام تشخیص داده می‌شود (نه شناسه‌ی عددی)؛ نوع ناشناخته هرگز به «همه» تبدیل نمی‌شود
                var audience = await ResolveAudienceAsync(msg.PushMessageTypeId);
                if (audience == null)
                {
                    _logger.LogWarning("Push message {MessageId} has an unknown audience type {TypeId}; nothing was sent.", msg.Id, msg.PushMessageTypeId);
                    return new BaseResultDto(false, Resource.Notification.InvalidData);
                }
                subsQuery = ApplyTypeFilter(subsQuery, audience.Value);
            }

            PushPattern scheduledPattern = null;
            if (msg.AutoSend || req.ScheduledOccurrence.HasValue)
            {
                scheduledPattern = await MarketingPushPolicy.GetScheduledBroadcastPatternAsync(_context);
                if (scheduledPattern == null)
                {
                    _logger.LogWarning("Push message {MessageId} was skipped because PushAutomationBroadcastContact is missing or disabled.", msg.Id);
                    return new BaseResultDto(false, Resource.Notification.PushBroadcastScheduleUnavailable);
                }
            }

            var subs = await subsQuery.AsTracking().ToListAsync();

            // بدون این، حالت «مخاطب هیچ دستگاه ثبت‌شده‌ای ندارد» یک پاسخ موفق با
            // «موفق: ۰ | ناموفق: ۰» برمی‌گرداند و در پنل شبیه ارسال موفق دیده می‌شود،
            // در حالی که عملاً هیچ‌چیز نرفته. این حالت باید صریحاً خطا باشد.
            if (subs.Count == 0)
                return new BaseResultDto(false, Resource.Notification.PushBroadcastNoActiveSubscription);

            var counts = new PushBroadcastVDto();
            var toDelete = new List<Entities.Entities.PushSubscription>();
            var contactDate = req.ScheduledOccurrence.HasValue
                ? MarketingQuietHours.PushWindowDate(req.ScheduledOccurrence.Value)
                : MarketingQuietHours.TehranNow().Date;

            foreach (var recipient in subs.GroupBy(s => s.UserId))
            {
                PushNotification scheduledContact = null;
                if (scheduledPattern != null)
                {
                    // Recurring panel campaigns share the same quiet hours and rolling allowance
                    // as app reminders. Manual operator broadcasts retain their explicit workflow.
                    if (!recipient.Key.HasValue) continue;
                    scheduledContact = await MarketingPushPolicy.ReserveScheduledBroadcastAsync(_context, recipient.Key.Value, msg, scheduledPattern, contactDate);
                    if (scheduledContact == null) continue;
                }
                var accepted = false;
                foreach (var s in recipient)
                {
                    var isFcm = s.Provider == (long)PushProviderEnum.Fcm;
                    var result = isFcm
                        ? await _fcmSender.SendAsync(
                            s.FcmToken, payloadDto.Title, payloadDto.Body, payloadDto.Url, payloadDto.Icon, payloadDto.Tag,
                            notificationId: msg.Id.ToString(),
                            type: "admin-broadcast")
                        : await TrySendAsync(client, vapid, payload, s);

                    if (result == PushSendResult.Success)
                    {
                        accepted = true;
                        counts.Sent++;
                        if (isFcm)
                            counts.FcmAccepted++;
                        else
                            counts.WebPushAccepted++;
                        s.LastSeen = DateTime.UtcNow;
                    }
                    else
                    {
                        counts.Failed++;
                        if (result == PushSendResult.Expired)
                            toDelete.Add(s);
                    }
                }
                if (scheduledContact != null)
                {
                    scheduledContact.Status = accepted;
                    scheduledContact.SentDate = accepted ? DateTime.Now : null;
                    scheduledContact.StatusText = accepted ? "SCHEDULED_BROADCAST_DELIVERED" : "SCHEDULED_BROADCAST_FAILED";
                }
            }

            if (toDelete.Count > 0)
                _context.Set<Entities.Entities.PushSubscription>().RemoveRange(toDelete);

            await _context.SaveChangesAsync();
            return new BaseResultDto<PushBroadcastVDto>(true, counts);
        }

        // دقیقاً همون ترکیب‌بندی که webapp/panel/website توی getPicUrl انجام می‌دن:
        // {FileBaseUrl}{Url}/{GuidName}{Extension} - بدون این یعنی مسیر نسبی خام به Notification API داده میشه.
        private string BuildAbsolutePictureUrl(Picture picture)
        {
            if (picture == null || string.IsNullOrWhiteSpace(picture.GuidName))
                return null;

            var fileBaseUrl = _configuration["Urls:FileBaseUrl"]?.TrimEnd('/') ?? "";
            var path = $"{picture.Url}/{picture.GuidName}{picture.Extension}".Replace("//", "/");
            return $"{fileBaseUrl}{(path.StartsWith("/") ? path : "/" + path)}";
        }

        // شناسه‌ی Code در دیتابیس لزوماً برابر مقدار enum نیست؛ اول Label (مثل PushMessageType_Provider) خوانده می‌شود
        private async Task<PushMessageTypeEnum?> ResolveAudienceAsync(long typeId)
        {
            var label = await _context.Codes.AsNoTracking().Where(c => c.Id == typeId).Select(c => c.Label).FirstOrDefaultAsync();
            if (!string.IsNullOrWhiteSpace(label) && Enum.TryParse<PushMessageTypeEnum>(label, out var byLabel) && Enum.IsDefined(byLabel))
                return byLabel;
            return null;
        }

        // «نقش» واقعی کاربر از روی رابطه‌هایش تعیین می‌شود: کاربران همیشه با RoleId=مشتری ساخته می‌شوند و نماینده/فروشنده
        // بودن با مالکیت کلینیک/فروشگاه یا عضویت در آن‌هاست، نه با RoleId. (RoleId هم برای نقش‌های دستی حفظ شده است.)
        private IQueryable<Entities.Entities.PushSubscription> ApplyTypeFilter(IQueryable<Entities.Entities.PushSubscription> query, PushMessageTypeEnum type)
        {

            // مالک پانسیون: کاربر ارائه‌دهنده، وگرنه مالک نمایندگی (پانسیون قدیمی)
            var pansionOwners = _context.Pansions.Where(p => p.Active && !p.Deleted && p.Provider != null)
                .Select(p => p.Provider.UserId);
            // کاربران اپ ارائه‌دهنده (سیستم جدید)؛ هم‌راستا با UserTokenService.IsPartnerAsync
            var providerUsers = _context.Providers.Where(p => !p.Deleted && p.Active).Select(p => p.UserId)
                .Concat(_context.ProviderUsers.Where(u => !u.Deleted && u.Active && u.UserAccept == true && !u.Provider.Deleted && u.Provider.Active).Select(u => u.UserId))
                .Concat(_context.Clinics.Where(c => !c.Deleted).Select(c => c.OwnerId))
                .Concat(_context.Coaches.Where(c => !c.Deleted).Select(c => c.OwnerId))
                .Concat(_context.Groomers.Where(g => !g.Deleted).Select(g => g.OwnerId))
                .Concat(_context.ClinicUsers.Where(u => !u.Deleted && u.Active && u.UserAccept == true).Select(u => u.UserId))
                .Concat(_context.CoachUsers.Where(u => !u.Deleted && u.Active && u.UserAccept == true).Select(u => u.UserId))
                .Concat(_context.GroomerUsers.Where(u => !u.Deleted && u.Active && u.UserAccept == true).Select(u => u.UserId));

            // ارائه‌دهنده‌ی دارای نقش X: صاحب Provider و همکار پذیرفته‌شده‌ی آن، به شرط نقش تأییدشده (ProviderRoleAssignment)
            IQueryable<long> RoleMembers(string roleLabel) =>
                _context.ProviderRoleAssignments
                    .Where(a => !a.Deleted && a.Approved && a.ProviderRole.Label == roleLabel && !a.Provider.Deleted && a.Provider.Active)
                    .Select(a => a.Provider.UserId)
                .Concat(_context.ProviderUsers
                    .Where(u => !u.Deleted && u.Active && u.UserAccept == true && !u.Provider.Deleted && u.Provider.Active &&
                        _context.ProviderRoleAssignments.Any(a => a.ProviderId == u.ProviderId && !a.Deleted && a.Approved && a.ProviderRole.Label == roleLabel))
                    .Select(u => u.UserId));

            switch (type)
            {
                case PushMessageTypeEnum.PushMessageType_All:
                    return query;

                case PushMessageTypeEnum.PushMessageType_Admin:
                    return query.Where(x => x.UserId != null && x.User.RoleId == (long)RoleEnum.Admin);

                case PushMessageTypeEnum.PushMessageType_Operator:
                    return query.Where(x => x.UserId != null && x.User.RoleId == (long)RoleEnum.Operator);

                case PushMessageTypeEnum.PushMessageType_Provider:
                    // مخاطب «ارائه‌دهندگان» (برچسب Code همچنان PushMessageType_Provider است): هر کسی که با اپ ارائه‌دهنده کار می‌کند —
                    // همان تعریف IsPartnerAsync: صاحب Provider، همکار پذیرفته‌شده‌ی Provider، صاحب/پرسنل پذیرفته‌شده‌ی کلینیک/مربی/آرایشگاه،
                    return query.Where(x => x.UserId != null && (
                        x.User.RoleId == (long)RoleEnum.Provider ||
                        providerUsers.Contains(x.UserId.Value)));

                case PushMessageTypeEnum.PushMessageType_Pansion:
                {
                    var members = RoleMembers(ProviderRoleLabels.Pansion);
                    return query.Where(x => x.UserId != null && (pansionOwners.Contains(x.UserId.Value) || members.Contains(x.UserId.Value)));
                }

                case PushMessageTypeEnum.PushMessageType_Store:
                {
                    var members = RoleMembers(ProviderRoleLabels.Store);
                    return query.Where(x => x.UserId != null && (
                        x.User.RoleId == (long)RoleEnum.Store ||
                        x.User.Stores.Any(s => s.Active && !s.Deleted) ||
                        members.Contains(x.UserId.Value)));
                }

                case PushMessageTypeEnum.PushMessageType_Clinic:
                {
                    var members = RoleMembers(ProviderRoleLabels.Clinic);
                    var owners = _context.Clinics.Where(c => !c.Deleted).Select(c => c.OwnerId)
                        .Concat(_context.ClinicUsers.Where(u => !u.Deleted && u.Active && u.UserAccept == true).Select(u => u.UserId));
                    return query.Where(x => x.UserId != null && (owners.Contains(x.UserId.Value) || members.Contains(x.UserId.Value)));
                }

                case PushMessageTypeEnum.PushMessageType_Coach:
                {
                    var members = RoleMembers(ProviderRoleLabels.Coach);
                    var owners = _context.Coaches.Where(c => !c.Deleted).Select(c => c.OwnerId)
                        .Concat(_context.CoachUsers.Where(u => !u.Deleted && u.Active && u.UserAccept == true).Select(u => u.UserId));
                    return query.Where(x => x.UserId != null && (owners.Contains(x.UserId.Value) || members.Contains(x.UserId.Value)));
                }

                case PushMessageTypeEnum.PushMessageType_Groomer:
                {
                    var members = RoleMembers(ProviderRoleLabels.Groomer);
                    var owners = _context.Groomers.Where(g => !g.Deleted).Select(g => g.OwnerId)
                        .Concat(_context.GroomerUsers.Where(u => !u.Deleted && u.Active && u.UserAccept == true).Select(u => u.UserId));
                    return query.Where(x => x.UserId != null && (owners.Contains(x.UserId.Value) || members.Contains(x.UserId.Value)));
                }

                case PushMessageTypeEnum.PushMessageType_School:
                {
                    var members = RoleMembers(ProviderRoleLabels.School);
                    // مالک مدرسه: ارائه‌دهنده، وگرنه مالک نمایندگی (مدرسه‌ی قدیمی)
                    var owners = _context.Schools.Where(sc => sc.Active && !sc.Deleted && sc.ProviderId != null)
                        .Select(sc => sc.Provider.UserId);
                    return query.Where(x => x.UserId != null && (owners.Contains(x.UserId.Value) || members.Contains(x.UserId.Value)));
                }

                case PushMessageTypeEnum.PushMessageType_EndUser:
                    // فقط مشتری‌های معمولی: نه ادمین/اپراتور، نه نماینده/کارمند کلینیک، نه فروشنده
                    return query.Where(x => x.UserId != null &&
                        x.User.RoleId == (long)RoleEnum.Customer &&
                        !providerUsers.Contains(x.UserId.Value) &&
                        !x.User.Stores.Any(s => s.Active && !s.Deleted));

                default:
                    // نوع ناشناخته: هیچ‌کس (fail-closed)؛ قبلاً همه را برمی‌گرداند
                    return query.Where(x => false);
            }
        }

        private async Task<PushSendResult> TrySendAsync(WebPushClient client, VapidDetails vapid, string payload, Entities.Entities.PushSubscription s)
        {
            try
            {
                var sub = new WebPush.PushSubscription(s.Endpoint, s.P256dh, s.Auth);
                await client.SendNotificationAsync(sub, payload, vapid);
                return PushSendResult.Success;
            }
            catch (WebPushException exception) when (
                exception.StatusCode == HttpStatusCode.Gone ||
                exception.StatusCode == HttpStatusCode.NotFound)
            {
                _logger.LogInformation(
                    "Removing expired push subscription {PushSubscriptionId}; endpoint returned {StatusCode}",
                    s.Id,
                    exception.StatusCode);
                return PushSendResult.Expired;
            }
            catch (WebPushException exception)
            {
                _logger.LogWarning(
                    exception,
                    "Broadcast web push delivery failed for subscription {PushSubscriptionId} with status {StatusCode}",
                    s.Id,
                    exception.StatusCode);
                return PushSendResult.TransientFailure;
            }
            catch (Exception exception)
            {
                _logger.LogWarning(exception, "Broadcast push delivery failed for subscription {PushSubscriptionId}", s.Id);
                return PushSendResult.TransientFailure;
            }
        }
    }
}
