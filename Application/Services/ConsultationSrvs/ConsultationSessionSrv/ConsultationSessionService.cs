using Application.Common.Dto.Result;
using Application.Common.Enumerable;
using Application.Common.Enumerable.Code;
using Application.Common.Helpers;
using Application.Services.CommonSrv.PushNotificationSrv.Iface;
using Application.Services.ConsultationSrvs.ConsultationOwnerSrv;
using Application.Services.ConsultationSrvs.ConsultationPurchaseSrv;
using Application.Services.ConsultationSrvs.ConsultationSessionSrv.Dto;
using Application.Services.ConsultationSrvs.ConsultationSessionSrv.Iface;
using Application.Services.Filing.PictureSrv.Dto;
using Entities.Entities;
using Microsoft.EntityFrameworkCore;
using Persistence.Interface;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Application.Services.ConsultationSrvs.ConsultationSessionSrv
{
    // شروع/ورود نماینده و پنجره‌ی زمانی مشاوره. طراحی: backend/Docs/ONLINE_CONSULTATION_PACKAGES_FA.md §۵.۳ و §۵.۵
    public class ConsultationSessionService : IConsultationSessionService
    {
        private const int CompleteBatchSize = 100;

        private readonly IDataBaseContext _context;
        private readonly IPushNotificationService _pushNotificationService;
        private readonly Application.Services.ConsultationSrvs.ConsultationNotificationSrv.Iface.IConsultationNotificationService _notifications;

        public ConsultationSessionService(IDataBaseContext context, IPushNotificationService pushNotificationService,
            Application.Services.ConsultationSrvs.ConsultationNotificationSrv.Iface.IConsultationNotificationService notifications)
        {
            _context = context;
            _pushNotificationService = pushNotificationService;
            _notifications = notifications;
        }

        // کلینیک‌هایی که کاربر نماینده‌ی مجازشان است: مالک، یا هر عضو فعال و تأییدشده‌ی تیم کلینیک (اپراتور/دکتر/…).
        // قبلاً فقط کسی که رویش «خدمت مشاوره آنلاین» (Assistance ۱۵) فعال بود حساب می‌شد؛ اپراتورهایی که این خدمت
        // رویشان فعال نیست هیچ‌وقت اجازه‌ی دیدن/شروع/تخصیص مشاوره را نداشتند (درخواست:
        // CONSULTATION_ASSIGN_TO_OPERATOR_REQUEST_FA.md). حالا عضویت ساده در تیم کلینیک کافی است.
        // (نمایندگی قدیمی، کلینیک مستقل و مربی مستقل هر سه؛ مالک یا عضو فعال و تأییدشده‌ی تیم)
        private Task<AgentOwnerIds> AgentOwnersAsync(long userId) => ConsultationOwners.OwnerIdsOfAgentAsync(_context, userId);

        // اعضای قابل‌تخصیص یک کلینیک (مالک + همه‌ی اعضای فعال و تأییدشده‌ی تیم)؛ هم برای ساخت assignableAgents
        // و هم برای اعتبارسنجی targetUserId در AssignAsync استفاده می‌شود تا دو جا رفتار متفاوت نداشته باشند.
        private Task<List<long>> AssignableUserIdsAsync(ConsultationOwner owner) => ConsultationOwners.AgentUserIdsAsync(_context, owner);

        private async Task<bool> IsOwnerAsync(long userId, ConsultationPurchase purchase)
        {
            var owner = ConsultationOwner.Of(purchase);
            return owner.HasValue && await ConsultationOwners.IsOwnerAsync(_context, userId, owner.Value);
        }

        public async Task<BaseResultDto<List<ConsultationPetProfileVDto>>> GetPetProfilesAsync(long agentUserId, long purchaseId)
        {
            try
            {
                var agentOwners = await AgentOwnersAsync(agentUserId);
                // فقط نماینده‌ی مجاز همان کلینیک/مربی/نمایندگی (مالک یا عضو تیم) این خرید را پیدا می‌کند
                var purchase = await agentOwners.Filter(_context.ConsultationPurchases.AsNoTracking())
                    .Where(s => s.Id == purchaseId)
                    .Select(s => new { s.Id, s.UserId, s.ClinicId })
                    .FirstOrDefaultAsync();
                if (purchase == null)
                    return new BaseResultDto<List<ConsultationPetProfileVDto>>(false, Resource.Notification.NothingFound, null);

                var list = await ConsultationPetProfiles.BuildAsync(_context, purchase.Id, purchase.UserId, includeMedical: purchase.ClinicId.HasValue, selectedPetsOnly: true);
                return new BaseResultDto<List<ConsultationPetProfileVDto>>(true, list);
            }
            catch (Exception ex)
            {
                return new BaseResultDto<List<ConsultationPetProfileVDto>>(false, ExceptionResultHelper.ToClientMessage(ex), null);
            }
        }

        public async Task<BaseResultDto<List<ConsultationAgentItemVDto>>> GetForAgentAsync(long agentUserId)
        {
            try
            {
                var now = DateTime.Now;
                var paid = (int)ConsultationPurchaseStatusEnum.Paid;
                var active = (int)ConsultationPurchaseStatusEnum.Active;
                var agentOwners = await AgentOwnersAsync(agentUserId);

                var rows = await agentOwners.Filter(_context.ConsultationPurchases.AsNoTracking())
                    .Where(s => s.Status == paid || s.Status == active)
                    .Include(s => s.User).ThenInclude(u => u.Picture)
                    .Include(s => s.Provider).ThenInclude(p => p.User)
                    .Include(s => s.Clinic)
                    .Include(s => s.Coach)
                    .OrderBy(s => s.Status == active ? 0 : 1)
                    .ThenBy(s => s.ScheduledStart ?? s.PaidDate)
                    .Take(100)
                    .ToListAsync();

                var owned = await ConsultationOwners.OwnedIdsAsync(_context, agentUserId);

                // مالک هر کلینیک: فهرست نمایندگان قابل تخصیص (مالک + همه‌ی اعضای فعال و تأییدشده‌ی تیم، از جمله اپراتورها)
                var assignable = new Dictionary<ConsultationOwner, List<ConsultationAssignableAgentVDto>>();
                foreach (var ownedOwner in owned.All().Where(o => rows.Any(r => ConsultationOwner.Of(r) == o)))
                {
                    var ids = await AssignableUserIdsAsync(ownedOwner);
                    assignable[ownedOwner] = (await _context.Users.AsNoTracking().Where(u => ids.Contains(u.Id)).ToListAsync())
                        .Select(u => new ConsultationAssignableAgentVDto { UserId = u.Id, FullName = $"{u.FirstName} {u.LastName}".Trim() }).ToList();
                }
                var agentIds = rows.Where(r => r.AgentUserId.HasValue).Select(r => r.AgentUserId.Value).Distinct().ToList();
                var agentNames = (await _context.Users.AsNoTracking().Where(u => agentIds.Contains(u.Id)).ToListAsync())
                    .ToDictionary(u => u.Id, u => $"{u.FirstName} {u.LastName}".Trim());

                // پت‌های انتخاب‌شده‌ی هر خرید (از ۲۰۲۶-۱۰-۲۷)؛ برای خریدهای قدیمی‌تر که پتی ندارند، همه‌ی پت‌های مشتری
                var purchaseIds = rows.Select(r => r.Id).ToList();
                var selectedPets = (await _context.ConsultationPurchasePets.AsNoTracking()
                        .Where(p => purchaseIds.Contains(p.ConsultationPurchaseId) && p.UserPet.UserId == p.ConsultationPurchase.UserId)
                        .Include(p => p.UserPet).ThenInclude(p => p.Pet)
                        .Include(p => p.UserPet).ThenInclude(p => p.Picture)
                        .ToListAsync())
                    .GroupBy(p => p.ConsultationPurchaseId)
                    .ToDictionary(g => g.Key, g => g.Select(p => new ConsultationCustomerPetVDto
                    {
                        UserPetId = p.UserPetId,
                        Name = p.UserPet?.Name,
                        PetName = p.UserPet?.Pet?.Name,
                        Picture = ToPictureVDto(p.UserPet?.Picture)
                    }).ToList());
                var list = rows.Select(s => new ConsultationAgentItemVDto
                {
                    Id = s.Id,
                    CanViewMedicalRecords = s.ClinicId.HasValue,
                    PurchaseCode = s.PurchaseCode,
                    ProviderId = s.ProviderId,
                    ClinicId = s.ClinicId,
                    CoachId = s.CoachId,
                    ProviderName = (s.Provider == null ? null : $"{s.Provider.User?.FirstName} {s.Provider.User?.LastName}".Trim()) ?? s.Clinic?.Name ?? s.Coach?.Name,
                    PackageName = s.PackageName,
                    ChannelId = s.ChannelId,
                    DurationMinutes = s.DurationMinutes,
                    Status = s.Status,
                    IsChatReservation = s.IsChatReservation,
                    ChatReservationRevision = s.ChatReservationRevision,
                    NeedsAdminAction = ConsultationPurchaseRules.NeedsAdminAction(s.IsChatReservation, s.Status, s.StartDeadline, now),
                    RequiresProviderFirstMessage = s.IsChatReservation && s.Status == paid,
                    PaidDate = s.PaidDate,
                    StartDeadline = s.StartDeadline,
                    ScheduledStart = s.ScheduledStart,
                    ScheduledEnd = s.ScheduledEnd,
                    StartDate = s.StartDate,
                    ExpireDate = s.ExpireDate,
                    OnlineSessionId = s.OnlineSessionId,
                    UserId = s.UserId,
                    UserFullName = $"{s.User?.FirstName} {s.User?.LastName}".Trim(),
                    UserMobile = s.User?.Mobile,
                    UserPicture = ToPictureVDto(s.User?.Picture),
                    AgentUserId = s.AgentUserId,
                    AgentName = s.AgentUserId.HasValue && agentNames.TryGetValue(s.AgentUserId.Value, out var an) ? an : null,
                    // تخصیص‌یافته به دیگری ⇒ فقط او یا مالک «شروع» را می‌بیند
                    CanStart = (s.IsChatReservation ? ConsultationPurchaseRules.CanStartChatReservation(s.Status, s.StartDeadline, now)
                               : ConsultationPurchaseRules.CanStart(s.Status, s.StartDeadline, now, s.ScheduledStart)) &&
                               (!s.AgentUserId.HasValue || s.AgentUserId == agentUserId || owned.Contains(s)),
                    CanAssign = owned.Contains(s) && (s.IsChatReservation ? ConsultationPurchaseRules.CanStartChatReservation(s.Status, s.StartDeadline, now)
                                : ConsultationPurchaseRules.CanStart(s.Status, s.StartDeadline, now)),
                    AssignableAgents = s.Status == paid && ConsultationOwner.Of(s) is { } rowOwner && assignable.TryGetValue(rowOwner, out var al) ? al : null,
                    CanEnter = ConsultationPurchaseRules.CanAgentEnter(s.Status, s.ExpireDate, now, s.AgentUserId, agentUserId, owned.Contains(s)),
                    HasSelectedPets = selectedPets.ContainsKey(s.Id),
                    CustomerPets = selectedPets.TryGetValue(s.Id, out var chosen) ? chosen
                        : new List<ConsultationCustomerPetVDto>(),
                    ServerNow = now
                }).ToList();

                return new BaseResultDto<List<ConsultationAgentItemVDto>>(true, list);
            }
            catch (Exception ex)
            {
                return new BaseResultDto<List<ConsultationAgentItemVDto>>(false, ExceptionResultHelper.ToClientMessage(ex), null);
            }
        }

        public async Task<BaseResultDto<ConsultationSessionInfoVDto>> StartAsync(long agentUserId, long purchaseId, ConsultationSessionStartDto dto = null)
        {
            try
            {
                // خواندن خرید و مجوزها نیز داخل تراکنش است تا انتقال/لغو/شروع همزمان بر داده قدیمی تکیه نکند.
                await using var transaction = _context.CurrentTransaction == null
                    ? await _context.BeginTransactionAsync(System.Data.IsolationLevel.Serializable)
                    : null;
                var purchase = await _context.ConsultationPurchases.AsNoTracking()
                    .Include(s => s.User)
                    .FirstOrDefaultAsync(s => s.Id == purchaseId);
                if (purchase == null)
                    return Fail(Resource.Notification.NothingFound);

                if (!(await AgentOwnersAsync(agentUserId)).Contains(purchase))
                    return Fail(Resource.Notification.AccessDenied);

                var firstMessage = dto?.FirstMessage?.Trim();
                if (purchase.IsChatReservation)
                {
                    if (agentUserId == purchase.UserId)
                        return Fail(Resource.Notification.AccessDenied);
                    if (string.IsNullOrWhiteSpace(firstMessage) || firstMessage.Length > 4000)
                        return Fail(Resource.Notification.ResourceManager.GetString("ConsultationFirstMessageRequired"));
                    if (dto?.ChatReservationRevision != purchase.ChatReservationRevision)
                        return Fail(Resource.Notification.ResourceManager.GetString("ConsultationReservationChanged"));
                }

                // تخصیص‌یافته به نماینده‌ی دیگر: فقط او یا مالک می‌تواند شروع کند
                if (purchase.Status == (int)ConsultationPurchaseStatusEnum.Paid && purchase.AgentUserId.HasValue &&
                    purchase.AgentUserId != agentUserId && !await IsOwnerAsync(agentUserId, purchase))
                    return Fail(Resource.Notification.AccessDenied);

                var now = DateTime.Now;
                if (purchase.Status == (int)ConsultationPurchaseStatusEnum.Active)
                    return Fail(Resource.Notification.ConsultationAlreadyStarted);
                if (purchase.Status != (int)ConsultationPurchaseStatusEnum.Paid)
                    return Fail(Resource.Notification.InvalidData);
                if (!(purchase.IsChatReservation ? ConsultationPurchaseRules.CanStartChatReservation(purchase.Status, purchase.StartDeadline, now)
                    : ConsultationPurchaseRules.CanStart(purchase.Status, purchase.StartDeadline, now)))
                    return Fail(Resource.Notification.ConsultationStartDeadlinePassed);
                // رزرو ساعت‌دار: قبل از ۱۰ دقیقه مانده به ساعت رزرو شروع نمی‌شود (کاربر هنوز منتظر ساعت خودش است)
                if (!Application.Services.ConsultationSrvs.ConsultationBookingSrv.ConsultationBookingRules.IsStartAllowed(purchase.ScheduledStart, now))
                    return Fail(Resource.Notification.ConsultationBookingTooEarly);

                var expire = ConsultationPurchaseRules.ComputeExpireDate(now, purchase.DurationMinutes);

                // تراکنش یکپارچه: جلسه‌ی آنلاین + گذار اتمی خرید. اگر همزمان نماینده‌ی دیگری یا لغو کاربر برنده شد، هیچ جلسه‌ای باقی نمی‌ماند.
                var session = new OnlineSession
                {
                    InitiatorUserId = agentUserId,
                    TargetUserId = purchase.UserId,
                    ChannelId = purchase.ChannelId,
                    CreateDate = now,
                    ExpireDate = expire,
                    ConsultationPurchaseId = purchase.Id
                };
                await _context.OnlineSessions.AddAsync(session);
                await _context.SaveChangesAsync();

                if (purchase.IsChatReservation)
                {
                    await _context.OnlineSessionMessages.AddAsync(new OnlineSessionMessage
                    {
                        OnlineSessionId = session.Id,
                        SenderUserId = agentUserId,
                        Content = firstMessage,
                        CreateDate = now
                    });
                    await _context.SaveChangesAsync();
                }

                var paid = (int)ConsultationPurchaseStatusEnum.Paid;
                var affected = await _context.ConsultationPurchases
                    .Where(s => s.Id == purchase.Id && s.Status == paid && s.ChatReservationRevision == purchase.ChatReservationRevision &&
                        (s.IsChatReservation ? s.StartDeadline > now : s.StartDeadline == null || s.StartDeadline >= now))
                    .ExecuteUpdateAsync(setters => setters
                        .SetProperty(s => s.Status, (int)ConsultationPurchaseStatusEnum.Active)
                        .SetProperty(s => s.AgentUserId, (long?)agentUserId)
                        .SetProperty(s => s.StartDate, (DateTime?)now)
                        .SetProperty(s => s.ExpireDate, (DateTime?)expire)
                        .SetProperty(s => s.OnlineSessionId, (long?)session.Id));
                if (affected == 0)
                    return Fail(Resource.Notification.ConsultationAlreadyStarted); // dispose ⇒ rollback جلسه‌ی ساخته‌شده

                if (transaction != null)
                    await transaction.CommitAsync();

                await NotifyUserAsync(purchase, agentUserId, session.Id);
                try { await _notifications.NotifyTakenByColleagueAsync(purchase.Id, agentUserId); } catch { /* best-effort */ }

                return new BaseResultDto<ConsultationSessionInfoVDto>(true, ToInfo(purchase, session.Id, now, expire, now));
            }
            catch (Exception ex)
            {
                return new BaseResultDto<ConsultationSessionInfoVDto>(false, ExceptionResultHelper.ToClientMessage(ex), null);
            }
        }

        private static BaseResultDto<bool> FailBool(string message) =>
            new BaseResultDto<bool>(false, new List<System.Tuple<string, string>> { System.Tuple.Create(string.Empty, message) }, false);

        public async Task<BaseResultDto<bool>> AssignAsync(long ownerUserId, long purchaseId, long? targetUserId)
        {
            try
            {
                var purchase = await _context.ConsultationPurchases.AsNoTracking().FirstOrDefaultAsync(s => s.Id == purchaseId);
                if (purchase == null)
                    return FailBool(Resource.Notification.NothingFound);
                if (!await IsOwnerAsync(ownerUserId, purchase))
                    return FailBool(Resource.Notification.AccessDenied);

                var now = DateTime.Now;
                if (!(purchase.IsChatReservation ? ConsultationPurchaseRules.CanStartChatReservation(purchase.Status, purchase.StartDeadline, now)
                    : ConsultationPurchaseRules.CanStart(purchase.Status, purchase.StartDeadline, now)))
                    return FailBool(Resource.Notification.PleaseChangeTheStatus);

                if (targetUserId.HasValue)
                {
                    var assignableIds = await AssignableUserIdsAsync(ConsultationOwner.Of(purchase).Value);
                    if (!assignableIds.Contains(targetUserId.Value))
                        return FailBool(Resource.Notification.InvalidData);
                }

                var paid = (int)ConsultationPurchaseStatusEnum.Paid;
                var affected = await _context.ConsultationPurchases
                    .Where(s => s.Id == purchaseId && s.Status == paid && s.ChatReservationRevision == purchase.ChatReservationRevision &&
                        (!s.IsChatReservation || s.StartDeadline > now))
                    .ExecuteUpdateAsync(setters => setters.SetProperty(s => s.AgentUserId, targetUserId));
                if (affected == 0)
                    return FailBool(Resource.Notification.ConsultationAlreadyStarted);

                if (targetUserId.HasValue && targetUserId.Value != ownerUserId)
                {
                    try { await _notifications.NotifyAssignedAsync(purchaseId, targetUserId.Value); } catch { /* best-effort */ }
                }
                return new BaseResultDto<bool>(true, true);
            }
            catch (Exception ex)
            {
                return new BaseResultDto<bool>(false, ExceptionResultHelper.ToClientMessage(ex), false);
            }
        }

        public async Task<BaseResultDto<ConsultationSessionInfoVDto>> EnterAsync(long agentUserId, long purchaseId)
        {
            try
            {
                var purchase = await _context.ConsultationPurchases.AsNoTracking()
                    .Include(s => s.User)
                    .FirstOrDefaultAsync(s => s.Id == purchaseId);
                if (purchase == null || !purchase.OnlineSessionId.HasValue)
                    return Fail(Resource.Notification.NothingFound);

                var now = DateTime.Now;
                var isOwner = await IsOwnerAsync(agentUserId, purchase);
                if (purchase.AgentUserId != agentUserId && !isOwner)
                    return Fail(Resource.Notification.AccessDenied);
                if (!ConsultationPurchaseRules.IsWindowOpen(purchase.Status, purchase.ExpireDate, now))
                    return Fail(Resource.Notification.ConsultationWindowEnded);

                return new BaseResultDto<ConsultationSessionInfoVDto>(true,
                    ToInfo(purchase, purchase.OnlineSessionId.Value, purchase.StartDate ?? now, purchase.ExpireDate.Value, now));
            }
            catch (Exception ex)
            {
                return new BaseResultDto<ConsultationSessionInfoVDto>(false, ExceptionResultHelper.ToClientMessage(ex), null);
            }
        }

        public async Task<BaseResultDto<ConsultationSessionInfoVDto>> CompleteAsync(long agentUserId, long purchaseId)
        {
            try
            {
                var purchase = await _context.ConsultationPurchases.AsNoTracking()
                    .Include(s => s.User)
                    .FirstOrDefaultAsync(s => s.Id == purchaseId);
                if (purchase == null || !purchase.OnlineSessionId.HasValue)
                    return Fail(Resource.Notification.NothingFound);

                var isOwner = await IsOwnerAsync(agentUserId, purchase);
                if (purchase.AgentUserId != agentUserId && !isOwner)
                    return Fail(Resource.Notification.AccessDenied);

                // فقط مشاوره‌ی «در جریان»؛ گذار اتمی تا اگر همزمان job پایان پنجره اجرا شد دوبار تکمیل نشود
                var active = (int)ConsultationPurchaseStatusEnum.Active;
                var now = DateTime.Now;
                var affected = await _context.ConsultationPurchases
                    .Where(s => s.Id == purchaseId && s.Status == active)
                    .ExecuteUpdateAsync(setters => setters.SetProperty(s => s.Status, (int)ConsultationPurchaseStatusEnum.Completed));
                if (affected == 0)
                    return Fail(Resource.Notification.PleaseChangeTheStatus);

                await _context.OnlineSessions
                    .Where(s => s.Id == purchase.OnlineSessionId.Value && s.EndDate == null)
                    .ExecuteUpdateAsync(setters => setters.SetProperty(s => s.EndDate, (DateTime?)now));

                return new BaseResultDto<ConsultationSessionInfoVDto>(true,
                    ToInfo(purchase, purchase.OnlineSessionId.Value, purchase.StartDate ?? now, purchase.ExpireDate ?? now, now));
            }
            catch (Exception ex)
            {
                return new BaseResultDto<ConsultationSessionInfoVDto>(false, ExceptionResultHelper.ToClientMessage(ex), null);
            }
        }

        public async Task<BaseResultDto<List<ConsultationActiveWindowVDto>>> GetActiveWindowsAsync(long userId)
        {
            try
            {
                var now = DateTime.Now;
                var active = (int)ConsultationPurchaseStatusEnum.Active;
                var rows = await _context.ConsultationPurchases.AsNoTracking()
                    .Where(s => s.UserId == userId && s.Status == active && s.OnlineSessionId != null && s.ExpireDate > now)
                    .Include(s => s.Provider).ThenInclude(p => p.User)
                    .Include(s => s.Clinic)
                    .Include(s => s.Coach)
                    .Include(s => s.AgentUser)
                    .OrderBy(s => s.ExpireDate)
                    .Take(10)
                    .ToListAsync();

                var list = rows.Select(s => new ConsultationActiveWindowVDto
                {
                    PurchaseId = s.Id,
                    OnlineSessionId = s.OnlineSessionId.Value,
                    PackageName = s.PackageName,
                    ChannelId = s.ChannelId,
                    DurationMinutes = s.DurationMinutes,
                    StartDate = s.StartDate ?? now,
                    ExpireDate = s.ExpireDate.Value,
                    ServerNow = now,
                    ProviderName = (s.Provider == null ? null : $"{s.Provider.User?.FirstName} {s.Provider.User?.LastName}".Trim()) ?? s.Clinic?.Name ?? s.Coach?.Name,
                    AgentFullName = $"{s.AgentUser?.FirstName} {s.AgentUser?.LastName}".Trim()
                }).ToList();

                return new BaseResultDto<List<ConsultationActiveWindowVDto>>(true, list);
            }
            catch (Exception ex)
            {
                return new BaseResultDto<List<ConsultationActiveWindowVDto>>(false, ExceptionResultHelper.ToClientMessage(ex), null);
            }
        }

        public async Task<int> CompleteExpiredAsync()
        {
            var now = DateTime.Now;
            var active = (int)ConsultationPurchaseStatusEnum.Active;
            var due = await _context.ConsultationPurchases.AsNoTracking()
                .Where(s => s.Status == active && s.ExpireDate != null && s.ExpireDate <= now)
                .OrderBy(s => s.Id)
                .Select(s => new { s.Id, s.OnlineSessionId })
                .Take(CompleteBatchSize)
                .ToListAsync();

            var completed = 0;
            foreach (var item in due)
            {
                try
                {
                    var affected = await _context.ConsultationPurchases
                        .Where(s => s.Id == item.Id && s.Status == active)
                        .ExecuteUpdateAsync(setters => setters.SetProperty(s => s.Status, (int)ConsultationPurchaseStatusEnum.Completed));
                    if (affected == 0)
                        continue;

                    // بستن جلسه‌ی آنلاین: دیگر پیامی ارسال/تماسی برقرار نمی‌شود (خواندن تاریخچه‌ی چت باز می‌ماند)
                    if (item.OnlineSessionId.HasValue)
                    {
                        await _context.OnlineSessions
                            .Where(s => s.Id == item.OnlineSessionId.Value && s.EndDate == null)
                            .ExecuteUpdateAsync(setters => setters.SetProperty(s => s.EndDate, (DateTime?)now));
                    }
                    completed++;
                }
                catch
                {
                    // خطا روی یک خرید بقیه را متوقف نکند؛ اجرای بعدی دوباره تلاش می‌کند
                }
            }
            return completed;
        }

        // خبر شروع به کاربر: چت ⇒ دعوت به گفتگو، تلفنی ⇒ اطلاع تماس؛ تماس صوتی/تصویری با اتصال نماینده به هاب زنگ می‌خورد
        private async Task NotifyUserAsync(ConsultationPurchase purchase, long agentUserId, long sessionId)
        {
            try
            {
                var agent = await _context.Users.AsNoTracking().FirstOrDefaultAsync(s => s.Id == agentUserId);
                var agentName = $"{agent?.FirstName} {agent?.LastName}".Trim();
                if (purchase.ChannelId == (int)OnlineSessionChannelEnum.Chat)
                    await _pushNotificationService.SendPushAsync(PushTypeEnum.PushOnlineSessionChatInvite, purchase.UserId, agentName, sessionId.ToString());
                else if (purchase.ChannelId == (int)OnlineSessionChannelEnum.Phone)
                    await _pushNotificationService.SendPushAsync(PushTypeEnum.PushOnlineSessionPhoneCallStarted, purchase.UserId, agentName, sessionId.ToString());
            }
            catch
            {
                // نتیجه‌ی اعلان نباید شروع مشاوره را خراب کند
            }
        }

        private static BaseResultDto<ConsultationSessionInfoVDto> Fail(string message) =>
            new BaseResultDto<ConsultationSessionInfoVDto>(false, message, null);

        private static ConsultationSessionInfoVDto ToInfo(ConsultationPurchase purchase, long sessionId, DateTime start, DateTime expire, DateTime now) => new()
        {
            PurchaseId = purchase.Id,
            CanViewMedicalRecords = purchase.ClinicId.HasValue,
            OnlineSessionId = sessionId,
            ChannelId = purchase.ChannelId,
            StartDate = start,
            ExpireDate = expire,
            ServerNow = now,
            UserId = purchase.UserId,
            UserFullName = $"{purchase.User?.FirstName} {purchase.User?.LastName}".Trim(),
            UserMobile = purchase.User?.Mobile
        };

        private static PictureVDto ToPictureVDto(Entities.Entities.Picture picture) => picture == null ? null : new PictureVDto
        {
            UpdateDate = picture.UpdateDate, Id = picture.Id,
            BaseUrl = picture.Url,
            Url = picture.Url + "/" + picture.Name,
            OrginalName = picture.OrginalName,
            GuidName = picture.GuidName,
            Extension = picture.Extension
        };
    }
}
