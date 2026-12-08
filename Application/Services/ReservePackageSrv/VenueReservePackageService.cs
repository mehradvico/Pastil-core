using Application.Common.Dto.Result;
using Application.Common.Enumerable;
using Application.Common.Helpers;
using Application.Services.Order.RebateSrv;
using Application.Services.CoachSrvs.CoachReserveSrv;
using Application.Services.GroomerSrvs.GroomerReserveSrv;
using Application.Services.ProductSrvs.WalletSrv.Dto;
using Application.Services.ProductSrvs.WalletSrv.IFace;
using Entities.Entities;
using Entities.Entities.CoachField;
using Entities.Entities.GroomerField;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Application.Common.Interface;
using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Threading.Tasks;

namespace Application.Services.ReservePackageSrv
{
    public class VenueReservePackageChangeDto
    {
        public long PackageId { get; set; }
        public string Reason { get; set; }
    }

    public sealed record VenueReservePackageRow(long PackageId, string Name, double Price, double OnlineAmount);
    public sealed record VenueReservePackageHistory(long PackageId, string Name, string Action, double Price,
        double OnlineAmount, double RefundAmount, string Reason, DateTime CreatedAt, bool ByAdmin);
    public sealed record VenueReservePackagesVDto(long ReserveId, string Kind, bool CanEdit, double PackageTotal,
        double FinalAmount, IReadOnlyList<VenueReservePackageRow> Items, IReadOnlyList<VenueReservePackageHistory> History);

    /// <summary>Package edits for coach/groomer reservations. Deleted rows remain in the adjustment audit.</summary>
    public class VenueReservePackageService
    {
        private readonly IDataBaseContext _context;
        private readonly IWalletService _wallet;
        private readonly ILogger<VenueReservePackageService> _logger;

        public VenueReservePackageService(IDataBaseContext context, IWalletService wallet,
            ILogger<VenueReservePackageService> logger)
        {
            _context = context;
            _wallet = wallet;
            _logger = logger;
        }

        public async Task<BaseResultDto<VenueReservePackagesVDto>> GetAsync(string kind, long id, long actor, bool admin,
            long? actingProviderId = null)
        {
            if (kind == "coach")
            {
                var r = await _context.CoachReserves.AsNoTracking().Include(x => x.Coach).Include(x => x.Items)
                    .FirstOrDefaultAsync(x => x.Id == id && (actingProviderId == null ||
                        (x.Coach.OwnerId == actor && (x.Coach.ProviderId == null || x.Coach.ProviderId == actingProviderId))));
                if (r == null) return Fail(Resource.Notification.NothingFound);
                if (!await CanCoachAsync(r, actor, admin)) return Fail(Resource.Notification.AccessDenied);
                return new BaseResultDto<VenueReservePackagesVDto>(true, await ViewAsync(kind, id,
                    admin && r.Status != 2 && Editable(admin, r.IsReserved, r.IsCancel, r.DoneDate, r.DoDate), r.Items.Select(i =>
                        new VenueReservePackageRow(i.CoachServicePackageId, i.PackageName, i.PackagePrice, i.OnlineAmount)).ToList(),
                    r.PackagePrice, r.FinalAmount ?? r.Price));
            }
            if (kind == "groomer")
            {
                var r = await _context.GroomerReserves.AsNoTracking().Include(x => x.Groomer)
                    .Include(x => x.Items).ThenInclude(i => i.GroomerServicePackage)
                    .FirstOrDefaultAsync(x => x.Id == id && (actingProviderId == null ||
                        (x.Groomer.OwnerId == actor && (x.Groomer.ProviderId == null || x.Groomer.ProviderId == actingProviderId))));
                if (r == null) return Fail(Resource.Notification.NothingFound);
                if (!await CanGroomerAsync(r, actor, admin)) return Fail(Resource.Notification.AccessDenied);
                return new BaseResultDto<VenueReservePackagesVDto>(true, await ViewAsync(kind, id,
                    admin && r.Status != 2 && Editable(admin, r.IsReserved, r.IsCancel, r.DoneDate, r.DoDate), r.Items.Select(i =>
                        new VenueReservePackageRow(i.GroomerServicePackageId, i.GroomerServicePackage.Name, i.PackagePrice, i.OnlineAmount)).ToList(),
                    r.PackagePrice, r.FinalAmount ?? r.Price));
            }
            return Fail(Resource.Notification.InvalidData);
        }

        public async Task<BaseResultDto<VenueReservePackagesVDto>> AddAsync(string kind, long id,
            VenueReservePackageChangeDto dto, long actor, bool admin, bool duringCompletion = false)
        {
            if (!admin && (!duringCompletion || _context.CurrentTransaction == null)) return Fail(Resource.Notification.AccessDenied);
            if (dto == null || dto.PackageId <= 0) return Fail(Resource.Notification.InvalidData);
            try
            {
                if (kind == "coach") return await AddCoachAsync(id, dto.PackageId, actor, admin, duringCompletion);
                if (kind == "groomer") return await AddGroomerAsync(id, dto.PackageId, actor, admin, duringCompletion);
                return Fail(Resource.Notification.InvalidData);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Adding {Kind} reserve package {PackageId} to {ReserveId} failed.", kind, dto.PackageId, id);
                return Fail(Resource.Notification.Unsuccess);
            }
        }

        public async Task<BaseResultDto<VenueReservePackagesVDto>> RemoveAsync(string kind, long id,
            long packageId, string reason, long actor, bool admin, bool duringCompletion = false)
        {
            if (!admin && (!duringCompletion || _context.CurrentTransaction == null)) return Fail(Resource.Notification.AccessDenied);
            if (packageId <= 0) return Fail(Resource.Notification.InvalidData);
            try
            {
                if (kind == "coach") return await RemoveCoachAsync(id, packageId, reason, actor, admin);
                if (kind == "groomer") return await RemoveGroomerAsync(id, packageId, reason, actor, admin);
                return Fail(Resource.Notification.InvalidData);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Removing {Kind} reserve package {PackageId} from {ReserveId} failed.", kind, packageId, id);
                return Fail(Resource.Notification.Unsuccess);
            }
        }

        private async Task<BaseResultDto<VenueReservePackagesVDto>> AddCoachAsync(long id, long packageId, long actor, bool admin, bool duringCompletion)
        {
            await using var tx = _context.CurrentTransaction == null ? await _context.BeginTransactionAsync(IsolationLevel.Serializable) : null;
            await _context.AcquireTransactionLockAsync($"reserve-edit:coach:{id}");
            var r = await _context.CoachReserves.AsTracking().Include(x => x.Coach).Include(x => x.Rebate).Include(x => x.Items)
                .FirstOrDefaultAsync(x => x.Id == id);
            if (r == null) return Fail(Resource.Notification.NothingFound);
            if (!await CanCoachAsync(r, actor, admin)) return Fail(Resource.Notification.AccessDenied);
            if (r.Status == 2 || !Editable(admin, r.IsReserved, r.IsCancel, r.DoneDate, r.DoDate)) return Fail(Resource.Notification.CoachReserveAlreadyCompleted);
            if (!r.IsReserved && await HasPaymentAsync(PaymentCallbackTypeEnum.CoachReserve, id)) return Fail(Resource.Notification.ProviderReservePaymentStartedFinancialDataLocked);
            if ((r.Items.Count >= CoachReserveRules.MaxPackages && !duringCompletion) || r.Items.Any(i => i.CoachServicePackageId == packageId))
                return Fail(Resource.Notification.CoachReserveDuplicateService);
            var p = await _context.CoachServicePackages.AsNoTracking()
                .Where(x => x.Id == packageId && x.Active && !x.Deleted && x.CoachService.CoachId == r.CoachId
                            && x.CoachService.Active && x.CoachService.Approved && !x.CoachService.Deleted)
                .Select(x => new { x.Id, x.Name, x.Price, x.PrePaymentPrice, x.PetSize, x.CoachServiceId,
                    x.CoachService.DurationMinutes, x.CoachService.CommissionPercent,
                    Types = x.Types.Where(t => !t.Deleted).Select(t => new { t.Mode, t.Price, t.PrePaymentPrice, t.DailyPrice, t.StayDays }).ToList() })
                .FirstOrDefaultAsync();
            if (p == null) return Fail(Resource.Notification.CoachReservePackageInvalid);
            var petSize = await _context.UserPets.AsNoTracking().Where(x => x.Id == r.UserPetId).Select(x => x.Size).FirstOrDefaultAsync();
            if (!VenuePetSizes.Matches(p.PetSize, petSize)) return Fail(Resource.Notification.CoachReservePetSizeMismatch);
            var quote = CoachReserveRules.ResolveModePrice(p.Price, p.PrePaymentPrice,
                p.Types.Select(t => (t.Mode, t.Price, t.PrePaymentPrice)).ToList(), r.Mode);
            if (!quote.HasValue) return Fail(Resource.Notification.CoachReservePackageNotOffered);
            var mode = p.Types.FirstOrDefault(t => t.Mode == r.Mode);
            if (CoachReserveRules.IsBoardingMode(r.Mode) && mode?.StayDays != r.StayDays)
                return Fail(Resource.Notification.CoachReservePackageInvalid);
            var (price, online) = CoachReserveRules.IsBoardingMode(r.Mode)
                ? CoachReserveRules.BoardingPackageAmounts(quote.Value.Price, quote.Value.PrePayment, mode?.DailyPrice, mode?.StayDays)
                : (quote.Value.Price, CoachReserveRules.Deposit(quote.Value.Price, quote.Value.PrePayment));
            var row = new CoachReserveItem
            {
                CoachReserveId = id, CoachServiceId = p.CoachServiceId, CoachServicePackageId = p.Id,
                PackageName = p.Name, PackagePrice = price, OnlineAmount = r.IsReserved ? 0 : online,
                DurationMinutes = CoachReserveRules.EffectiveDuration(p.DurationMinutes),
                CommissionPercent = CoachReserveRules.ResolveCommission(p.CommissionPercent, r.Coach.CommissionPercent),
                CreateDate = DateTime.Now
            };
            await _context.CoachReserveItems.AddAsync(row);
            r.PackagePrice += price;
            r.Price += price;
            if (!r.IsReserved)
            {
                AddUnpaid(r, online);
                if (VenueServiceDiscounts.IsScoped(r.Rebate))
                    RepriceScopedRebate(r, r.Items.Append(row).Distinct());
            }
            await AuditAsync("coach", id, packageId, p.Name, "add", price, row.OnlineAmount, 0, null, actor, admin);
            await _context.SaveChangesAsync();
            if (tx != null) await tx.CommitAsync();
            return await GetAsync("coach", id, actor, admin);
        }

        private async Task<BaseResultDto<VenueReservePackagesVDto>> AddGroomerAsync(long id, long packageId, long actor, bool admin, bool duringCompletion)
        {
            await using var tx = _context.CurrentTransaction == null ? await _context.BeginTransactionAsync(IsolationLevel.Serializable) : null;
            await _context.AcquireTransactionLockAsync($"reserve-edit:groomer:{id}");
            var r = await _context.GroomerReserves.AsTracking().Include(x => x.Groomer).Include(x => x.Rebate).Include(x => x.Items).ThenInclude(i => i.GroomerServicePackage)
                .FirstOrDefaultAsync(x => x.Id == id);
            if (r == null) return Fail(Resource.Notification.NothingFound);
            if (!await CanGroomerAsync(r, actor, admin)) return Fail(Resource.Notification.AccessDenied);
            if (r.Status == 2 || !Editable(admin, r.IsReserved, r.IsCancel, r.DoneDate, r.DoDate)) return Fail(Resource.Notification.GroomerReserveAlreadyCompleted);
            if (!r.IsReserved && await HasPaymentAsync(PaymentCallbackTypeEnum.GroomerReserve, id)) return Fail(Resource.Notification.ProviderReservePaymentStartedFinancialDataLocked);
            if ((r.Items.Count >= 5 && !duringCompletion) || r.Items.Any(i => i.GroomerServicePackageId == packageId)) return Fail(Resource.Notification.GroomerReserveDuplicateService);
            var p = await _context.GroomerServicePackages.AsNoTracking()
                .Where(x => x.Id == packageId && x.Active && !x.Deleted && x.GroomerService.GroomerId == r.GroomerId
                            && x.GroomerService.Active && x.GroomerService.Approved && !x.GroomerService.Deleted)
                .Select(x => new { x.Id, x.Name, x.Price, x.PrePaymentPrice, x.PetSize, x.GroomerServiceId,
                    x.GroomerService.DurationMinutes, x.GroomerService.CommissionPercent,
                    x.GroomerService.Groomer.ServiceAtHome, x.GroomerService.Groomer.ServiceInSalon })
                .FirstOrDefaultAsync();
            if (p == null) return Fail(Resource.Notification.GroomerReservePackageInvalid);
            if (r.IsHomeService ? !p.ServiceAtHome : !p.ServiceInSalon) return Fail(Resource.Notification.GroomerReservePackageInvalid);
            var petSize = await _context.UserPets.AsNoTracking().Where(x => x.Id == r.UserPetId).Select(x => x.Size).FirstOrDefaultAsync();
            if (!VenuePetSizes.Matches(p.PetSize, petSize)) return Fail(Resource.Notification.GroomerReservePetSizeMismatch);
            var online = GroomerReserveRules.Deposit(p.Price, p.PrePaymentPrice);
            var row = new GroomerReserveItem
            {
                GroomerReserveId = id, GroomerServiceId = p.GroomerServiceId, GroomerServicePackageId = p.Id,
                PackagePrice = p.Price, OnlineAmount = r.IsReserved ? 0 : online,
                DurationMinutes = GroomerReserveRules.EffectiveDuration(p.DurationMinutes),
                CommissionPercent = GroomerReserveRules.ResolveCommission(p.CommissionPercent, r.Groomer.CommissionPercent)
            };
            await _context.GroomerReserveItems.AddAsync(row);
            r.PackagePrice += p.Price;
            r.Price += p.Price;
            if (!r.IsReserved)
            {
                AddUnpaid(r, online);
                if (VenueServiceDiscounts.IsScoped(r.Rebate))
                    RepriceScopedRebate(r, r.Items.Append(row).Distinct());
            }
            await AuditAsync("groomer", id, packageId, p.Name, "add", p.Price, row.OnlineAmount, 0, null, actor, admin);
            await _context.SaveChangesAsync();
            if (tx != null) await tx.CommitAsync();
            return await GetAsync("groomer", id, actor, admin);
        }

        private async Task<BaseResultDto<VenueReservePackagesVDto>> RemoveCoachAsync(long id, long packageId, string reason, long actor, bool admin)
        {
            await using var tx = _context.CurrentTransaction == null ? await _context.BeginTransactionAsync(IsolationLevel.Serializable) : null;
            await _context.AcquireTransactionLockAsync($"reserve-edit:coach:{id}");
            var r = await _context.CoachReserves.AsTracking().Include(x => x.Coach).Include(x => x.Rebate).Include(x => x.Items)
                .FirstOrDefaultAsync(x => x.Id == id);
            if (r == null) return Fail(Resource.Notification.NothingFound);
            if (!await CanCoachAsync(r, actor, admin)) return Fail(Resource.Notification.AccessDenied);
            if (r.Status == 2 || !Editable(admin, r.IsReserved, r.IsCancel, r.DoneDate, r.DoDate)) return Fail(Resource.Notification.CoachReserveAlreadyCompleted);
            if (!r.IsReserved && await HasPaymentAsync(PaymentCallbackTypeEnum.CoachReserve, id)) return Fail(Resource.Notification.ProviderReservePaymentStartedFinancialDataLocked);
            var item = r.Items.FirstOrDefault(i => i.CoachServicePackageId == packageId);
            if (item == null) return Fail(Resource.Notification.CoachReservePackageInvalid);
            if (r.Items.Count <= 1) return Fail(Resource.Notification.CoachReservePackageInvalid);
            if (r.IsReserved && string.IsNullOrWhiteSpace(reason)) return Fail(Resource.Notification.PleaseEnterCancelDetail);
            var reduction = r.IsReserved ? Math.Max(0, item.ProviderShare + item.SiteShare) : 0;
            var refund = await new Application.Services.ReservationTransferSrv.TransferSettlementService(_context)
                .PackageRefundAsync("coach", id, r.PaymentPrice, reduction);
            RemoveAmounts(r, item.PackagePrice, item.OnlineAmount, item.ProviderShare, item.SiteShare, reduction);
            _context.CoachReserveItems.Remove(item);
            if (r.CoachServicePackageId == packageId)
            {
                var next = r.Items.First(i => i.CoachServicePackageId != packageId);
                r.CoachServicePackageId = next.CoachServicePackageId;
                r.CoachServiceId = next.CoachServiceId;
            }
            if (!r.IsReserved && VenueServiceDiscounts.IsScoped(r.Rebate))
                RepriceScopedRebate(r, r.Items.Where(row => row != item));
            await AuditAsync("coach", id, packageId, item.PackageName, "remove", item.PackagePrice, item.OnlineAmount,
                refund, reason, actor, admin);
            if (refund > 0 && !await RefundAsync("coach", id, item.Id, r.BookerId, refund, reason, r.DoDate)) return Fail(Resource.Notification.ProviderReservePackageRefundFailed);
            await _context.SaveChangesAsync();
            if (tx != null) await tx.CommitAsync();
            return await GetAsync("coach", id, actor, admin);
        }

        private async Task<BaseResultDto<VenueReservePackagesVDto>> RemoveGroomerAsync(long id, long packageId, string reason, long actor, bool admin)
        {
            await using var tx = _context.CurrentTransaction == null ? await _context.BeginTransactionAsync(IsolationLevel.Serializable) : null;
            await _context.AcquireTransactionLockAsync($"reserve-edit:groomer:{id}");
            var r = await _context.GroomerReserves.AsTracking().Include(x => x.Groomer).Include(x => x.Rebate).Include(x => x.Items).ThenInclude(i => i.GroomerServicePackage)
                .FirstOrDefaultAsync(x => x.Id == id);
            if (r == null) return Fail(Resource.Notification.NothingFound);
            if (!await CanGroomerAsync(r, actor, admin)) return Fail(Resource.Notification.AccessDenied);
            if (r.Status == 2 || !Editable(admin, r.IsReserved, r.IsCancel, r.DoneDate, r.DoDate)) return Fail(Resource.Notification.GroomerReserveAlreadyCompleted);
            if (!r.IsReserved && await HasPaymentAsync(PaymentCallbackTypeEnum.GroomerReserve, id)) return Fail(Resource.Notification.ProviderReservePaymentStartedFinancialDataLocked);
            var item = r.Items.FirstOrDefault(i => i.GroomerServicePackageId == packageId);
            if (item == null) return Fail(Resource.Notification.GroomerReservePackageInvalid);
            if (r.Items.Count <= 1) return Fail(Resource.Notification.GroomerReservePackageInvalid);
            if (r.IsReserved && string.IsNullOrWhiteSpace(reason)) return Fail(Resource.Notification.PleaseEnterCancelDetail);
            var reduction = r.IsReserved ? Math.Max(0, item.ProviderShare + item.SiteShare) : 0;
            var refund = await new Application.Services.ReservationTransferSrv.TransferSettlementService(_context)
                .PackageRefundAsync("groomer", id, r.PaymentPrice, reduction);
            RemoveAmounts(r, item.PackagePrice, item.OnlineAmount, item.ProviderShare, item.SiteShare, reduction);
            _context.GroomerReserveItems.Remove(item);
            if (r.GroomerServicePackageId == packageId)
            {
                var next = r.Items.First(i => i.GroomerServicePackageId != packageId);
                r.GroomerServicePackageId = next.GroomerServicePackageId;
                r.GroomerServiceId = next.GroomerServiceId;
            }
            if (!r.IsReserved && VenueServiceDiscounts.IsScoped(r.Rebate))
                RepriceScopedRebate(r, r.Items.Where(row => row != item));
            await AuditAsync("groomer", id, packageId, item.GroomerServicePackage?.Name, "remove", item.PackagePrice,
                item.OnlineAmount, refund, reason, actor, admin);
            if (refund > 0 && !await RefundAsync("groomer", id, item.Id, r.BookerId, refund, reason, r.DoDate)) return Fail(Resource.Notification.ProviderReservePackageRefundFailed);
            await _context.SaveChangesAsync();
            if (tx != null) await tx.CommitAsync();
            return await GetAsync("groomer", id, actor, admin);
        }

        private async Task<bool> RefundAsync(string kind, long reserveId, long itemId, long bookerId, double amount, string reason, DateTime dueAt)
        {
            var name = $"VenuePackageRefund:{kind}:{itemId}";
            var elapsed = Math.Max(0, (DateTime.Now - dueAt).TotalMinutes);
            return await new Application.Services.ReservationReviewSrv.ReservationRefundService(_context).QueueAsync(
                kind, reserveId, bookerId, amount, name,
                $"حذف پکیج رزرو {kind}؛ علت: {reason}؛ دقیقه پس از زمان رزرو: {elapsed:N0}", dueAt);
        }

        private void RepriceScopedRebate(CoachReserve reserve, IEnumerable<CoachReserveItem> items)
        {
            var lines = new VenueServiceDiscounts(_context).Lines(reserve, items);
            var quote = VenueServiceDiscounts.Requote(reserve.Rebate, lines);
            reserve.RebateId = quote.Id;
            reserve.ServiceRebateQuoted = quote.Id.HasValue;
            reserve.RebatePrice = quote.Amount;
            reserve.PaymentPrice = CoachReserveRules.PaymentAfterRebate(reserve.OnlineAmount, quote.Amount);
            reserve.WalletPrice = reserve.FromWallet ? reserve.PaymentPrice : 0;
        }

        private static void AddUnpaid(CoachReserve r, double online)
        {
            r.OnlineAmount += online;
            r.PaymentPrice += online;
            if (r.FromWallet) r.WalletPrice += online;
        }

        private void RepriceScopedRebate(GroomerReserve reserve, IEnumerable<GroomerReserveItem> items)
        {
            var lines = new VenueServiceDiscounts(_context).Lines(reserve, items);
            var quote = VenueServiceDiscounts.Requote(reserve.Rebate, lines);
            reserve.RebateId = quote.Id;
            reserve.ServiceRebateQuoted = quote.Id.HasValue;
            reserve.RebatePrice = quote.Amount;
            reserve.PaymentPrice = GroomerReserveRules.PaymentAfterRebate(reserve.OnlineAmount, quote.Amount);
            reserve.WalletPrice = reserve.FromWallet ? reserve.PaymentPrice : 0;
        }

        private static void AddUnpaid(GroomerReserve r, double online)
        {
            r.OnlineAmount += online;
            r.PaymentPrice += online;
            if (r.FromWallet) r.WalletPrice += online;
        }

        private static void RemoveAmounts(CoachReserve r, double price, double online, double provider, double site, double refund)
        {
            var oldOnline = r.OnlineAmount;
            var unpaidReduction = oldOnline > 0 ? Math.Round(r.PaymentPrice * online / oldOnline, 0) : 0;
            r.PackagePrice = Math.Max(0, r.PackagePrice - price);
            r.Price = Math.Max(0, r.Price - price);
            r.OnlineAmount = Math.Max(0, r.OnlineAmount - online);
            r.PaymentPrice = Math.Max(0, r.PaymentPrice - (r.IsReserved ? refund : unpaidReduction));
            r.RebatePrice = Math.Max(0, r.OnlineAmount - r.PaymentPrice);
            r.WalletPrice = Math.Min(r.WalletPrice, r.PaymentPrice);
            r.ProviderShare -= provider;
            r.SiteShare -= site;
        }

        private static void RemoveAmounts(GroomerReserve r, double price, double online, double provider, double site, double refund)
        {
            var oldOnline = r.OnlineAmount;
            var unpaidReduction = oldOnline > 0 ? Math.Round(r.PaymentPrice * online / oldOnline, 0) : 0;
            r.PackagePrice = Math.Max(0, r.PackagePrice - price);
            r.Price = Math.Max(0, r.Price - price);
            r.OnlineAmount = Math.Max(0, r.OnlineAmount - online);
            r.PaymentPrice = Math.Max(0, r.PaymentPrice - (r.IsReserved ? refund : unpaidReduction));
            r.RebatePrice = Math.Max(0, r.OnlineAmount - r.PaymentPrice);
            r.WalletPrice = Math.Min(r.WalletPrice, r.PaymentPrice);
            r.ProviderShare -= provider;
            r.SiteShare -= site;
        }

        private async Task AuditAsync(string kind, long id, long packageId, string name, string action,
            double price, double online, double refund, string reason, long actor, bool admin)
        {
            await _context.ReservePackageAdjustments.AddAsync(new ReservePackageAdjustment
            {
                Kind = kind, ReserveId = id, PackageId = packageId,
                PackageName = string.IsNullOrEmpty(name) ? null : name[..Math.Min(300, name.Length)],
                Action = action, PackagePrice = price, OnlineAmount = online,
                RefundAmount = refund, Reason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim()[..Math.Min(1000, reason.Trim().Length)],
                ActorUserId = actor, ByAdmin = admin, CreatedAt = DateTime.UtcNow
            });
        }

        private async Task<VenueReservePackagesVDto> ViewAsync(string kind, long id, bool edit,
            List<VenueReservePackageRow> items, double total, double final)
        {
            var history = await _context.ReservePackageAdjustments.AsNoTracking()
                .Where(x => x.Kind == kind && x.ReserveId == id).OrderBy(x => x.Id)
                .Select(x => new VenueReservePackageHistory(x.PackageId, x.PackageName, x.Action,
                    x.PackagePrice, x.OnlineAmount, x.RefundAmount, x.Reason, x.CreatedAt, x.ByAdmin))
                .ToListAsync();
            return new VenueReservePackagesVDto(id, kind, edit, total, final, items, history);
        }

        private Task<bool> HasPaymentAsync(PaymentCallbackTypeEnum type, long id) =>
            Application.Services.Order.PaymentSrv.PaymentAttemptRules.HasLiveAttemptAsync(_context, type.ToString(), id.ToString());

        private static bool Editable(bool admin, bool paid, bool cancelled, DateTime? done, DateTime due) =>
            !cancelled && !done.HasValue && (admin || paid && due <= DateTime.Now);

        private static BaseResultDto<VenueReservePackagesVDto> Fail(string error) => new(false, error, null);

        private async Task<bool> CanCoachAsync(CoachReserve r, long actor, bool admin) =>
            admin || actor > 0 && (r.Coach.OwnerId == actor || r.AssigneeUserId == actor
                && await _context.CoachUsers.AsNoTracking().AnyAsync(u => u.CoachId == r.CoachId
                    && u.UserId == actor && u.Active && !u.Deleted && u.UserAccept == true));

        private async Task<bool> CanGroomerAsync(GroomerReserve r, long actor, bool admin) =>
            admin || actor > 0 && (r.Groomer.OwnerId == actor || r.AssigneeUserId == actor
                && await _context.GroomerUsers.AsNoTracking().AnyAsync(u => u.GroomerId == r.GroomerId
                    && u.UserId == actor && u.Active && !u.Deleted && u.UserAccept == true));
    }
}
