using Application.Common.Dto.Result;
using Application.Common.Enumerable;
using Application.Common.Enumerable.Code;
using Application.Common.Helpers;
using Application.Services.Order.RebateSrv;
using Application.Services.ClinicSrvs.ClinicReserveItemSrv.Dto;
using Application.Services.ClinicSrvs.ClinicReserveItemSrv.Iface;
using Application.Services.ClinicSrvs.ClinicReserveSrv;
using Application.Services.CommonSrv.PushNotificationSrv.Iface;
using Application.Services.ProductSrvs.WalletSrv.Dto;
using Application.Services.ProductSrvs.WalletSrv.IFace;
using Application.Services.TripSrv.TripSrv.Iface;
using Entities.Entities.ClinicField;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Persistence.Interface;
using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;

namespace Application.Services.ClinicSrvs.ClinicReserveItemSrv
{
    /// <summary>
    /// تأیید/لغو تکی بسته‌های رزرو کلینیک + افزودن بسته حین ویزیت + درخواست بررسی بازپرداخت بسته‌ی لغوشده
    /// </summary>
    public class ClinicReserveItemService : IClinicReserveItemService
    {
        private readonly IDataBaseContext _context;
        private readonly IWalletService _walletService;
        private readonly IPushNotificationService _pushService;
        private readonly ITripService _tripService;
        private readonly ILogger<ClinicReserveItemService> _logger;

        public ClinicReserveItemService(
            IDataBaseContext context,
            IWalletService walletService,
            IPushNotificationService pushService,
            ITripService tripService,
            ILogger<ClinicReserveItemService> logger)
        {
            _context = context;
            _walletService = walletService;
            _pushService = pushService;
            _tripService = tripService;
            _logger = logger;
        }

        private const int CompleteStatus = (int)ClinicReserveStatusEnum.Complete;

        // ---------------------------------------------------------------- نمایش

        public async Task<BaseResultDto<ClinicReserveItemsVDto>> GetForBookerAsync(long reserveId, long bookerId)
        {
            var owns = await _context.ClinicReserves.AsNoTracking().AnyAsync(r => r.Id == reserveId && r.BookerId == bookerId);
            if (!owns)
                return Fail<ClinicReserveItemsVDto>(Resource.Notification.NothingFound);
            return new BaseResultDto<ClinicReserveItemsVDto>(true, await GetViewAsync(reserveId));
        }

        public async Task<BaseResultDto<ClinicReserveItemsVDto>> GetForManagerAsync(long reserveId, long actorUserId, bool asAdmin)
        {
            var reserve = await LoadAsync(reserveId, tracking: false);
            if (reserve == null)
                return Fail<ClinicReserveItemsVDto>(Resource.Notification.NothingFound);
            if (!await CanManageAsync(reserve, actorUserId, asAdmin))
                return Fail<ClinicReserveItemsVDto>(Resource.Notification.AccessDenied);
            var view = await GetViewAsync(reserveId);
            if (asAdmin)
                view.CanManage = !reserve.IsCancel && !reserve.DoneDate.HasValue && reserve.Status != CompleteStatus;
            return new BaseResultDto<ClinicReserveItemsVDto>(true, view);
        }

        private async Task<ClinicReserveItemsVDto> GetViewAsync(long reserveId)
        {
            var reserve = await _context.ClinicReserves.AsNoTracking()
                .Where(r => r.Id == reserveId)
                .Select(r => new { r.Id, r.IsReserved, r.IsCancel, r.Status, r.DoneDate })
                .FirstOrDefaultAsync();
            if (reserve == null)
                return new ClinicReserveItemsVDto { ReserveId = reserveId };

            var rows = await _context.ClinicReserveItems.AsNoTracking()
                .Where(i => i.ClinicReserveId == reserveId).OrderBy(i => i.Id).ToListAsync();
            var items = rows.Select(ToVDto).ToList();
            return new ClinicReserveItemsVDto
            {
                ReserveId = reserveId,
                CanManage = false,
                Items = items,
                Summary = Summarize(items),
            };
        }

        // ---------------------------------------------------------------- تأیید / لغو

        public async Task<BaseResultDto<ClinicReserveItemStatusResultVDto>> SetStatusAsync(
            long reserveId, long packageId, ClinicReserveItemStatusDto dto, long actorUserId, bool asAdmin, bool duringCompletion = false)
        {
            try
            {
                var providerCompleting = duringCompletion && _context.CurrentTransaction != null;
                if (dto == null || !ClinicReserveItemRules.IsValidTarget(dto.Status))
                    return Fail<ClinicReserveItemStatusResultVDto>(Resource.Notification.ClinicReserveItemStatusInvalid);

                await using var transaction = _context.CurrentTransaction == null
                    ? await _context.BeginTransactionAsync(IsolationLevel.Serializable) : null;
                await _context.AcquireTransactionLockAsync($"reserve-edit:clinic:{reserveId}");
                var reserve = await LoadAsync(reserveId, tracking: true);
                if (reserve == null)
                    return Fail<ClinicReserveItemStatusResultVDto>(Resource.Notification.NothingFound);
                if (!await CanManageAsync(reserve, actorUserId, asAdmin))
                    return Fail<ClinicReserveItemStatusResultVDto>(Resource.Notification.AccessDenied);
                if (!reserve.IsReserved && !asAdmin)
                    return Fail<ClinicReserveItemStatusResultVDto>(Resource.Notification.ClinicReserveItemNeedsPaidReserve);
                if (reserve.IsCancel || reserve.DoneDate.HasValue || reserve.Status == CompleteStatus)
                    return Fail<ClinicReserveItemStatusResultVDto>(Resource.Notification.ClinicReserveItemNotModifiable);
                if (!reserve.IsReserved && await HasActivePaymentAsync(reserve.Id))
                    return Fail<ClinicReserveItemStatusResultVDto>(Resource.Notification.ProviderReservePaymentStartedFinancialDataLocked);

                var cancelling = dto.Status == (int)ClinicReserveItemStatusEnum.Cancelled;
                var rows = reserve.Items.OrderBy(i => i.Id).ToList();
                var activeBefore = rows.Where(i => i.Status != (int)ClinicReserveItemStatusEnum.Cancelled).ToList();
                var item = activeBefore.LastOrDefault(i => i.ClinicServicePackageId == packageId);
                if (!asAdmin && cancelling && item != null && (activeBefore.Count == 1 || !await _context.ClinicReserveItems.AnyAsync(i =>
                    i.ClinicReserveId == reserveId && i.Id != item.Id && i.Status != (int)ClinicReserveItemStatusEnum.Cancelled)))
                    return Fail<ClinicReserveItemStatusResultVDto>(Application.Services.ReservationCancellationSrv.ReservationCancellationCases.LastPackageMessage);
                if (!asAdmin && !providerCompleting)
                    return Fail<ClinicReserveItemStatusResultVDto>(Resource.Notification.AccessDenied);
                if (cancelling && !asAdmin && reserve.DoDate > DateTime.Now)
                    return Fail<ClinicReserveItemStatusResultVDto>(Resource.Notification.ClinicReserveItemNotModifiable);
                var reason = Trim(await SanitizeTextHelper.ToSanitizeAsync(dto.Reason?.Trim()), 1000);
                if (cancelling && string.IsNullOrWhiteSpace(reason))
                    return Fail<ClinicReserveItemStatusResultVDto>(Resource.Notification.PleaseEnterCancelDetail);

                if (item == null)
                {
                    var any = rows.Any(i => i.ClinicServicePackageId == packageId);
                    if (transaction != null) await transaction.RollbackAsync();
                    return Fail<ClinicReserveItemStatusResultVDto>(any
                        ? Resource.Notification.ClinicReserveItemStatusInvalid
                        : Resource.Notification.ClinicReserveItemNotFound);
                }
                if (!ClinicReserveItemRules.CanTransition(item.Status, dto.Status))
                {
                    if (transaction != null) await transaction.RollbackAsync();
                    return Fail<ClinicReserveItemStatusResultVDto>(Resource.Notification.ClinicReserveItemStatusInvalid);
                }

                var now = DateTime.Now;
                double refund = 0;
                var reserveCancelled = false;

                item.Status = dto.Status;
                item.StatusReason = reason;
                item.StatusChangedDate = now;
                item.StatusChangedByUserId = actorUserId > 0 ? actorUserId : (long?)null;
                item.StatusChangedByAdmin = asAdmin;

                if (cancelling)
                {
                    var isLast = activeBefore.Count == 1;
                    var totalWeight = activeBefore.Sum(i => i.OnlineAmount);
                    var scoped = VenueServiceDiscounts.IsScoped(reserve.Rebate);
                    var reduction = !reserve.IsReserved ? 0 : scoped && reserve.ServiceRebateQuoted && !isLast
                        ? item.ProviderShare + item.SiteShare
                        : ClinicReserveItemRules.RefundShare(reserve.PaymentPrice, item.OnlineAmount, totalWeight, isLast);
                    var settlement = new Application.Services.ReservationTransferSrv.TransferSettlementService(_context);
                    refund = !reserve.IsReserved ? 0 : isLast
                        ? await settlement.CancellationBaseAsync("clinic", reserve.Id, reserve.PaymentPrice, true)
                        : await settlement.PackageRefundAsync("clinic", reserve.Id, reserve.PaymentPrice, reduction);

                    item.RefundAmount = refund;
                    item.RefundDate = null; // Populated only when an administrator approves the wallet credit.

                    reserve.PackagePrice = Math.Max(0, reserve.PackagePrice - item.PackagePrice);
                    reserve.Price = Math.Max(0, reserve.Price - item.PackagePrice);
                    reserve.OnlineAmount = Math.Max(0, reserve.OnlineAmount - item.OnlineAmount);
                    reserve.PaymentPrice = Math.Max(0, reserve.PaymentPrice - (reserve.IsReserved ? reduction : item.OnlineAmount));
                    reserve.RebatePrice = Math.Max(0, reserve.OnlineAmount - reserve.PaymentPrice);
                    reserve.WalletPrice = Math.Min(reserve.WalletPrice, reserve.PaymentPrice);
                    if (reserve.IsReserved)
                        RecalculateCommission(reserve, rows);
                    else if (scoped)
                        RepriceScopedRebate(reserve, activeBefore.Where(row => row != item));

                    if (isLast)
                    {
                        reserve.IsCancel = true;
                        reserve.CancelDetail = reason;
                        reserve.CancelDate = now;
                        reserve.CancelledByBooker = false;
                        reserveCancelled = true;
                        await Application.Services.ReservationCancellationSrv.ReservationCancellationCases.CloseForCancellationAsync(_context, "clinic", reserve.Id);
                    }

                    if (refund > 0)
                    {
                        var ledgerName = ClinicReserveItemRules.RefundLedgerName(item.Id);
                        var elapsed = Math.Max(0, (now - reserve.DoDate).TotalMinutes);
                        var queued = await new Application.Services.ReservationReviewSrv.ReservationRefundService(_context).QueueAsync(
                            "clinic", reserve.Id, reserve.BookerId, refund, ledgerName,
                            $"حذف پکیج {item.PackageName} از رزرو کلینیک؛ علت: {reason}؛ دقیقه پس از زمان رزرو: {elapsed:N0}", reserve.DoDate);
                        if (!queued)
                        {
                            if (transaction != null) await transaction.RollbackAsync();
                            return Fail<ClinicReserveItemStatusResultVDto>(Resource.Notification.ClinicReserveItemRefundFailed);
                        }
                    }
                }

                await _context.SaveChangesAsync();
                if (transaction != null) await transaction.CommitAsync();

                if (!duringCompletion) await RunSafeAsync(() => NotifyBookerAsync(reserve, item, cancelling, refund), "item status push");
                if (reserveCancelled && !duringCompletion)
                {
                    await RunSafeAsync(() => _tripService.CancelLinkedTripForClinicReserveAsync(reserve.Id), "linked trip cancel");
                    await RunSafeAsync(() => ClinicReserveReminders.RemoveAsync(_context, reserve.Id), "reminders remove");
                }

                return new BaseResultDto<ClinicReserveItemStatusResultVDto>(true, new ClinicReserveItemStatusResultVDto
                {
                    Item = ToVDto(item),
                    RefundAmount = refund,
                    ReserveCancelled = reserveCancelled,
                    Items = await GetViewAsync(reserve.Id),
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Setting item status failed for clinic reserve {ReserveId} package {PackageId}.", reserveId, packageId);
                return Fail<ClinicReserveItemStatusResultVDto>(Resource.Notification.Unsuccess);
            }
        }

        // ---------------------------------------------------------------- افزودن

        public async Task<BaseResultDto<ClinicReserveItemsVDto>> AddAsync(long reserveId, ClinicReserveItemAddDto dto, long actorUserId, bool asAdmin, bool duringCompletion = false)
        {
            try
            {
                if (!asAdmin && (!duringCompletion || _context.CurrentTransaction == null))
                    return Fail<ClinicReserveItemsVDto>(Resource.Notification.AccessDenied);
                if (dto == null || dto.PackageId <= 0)
                    return Fail<ClinicReserveItemsVDto>(Resource.Notification.InvalidData);

                await using var transaction = _context.CurrentTransaction == null
                    ? await _context.BeginTransactionAsync(IsolationLevel.Serializable) : null;
                await _context.AcquireTransactionLockAsync($"reserve-edit:clinic:{reserveId}");
                var reserve = await LoadAsync(reserveId, tracking: true);
                if (reserve == null)
                    return Fail<ClinicReserveItemsVDto>(Resource.Notification.NothingFound);
                if (!await CanManageAsync(reserve, actorUserId, asAdmin))
                    return Fail<ClinicReserveItemsVDto>(Resource.Notification.AccessDenied);
                if (reserve.IsCancel || reserve.DoneDate.HasValue || reserve.Status == CompleteStatus)
                    return Fail<ClinicReserveItemsVDto>(Resource.Notification.ClinicReserveItemNotModifiable);
                if (!asAdmin && reserve.DoDate > DateTime.Now)
                    return Fail<ClinicReserveItemsVDto>(Resource.Notification.ClinicReserveItemNotModifiable);
                if (!asAdmin && !reserve.IsReserved)
                    return Fail<ClinicReserveItemsVDto>(Resource.Notification.ClinicReserveItemNotModifiable);
                if (!reserve.IsReserved && await HasActivePaymentAsync(reserve.Id))
                    return Fail<ClinicReserveItemsVDto>(Resource.Notification.ProviderReservePaymentStartedFinancialDataLocked);

                var package = await _context.ClinicServicePackages.AsNoTracking()
                    .Where(p => p.Id == dto.PackageId && !p.Deleted && p.Active
                                && !p.ClinicService.Deleted && p.ClinicService.Active && p.ClinicService.Approved
                                && p.ClinicService.ClinicId == reserve.ClinicId)
                    .Select(p => new
                    {
                        p.Id, p.Name, p.Price, p.PrePaymentPrice, p.PetSize, p.ClinicServiceId,
                        p.ClinicService.CommissionPercent, p.ClinicService.DurationMinutes,
                        Types = p.Types.Where(x => !x.Deleted).Select(x => new { x.Mode, x.Price, x.PrePaymentPrice }).ToList(),
                    })
                    .FirstOrDefaultAsync();
                if (package == null)
                    return Fail<ClinicReserveItemsVDto>(Resource.Notification.ClinicReserveItemNotFound);

                var petSize = await _context.UserPets.AsNoTracking().Where(p => p.Id == reserve.UserPetId).Select(p => p.Size).FirstOrDefaultAsync();
                if (!VenuePetSizes.Matches(package.PetSize, petSize))
                    return Fail<ClinicReserveItemsVDto>(Resource.Notification.ClinicReservePetSizeMismatch);

                var resolved = ClinicReserveRules.ResolveModePrice(
                    package.Price, package.PrePaymentPrice, package.Types.Select(x => (x.Mode, x.Price, x.PrePaymentPrice)).ToList(), reserve.Mode);
                if (!resolved.HasValue)
                    return Fail<ClinicReserveItemsVDto>(Resource.Notification.ClinicReservePackageNotOffered);

                var active = reserve.Items.Where(i => i.Status != (int)ClinicReserveItemStatusEnum.Cancelled).ToList();
                if (active.Any(i => i.ClinicServicePackageId == package.Id))
                {
                    if (transaction != null) await transaction.RollbackAsync();
                    return Fail<ClinicReserveItemsVDto>(Resource.Notification.ClinicReserveDuplicateService);
                }
                var clinicPercent = await _context.Clinics.AsNoTracking().Where(c => c.Id == reserve.ClinicId).Select(c => c.CommissionPercent).FirstAsync();
                var price = resolved.Value.Price;
                var online = reserve.IsReserved ? 0 : ClinicReserveRules.Deposit(price, resolved.Value.PrePayment);
                var item = new ClinicReserveItem
                {
                    ClinicReserveId = reserve.Id,
                    ClinicServiceId = package.ClinicServiceId,
                    ClinicServicePackageId = package.Id,
                    PackageName = Trim(package.Name, 300),
                    PackagePrice = price,
                    // بعد از پرداخت چیزی برای این بسته پیش‌پرداخت نشده؛ تفاوت حضوری در کلینیک پرداخت می‌شود (و در تسویه‌ی آنلاین نمی‌آید)
                    OnlineAmount = online,
                    DurationMinutes = ClinicReserveRules.EffectiveDuration(package.DurationMinutes),
                    CommissionPercent = ClinicReserveRules.ResolveCommission(package.CommissionPercent, clinicPercent),
                    Status = (int)ClinicReserveItemStatusEnum.Pending,
                    AddedAfterPayment = reserve.IsReserved,
                    CreateDate = DateTime.Now,
                };
                await _context.ClinicReserveItems.AddAsync(item);
                reserve.PackagePrice += price;
                reserve.Price += price;
                if (!reserve.IsReserved)
                {
                    reserve.OnlineAmount += online;
                    reserve.PaymentPrice += online;
                    if (reserve.FromWallet)
                        reserve.WalletPrice += online;
                    if (VenueServiceDiscounts.IsScoped(reserve.Rebate))
                        RepriceScopedRebate(reserve, active.Concat(new[] { item }));
                }

                await _context.SaveChangesAsync();
                if (transaction != null) await transaction.CommitAsync();
                return new BaseResultDto<ClinicReserveItemsVDto>(true, await GetViewAsync(reserve.Id));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Adding package to clinic reserve {ReserveId} failed.", reserveId);
                return Fail<ClinicReserveItemsVDto>(Resource.Notification.Unsuccess);
            }
        }

        private void RepriceScopedRebate(ClinicReserve reserve, IEnumerable<ClinicReserveItem> items)
        {
            var lines = new VenueServiceDiscounts(_context).Lines(reserve, items);
            var quote = VenueServiceDiscounts.Requote(reserve.Rebate, lines);
            reserve.RebateId = quote.Id;
            reserve.ServiceRebateQuoted = quote.Id.HasValue;
            reserve.RebatePrice = quote.Amount;
            reserve.PaymentPrice = ClinicReserveRules.PaymentAfterRebate(reserve.OnlineAmount, quote.Amount);
            reserve.WalletPrice = reserve.FromWallet ? reserve.PaymentPrice : 0;
        }

        // ---------------------------------------------------------------- کمکی‌ها

        private Task<ClinicReserve> LoadAsync(long id, bool tracking)
        {
            var query = _context.ClinicReserves.AsQueryable();
            query = tracking ? query.AsTracking() : query.AsNoTracking();
            return query.Include(r => r.Clinic).Include(r => r.Rebate).Include(r => r.Items).FirstOrDefaultAsync(r => r.Id == id);
        }

        private Task<bool> HasActivePaymentAsync(long reserveId) =>
            Application.Services.Order.PaymentSrv.PaymentAttemptRules.HasLiveAttemptAsync(
                _context, PaymentCallbackTypeEnum.ClinicReserve.ToString(), reserveId.ToString());

        private async Task<bool> CanManageAsync(ClinicReserve reserve, long actorUserId, bool asAdmin)
        {
            if (asAdmin)
                return true;
            if (reserve.Clinic == null || actorUserId <= 0)
                return false;
            if (reserve.Clinic.OwnerId == actorUserId)
                return true;
            if (reserve.AssigneeUserId != actorUserId)
                return false;
            return await _context.ClinicUsers.AsNoTracking().AnyAsync(s =>
                s.ClinicId == reserve.ClinicId && s.UserId == actorUserId && !s.Deleted && s.Active && s.UserAccept == true);
        }

        /// <summary>
        /// بعد از لغو یک بسته، سهم سایت/ارائه‌دهنده از مبلغ باقی‌مانده‌ی پرداخت دوباره بین بسته‌های فعال تقسیم می‌شود
        /// (وزن = سهم آنلاین، درصد = درصدِ ثبت‌شده‌ی خود بسته)؛ جمع سهم‌ها همیشه دقیقاً برابر PaymentPrice است.
        /// </summary>
        private static void RecalculateCommission(ClinicReserve reserve, List<ClinicReserveItem> rows)
        {
            var activeItems = rows.Where(i => i.Status != (int)ClinicReserveItemStatusEnum.Cancelled).ToList();
            foreach (var cancelled in rows.Where(i => i.Status == (int)ClinicReserveItemStatusEnum.Cancelled))
            {
                cancelled.ProviderShare = 0;
                cancelled.SiteShare = 0;
            }
            if (activeItems.Count == 0 || reserve.PaymentPrice <= 0)
            {
                foreach (var i in activeItems)
                {
                    i.ProviderShare = 0;
                    i.SiteShare = 0;
                }
                reserve.ProviderShare = 0;
                reserve.SiteShare = 0;
                return;
            }

            // Keep the actual allocated rebate funding of the remaining payment rows.
            reserve.ProviderShare = activeItems.Sum(i => i.ProviderShare);
            reserve.SiteShare = activeItems.Sum(i => i.SiteShare);

        }

        private async Task NotifyBookerAsync(ClinicReserve reserve, ClinicReserveItem item, bool cancelled, double refund)
        {
            var type = cancelled ? PushTypeEnum.PushClinicReserveItemCancelled : PushTypeEnum.PushClinicReserveItemApproved;
            await _pushService.SendPushAsync(type, reserve.BookerId,
                token1: item.PackageName,
                token2: ClinicReserveItemRules.PushKey(item.Id, item.Status),
                token3: reserve.Id.ToString(),
                token4: refund.ToString("N0", CultureInfo.InvariantCulture));
        }

        private async Task RunSafeAsync(Func<Task> action, string what)
        {
            try { await action(); }
            catch (Exception ex) { _logger.LogError(ex, "Post-commit action failed: {Action}", what); }
        }

        private static ClinicReserveItemRowVDto ToVDto(ClinicReserveItem i) => new ClinicReserveItemRowVDto
        {
            Id = i.Id,
            PackageId = i.ClinicServicePackageId,
            ServiceId = i.ClinicServiceId,
            PackageName = i.PackageName,
            Price = i.PackagePrice,
            OnlineAmount = i.OnlineAmount,
            Status = i.Status,
            StatusReason = i.StatusReason,
            StatusChangedDate = i.StatusChangedDate,
            StatusChangedByAdmin = i.StatusChangedByAdmin,
            RefundAmount = i.RefundAmount,
            RefundDate = i.RefundDate,
            AddedAfterPayment = i.AddedAfterPayment,
            CreateDate = i.CreateDate,
        };

        private static ClinicReserveItemSummaryVDto Summarize(List<ClinicReserveItemRowVDto> items) => new ClinicReserveItemSummaryVDto
        {
            Total = items.Count,
            Pending = items.Count(i => i.Status == (int)ClinicReserveItemStatusEnum.Pending),
            Approved = items.Count(i => i.Status == (int)ClinicReserveItemStatusEnum.Approved),
            Cancelled = items.Count(i => i.Status == (int)ClinicReserveItemStatusEnum.Cancelled),
            RefundedTotal = items.Where(i => i.RefundDate.HasValue).Sum(i => i.RefundAmount),
        };

        private static BaseResultDto<T> Fail<T>(string message) where T : class => new BaseResultDto<T>(false, message, null);

        private static string Trim(string s, int max) => string.IsNullOrEmpty(s) ? s : (s.Length <= max ? s : s.Substring(0, max));
    }
}
