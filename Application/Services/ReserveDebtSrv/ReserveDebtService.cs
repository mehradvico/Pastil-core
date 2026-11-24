using Application.Common.Dto.Result;
using Application.Common.Enumerable.Code;
using Application.Common.Helpers;
using Application.Services.CommonSrv.PushNotificationSrv.Iface;
using Application.Services.ProductSrvs.WalletSrv.Dto;
using Application.Services.ProductSrvs.WalletSrv.IFace;
using Entities.Entities.CommonField;
using Microsoft.EntityFrameworkCore;
using Persistence.Interface;
using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Threading.Tasks;

namespace Application.Services.ReserveDebtSrv
{
    public class ReserveDebtItemDto
    {
        public long ReserveId { get; set; }
        /// <summary>ReserveDebtKindEnum: ۰ همراه (قدیمی)، ۱ مربی، ۲ کلینیک، ۳ آرایشگاه؛ موقع پرداخت همراه ReserveId برگردانده شود.</summary>
        public int Kind { get; set; }
        public string ReserveCode { get; set; }
        public string ProviderName { get; set; }
        public string AssistanceName { get; set; }
        public double Amount { get; set; }
        public DateTime UnpaidDate { get; set; }
        public DateTime DueDate { get; set; }
        public int DaysLeft { get; set; }
        public bool Overdue { get; set; }
    }

    public class ReserveDebtSummaryDto
    {
        public List<ReserveDebtItemDto> Items { get; set; } = new();
        public double TotalAmount { get; set; }
        // true = کاربر رزرو/خرید جدید نمی‌تواند انجام دهد
        public bool Locked { get; set; }
        public double WalletBalance { get; set; }
    }

    public class ReserveDebtPayDto { public long ReserveId { get; set; } public int Kind { get; set; } }
    public class ReserveDebtMarkPaidDto { public long ReserveId { get; set; } public int Kind { get; set; } }

    public interface IReserveDebtService
    {
        Task<BaseResultDto<ReserveDebtSummaryDto>> GetMyDebtsAsync(long userId);
        Task<BaseResultDto> PayFromWalletAsync(long userId, long reserveId, ReserveDebtKindEnum kind);
        Task<BaseResultDto> MarkPaidByClinicAsync(long ownerUserId, long reserveId, ReserveDebtKindEnum kind);

        // ادمین: صفر کردن بدهی (یک رزرو یا همه‌ی بدهی‌های باز یک کاربر)؛ بدون تغییر در کیف پول و حسابداری
        Task<BaseResultDto> WriteOffAsync(long reserveId, ReserveDebtKindEnum kind);
        Task<BaseResultDto> WriteOffAllForUserAsync(long userId);

        // کسر خودکار از کیف پول: بدهی‌های باز یک کاربر را از قدیمی‌ترین شروع می‌کند و تا جایی که کیف پول کافی است می‌پردازد.
        // تعداد بدهی‌های پرداخت‌شده را برمی‌گرداند. بعد از ثبت بدهی (بلافاصله) و در job دوره‌ای صدا زده می‌شود.
        Task<int> CollectForUserAsync(long userId);

        // job: کسر خودکار برای همه‌ی کاربرانِ دارای بدهی باز؛ تعداد بدهی‌های پرداخت‌شده را برمی‌گرداند
        Task<int> AutoCollectAsync();

        // job: یادآوری روزی ۳ بار به کاربرانی که بدهی باز دارند و کیف پولشان کافی نیست؛ تعداد کاربران اعلان‌شده را برمی‌گرداند
        Task<int> SendDebtRemindersAsync();
    }

    public class ReserveDebtService : IReserveDebtService
    {
        private readonly IDataBaseContext _context;
        private readonly IWalletService _walletService;
        private readonly IPushNotificationService _push;
        private const int UserBatchSize = 200;

        public ReserveDebtService(IDataBaseContext context, IWalletService walletService, IPushNotificationService push)
        {
            _context = context;
            _walletService = walletService;
            _push = push;
        }

        public async Task<BaseResultDto<ReserveDebtSummaryDto>> GetMyDebtsAsync(long userId)
        {
            try
            {
                var now = DateTime.Now;
                var all = (await VenueDebtRowsAsync(userId)).OrderBy(r => r.Date).ThenBy(r => r.Kind).ThenBy(r => r.Id);
                var items = all.Select(r => new ReserveDebtItemDto
                {
                    ReserveId = r.Id, Kind = (int)r.Kind, ReserveCode = r.ReserveCode, ProviderName = r.Provider, AssistanceName = r.Assistance,
                    Amount = r.Amount, UnpaidDate = r.Date,
                    DueDate = ReserveDebtRules.DueDate(r.Date),
                    DaysLeft = ReserveDebtRules.DaysLeft(r.Date, now),
                    Overdue = now >= ReserveDebtRules.DueDate(r.Date)
                }).ToList();

                var balance = await _walletService.GetAmountValueAsync(userId);
                return new BaseResultDto<ReserveDebtSummaryDto>(true, new ReserveDebtSummaryDto
                {
                    Items = items,
                    TotalAmount = items.Sum(x => x.Amount),
                    Locked = items.Any(x => x.Overdue),
                    WalletBalance = balance
                });
            }
            catch (Exception ex)
            {
                return new BaseResultDto<ReserveDebtSummaryDto>(false, ExceptionResultHelper.ToClientMessage(ex), null);
            }
        }

        // پرداخت بدهی از کیف پول (اگر کم بود، کاربر اول کیف پول را از درگاه شارژ می‌کند)
        public async Task<BaseResultDto> PayFromWalletAsync(long userId, long reserveId, ReserveDebtKindEnum kind)
        {
            switch (kind)
            {
                case ReserveDebtKindEnum.Coach:
                    return await PayVenueFromWalletAsync(_context.CoachReserves, userId, reserveId,
                        Application.Services.ProductSrvs.WalletSrv.WalletDescriptionRules.CoachDebtName(reserveId), w => w.CoachReserveId = reserveId);
                case ReserveDebtKindEnum.Clinic:
                    return await PayVenueFromWalletAsync(_context.ClinicReserves, userId, reserveId,
                        Application.Services.ProductSrvs.WalletSrv.WalletDescriptionRules.ClinicDebtName(reserveId), w => w.ClinicReserveId = reserveId);
                case ReserveDebtKindEnum.Groomer:
                    return await PayVenueFromWalletAsync(_context.GroomerReserves, userId, reserveId,
                        Application.Services.ProductSrvs.WalletSrv.WalletDescriptionRules.GroomerDebtName(reserveId), w => w.GroomerReserveId = reserveId);
                case ReserveDebtKindEnum.Pansion:
                    return await PayVenueFromWalletAsync(_context.PansionReserves, userId, reserveId,
                        $"PansionReserveDebt:{reserveId}", w => w.PansionReserveId = reserveId);
                case ReserveDebtKindEnum.School:
                    return await PayVenueFromWalletAsync(_context.SchoolReserves, userId, reserveId,
                        $"SchoolReserveDebt:{reserveId}", w => w.SchoolReserveId = reserveId);
                default:
                    return new BaseResultDto(false, Resource.Notification.UnpaidDebtNotFound);
            }

        }

        // همان پرداخت بالا برای رزرو مربی/کلینیک/آرایشگاه: گذار اتمی، کسر از کیف پول، و (تا قبل از تسویه) افزودن به سهم ارائه‌دهنده/سایت
        private async Task<BaseResultDto> PayVenueFromWalletAsync<T>(DbSet<T> set, long userId, long reserveId, string ledgerName, Action<WalletDto> link)
            where T : class, IVenueCompletableReserve
        {
            try
            {
                await using var tx = await _context.BeginTransactionAsync(IsolationLevel.Serializable);

                var reserve = await VenueReserveDebtQueries.Open(set.AsNoTracking())
                    .Where(r => r.Id == reserveId && r.BookerId == userId)
                    .Select(r => new { r.Id, r.DebtAmount, r.Permitted, r.CommissionPercent, r.FinalCommissionApplied })
                    .FirstOrDefaultAsync();
                if (reserve == null)
                    return new BaseResultDto(false, Resource.Notification.UnpaidDebtNotFound);

                var balance = await _walletService.GetAmountValueAsync(userId);
                if (!ReserveDebtRules.WalletCovers(balance, reserve.DebtAmount))
                    return new BaseResultDto(false, Resource.Notification.UnpaidDebtWalletInsufficient);

                var marked = await VenueReserveDebtQueries.Open(set)
                    .Where(r => r.Id == reserveId)
                    .ExecuteUpdateAsync(s => s
                        .SetProperty(r => r.DebtPaidDate, (DateTime?)DateTime.Now)
                        .SetProperty(r => r.DebtPaidByWallet, true));
                if (marked == 0)
                    return new BaseResultDto(false, Resource.Notification.UnpaidDebtNotFound);

                var wallet = new WalletDto { Name = ledgerName, Amount = reserve.DebtAmount, IsIncrease = false, UserId = userId, Painding = false };
                link(wallet);
                var debit = await _walletService.InsertAsyncDto(wallet);
                if (!debit.IsSuccess)
                {
                    await tx.RollbackAsync();
                    return new BaseResultDto(false, Resource.Notification.OperationFailed);
                }

                // کمیسیون فقط روی پولی که از پاستیل عبور کرده (با همان درصد اسنپ‌شاتِ رزرو)
                if (!reserve.Permitted)
                {
                    var site = reserve.FinalCommissionApplied ? 0 : ReserveDebtRules.SiteShareOf(reserve.DebtAmount, reserve.CommissionPercent);
                    var provider = reserve.DebtAmount - site;
                    const string providerColumn = "ProviderShare";
                    await set.Where(r => r.Id == reserveId && !r.Permitted)
                        .ExecuteUpdateAsync(s => s.SetProperty(r => r.SiteShare, r => r.SiteShare + site)
                            .SetProperty(r => EF.Property<double>(r, providerColumn), r => EF.Property<double>(r, providerColumn) + provider));
                }

                await tx.CommitAsync();
                return new BaseResultDto(true, Resource.Notification.Success);
            }
            catch (Exception ex)
            {
                return new BaseResultDto(false, ExceptionResultHelper.ToClientMessage(ex));
            }
        }

        private sealed record DebtRow(ReserveDebtKindEnum Kind, long Id, string ReserveCode, string Provider, string Assistance, double Amount, DateTime Date);

        // بدهی‌های باز رزرو مربی/کلینیک/آرایشگاه یک کاربر
        private async Task<List<DebtRow>> VenueDebtRowsAsync(long userId)
        {
            var rows = new List<DebtRow>();
            rows.AddRange(await VenueReserveDebtQueries.Open(_context.CoachReserves.AsNoTracking()).Where(r => r.BookerId == userId)
                .Select(r => new DebtRow(ReserveDebtKindEnum.Coach, r.Id, r.ReserveCode, r.Coach.Name, r.CoachService.Assistance.Name, r.DebtAmount, r.DoneDate.Value)).ToListAsync());
            rows.AddRange(await VenueReserveDebtQueries.Open(_context.ClinicReserves.AsNoTracking()).Where(r => r.BookerId == userId)
                .Select(r => new DebtRow(ReserveDebtKindEnum.Clinic, r.Id, r.ReserveCode, r.Clinic.Name, r.ClinicService.Assistance.Name, r.DebtAmount, r.DoneDate.Value)).ToListAsync());
            rows.AddRange(await VenueReserveDebtQueries.Open(_context.GroomerReserves.AsNoTracking()).Where(r => r.BookerId == userId)
                .Select(r => new DebtRow(ReserveDebtKindEnum.Groomer, r.Id, r.ReserveCode, r.Groomer.Name, r.GroomerService.Assistance.Name, r.DebtAmount, r.DoneDate.Value)).ToListAsync());
            rows.AddRange(await VenueReserveDebtQueries.Open(_context.PansionReserves.AsNoTracking()).Where(r => r.BookerId == userId)
                .Select(r => new DebtRow(ReserveDebtKindEnum.Pansion, r.Id, r.ReserveCode, r.Pansion.Name, "پانسیون", r.DebtAmount, r.DoneDate.Value)).ToListAsync());
            rows.AddRange(await VenueReserveDebtQueries.Open(_context.SchoolReserves.AsNoTracking()).Where(r => r.BookerId == userId)
                .Select(r => new DebtRow(ReserveDebtKindEnum.School, r.Id, r.ReserveCode, r.SchoolCourse.School.Name, r.SchoolCourse.Name, r.DebtAmount, r.DoneDate.Value)).ToListAsync());
            return rows;
        }

        // کاربران دارای بدهی باز در هر چهار نوع رزرو (برای job کسر خودکار و یادآوری)
        private async Task<List<long>> DebtorIdsAsync()
        {
            var ids = new List<long>();
            ids.AddRange(await VenueReserveDebtQueries.Open(_context.CoachReserves.AsNoTracking()).Select(r => r.BookerId).Distinct().Take(1000).ToListAsync());
            ids.AddRange(await VenueReserveDebtQueries.Open(_context.ClinicReserves.AsNoTracking()).Select(r => r.BookerId).Distinct().Take(1000).ToListAsync());
            ids.AddRange(await VenueReserveDebtQueries.Open(_context.GroomerReserves.AsNoTracking()).Select(r => r.BookerId).Distinct().Take(1000).ToListAsync());
            ids.AddRange(await VenueReserveDebtQueries.Open(_context.PansionReserves).Select(r => r.BookerId).Distinct().Take(1000).ToListAsync());
            ids.AddRange(await VenueReserveDebtQueries.Open(_context.SchoolReserves).Select(r => r.BookerId).Distinct().Take(1000).ToListAsync());
            return ids.Distinct().OrderBy(id => id).Take(1000).ToList();
        }

        private static readonly System.Globalization.CultureInfo Persian = new("fa");

        public async Task<int> CollectForUserAsync(long userId)
        {
            if (userId <= 0)
                return 0;

            var debts = (await VenueDebtRowsAsync(userId)).OrderBy(r => r.Date).ThenBy(r => r.Kind).ThenBy(r => r.Id).ToList();

            var collected = 0;
            foreach (var debt in debts)
            {
                // از قدیمی‌ترین شروع می‌کنیم؛ به محض اینکه کیف پول یک بدهی را پوشش نداد می‌ایستیم (ترتیب پرداخت حفظ می‌شود)
                var balance = await _walletService.GetAmountValueAsync(userId);
                if (!ReserveDebtRules.WalletCovers(balance, debt.Amount))
                    break;

                var paid = await PayFromWalletAsync(userId, debt.Id, debt.Kind);
                if (!paid.IsSuccess)
                    break;

                collected++;
                await SendOnceAsync(PushTypeEnum.PushReserveDebtCollected, userId, ReserveDebtRules.CollectedKey(debt.Id, debt.Kind),
                    FormatAmount(debt.Amount), debt.Provider);
            }
            return collected;
        }

        public async Task<int> AutoCollectAsync()
        {
            var userIds = await DebtorIdsAsync();
            var collected = 0;
            foreach (var userId in userIds)
            {
                try { collected += await CollectForUserAsync(userId); }
                catch { /* خطا روی یک کاربر بقیه را متوقف نکند؛ اجرای بعدی دوباره تلاش می‌کند */ }
            }
            return collected;
        }

        public async Task<int> SendDebtRemindersAsync()
        {
            var now = DateTime.Now;
            var slot = ReserveDebtRules.CurrentReminderSlot(now);
            if (!slot.HasValue)
                return 0;

            var key = ReserveDebtRules.ReminderKey(now, slot.Value);
            var typeId = (long)PushTypeEnum.PushReserveDebtReminder;
            var userIds = await DebtorIdsAsync();

            var notified = 0;
            foreach (var userId in userIds)
            {
                try
                {
                    var already = await _context.PushNotifications.AsNoTracking()
                        .AnyAsync(n => n.UserId == userId && n.Token2 == key && n.PushPattern.PushTypeId == typeId);
                    if (already)
                        continue;

                    // یک بار دیگر کسر خودکار را امتحان می‌کنیم (شاید کیف پول تازه شارژ شده)؛ اگر همه‌ی بدهی پرداخت شد، پوشی نمی‌رود
                    await CollectForUserAsync(userId);
                    var remaining = (await VenueDebtRowsAsync(userId)).Sum(r => r.Amount);
                    if (remaining <= 0)
                        continue;

                    await _push.SendPushAsync(PushTypeEnum.PushReserveDebtReminder, userId, token1: FormatAmount(remaining), token2: key);
                    notified++;
                }
                catch { /* اجرای بعدی (۱۵ دقیقه بعد، همان بازه) دوباره تلاش می‌کند */ }
            }
            return notified;
        }

        // هر (کاربر، نوع، کلید) فقط یک‌بار پوش می‌گیرد: token2 همیشه کلید یکتاست
        private async Task SendOnceAsync(PushTypeEnum type, long userId, string key, string token1, string token3 = null)
        {
            try
            {
                var typeId = (long)type;
                var already = await _context.PushNotifications.AsNoTracking()
                    .AnyAsync(n => n.UserId == userId && n.Token2 == key && n.PushPattern.PushTypeId == typeId);
                if (!already)
                    await _push.SendPushAsync(type, userId, token1: token1, token2: key, token3: token3);
            }
            catch { /* اعلان نباید روی پرداخت اثر بگذارد */ }
        }

        private static string FormatAmount(double amount) => Math.Round(amount).ToString("N0", Persian);

        // کلینیک تأیید می‌کند مبلغ را مستقیم از کاربر گرفته است (بدهی بسته می‌شود، بدون تغییر در حسابداری پاستیل)
        public async Task<BaseResultDto> MarkPaidByClinicAsync(long ownerUserId, long reserveId, ReserveDebtKindEnum kind)
        {

                // مالک یا پرسنلِ همان رزرو تأیید می‌کند مبلغ را مستقیم گرفته
                var allowed = kind switch
                {
                    ReserveDebtKindEnum.Coach => await _context.CoachReserves.AsNoTracking().AnyAsync(r => r.Id == reserveId && (r.Coach.OwnerId == ownerUserId || r.AssigneeUserId == ownerUserId)),
                    ReserveDebtKindEnum.Clinic => await _context.ClinicReserves.AsNoTracking().AnyAsync(r => r.Id == reserveId && (r.Clinic.OwnerId == ownerUserId || r.AssigneeUserId == ownerUserId)),
                    ReserveDebtKindEnum.Groomer => await _context.GroomerReserves.AsNoTracking().AnyAsync(r => r.Id == reserveId && (r.Groomer.OwnerId == ownerUserId || r.AssigneeUserId == ownerUserId)),
                    ReserveDebtKindEnum.Pansion => await Application.Services.PansionSrvs.PansionOwnershipSrv.PansionOwnershipService.OwnedPansionIds(_context, ownerUserId, false)
                        .AnyAsync(id => _context.PansionReserves.Any(r => r.Id == reserveId && r.PansionId == id)),
                    ReserveDebtKindEnum.School => (await new Application.Services.SchoolSrvs.SchoolOwnershipSrv.SchoolOwnershipService(_context)
                        .SchoolOfReserveAsync(reserveId, ownerUserId, false)).HasValue,
                    _ => false,
                };
                return allowed ? await CloseVenueDebtAsync(kind, reserveId) : new BaseResultDto(false, Resource.Notification.UnpaidDebtNotFound);

        }

        public Task<BaseResultDto> WriteOffAsync(long reserveId, ReserveDebtKindEnum kind) => CloseVenueDebtAsync(kind, reserveId);

        public async Task<BaseResultDto> WriteOffAllForUserAsync(long userId)
        {
            try
            {
                var marked = await CloseVenueDebtsAsync(_context.CoachReserves, r => r.BookerId == userId)
                          + await CloseVenueDebtsAsync(_context.ClinicReserves, r => r.BookerId == userId)
                          + await CloseVenueDebtsAsync(_context.GroomerReserves, r => r.BookerId == userId)
                          + await CloseVenueDebtsAsync(_context.PansionReserves, r => r.BookerId == userId)
                          + await CloseVenueDebtsAsync(_context.SchoolReserves, r => r.BookerId == userId);
                return marked == 0
                    ? new BaseResultDto(false, Resource.Notification.UnpaidDebtNotFound)
                    : new BaseResultDto(true, Resource.Notification.Success);
            }
            catch (Exception ex)
            {
                return new BaseResultDto(false, ExceptionResultHelper.ToClientMessage(ex));
            }
        }

        // بستن بدهی بدون تغییر در کیف پول و حسابداری (دریافت مستقیم ارائه‌دهنده / صفر کردن ادمین)
        private async Task<BaseResultDto> CloseVenueDebtAsync(ReserveDebtKindEnum kind, long reserveId)
        {
            try
            {
                var marked = kind switch
                {
                    ReserveDebtKindEnum.Coach => await CloseVenueDebtsAsync(_context.CoachReserves, r => r.Id == reserveId),
                    ReserveDebtKindEnum.Clinic => await CloseVenueDebtsAsync(_context.ClinicReserves, r => r.Id == reserveId),
                    ReserveDebtKindEnum.Groomer => await CloseVenueDebtsAsync(_context.GroomerReserves, r => r.Id == reserveId),
                    ReserveDebtKindEnum.Pansion => await CloseVenueDebtsAsync(_context.PansionReserves, r => r.Id == reserveId),
                    ReserveDebtKindEnum.School => await CloseVenueDebtsAsync(_context.SchoolReserves, r => r.Id == reserveId),
                    _ => 0,
                };
                return marked == 0
                    ? new BaseResultDto(false, Resource.Notification.UnpaidDebtNotFound)
                    : new BaseResultDto(true, Resource.Notification.Success);
            }
            catch (Exception ex)
            {
                return new BaseResultDto(false, ExceptionResultHelper.ToClientMessage(ex));
            }
        }

        private static Task<int> CloseVenueDebtsAsync<T>(DbSet<T> set, System.Linq.Expressions.Expression<Func<T, bool>> filter)
            where T : class, IVenueCompletableReserve =>
            VenueReserveDebtQueries.Open(set).Where(filter)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(r => r.DebtPaidDate, (DateTime?)DateTime.Now)
                    .SetProperty(r => r.DebtPaidByWallet, false));
    }
}
