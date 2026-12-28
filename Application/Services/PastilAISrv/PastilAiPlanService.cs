using Application.Common.Dto.Result;
using Application.Common.Enumerable;
using Application.Common.Enumerable.Code;
using Application.Services.Order.PaymentSrv.Iface;
using Application.Services.Order.PaymentSrv;
using Application.Services.Order.PaymentSrv.Dto;
using Application.Services.Order.RebateSrv.Iface;
using Application.Services.PastilAISrv.Dto;
using Application.Services.PastilAISrv.Iface;
using Application.Services.ProductSrvs.WalletSrv.IFace;
using Entities.Entities.PastilAIField;
using Microsoft.EntityFrameworkCore;
using Application.Common.Interface;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Application.Services.PastilAISrv
{
    public class PastilAiPlanService : IPastilAiPlanService
    {
        private const string CallbackType = nameof(PaymentCallbackTypeEnum.PastilAI);

        private readonly IDataBaseContext _context;
        private readonly IPaymentService _paymentService;
        private readonly IWalletService _walletService;
        private readonly IRebateService _rebateService;
        private readonly IPastilAiSubscriptionActivator _subscriptionActivator;

        public PastilAiPlanService(
            IDataBaseContext context,
            IPaymentService paymentService,
            IWalletService walletService,
            IRebateService rebateService,
            IPastilAiSubscriptionActivator subscriptionActivator)
        {
            _context = context;
            _paymentService = paymentService;
            _walletService = walletService;
            _rebateService = rebateService;
            _subscriptionActivator = subscriptionActivator;
        }

        public async Task<BaseResultDto<List<PastilAiPlanVDto>>> GetPlansAsync(bool admin, CancellationToken cancellationToken)
        {
            var query = _context.PastilAiPlans.AsNoTracking();
            if (!admin)
                query = query.Where(x => x.Active);
            var plans = await query.OrderBy(x => x.SortOrder).ToListAsync(cancellationToken);
            return new BaseResultDto<List<PastilAiPlanVDto>>(true, plans.Select(ToDto).ToList());
        }

        public async Task<BaseResultDto<PastilAiPlanVDto>> UpdateAsync(PastilAiPlanUpdateDto dto, CancellationToken cancellationToken)
        {
            if (dto.Id <= 0 || string.IsNullOrWhiteSpace(dto.Name) || dto.DurationDays <= 0 || dto.Price < 0 ||
                dto.DailyChatLimit is < 0 || dto.DailyImageLimit is < 0 ||
                dto.DailyAudioLimit is < 0 || dto.DailyVideoLimit is < 0)
                return new BaseResultDto<PastilAiPlanVDto>(false, Resource.Notification.InvalidData, null);

            var plan = await _context.PastilAiPlans.AsTracking().FirstOrDefaultAsync(x => x.Id == dto.Id, cancellationToken);
            if (plan == null)
                return new BaseResultDto<PastilAiPlanVDto>(false, Resource.Notification.NothingFound, null);
            if (string.Equals(plan.Code, PastilAiPlanCode.Free.ToString(), StringComparison.OrdinalIgnoreCase) && dto.PurchaseEnabled)
                return new BaseResultDto<PastilAiPlanVDto>(false, Resource.Notification.InvalidData, null);
            if (!string.Equals(plan.Code, PastilAiPlanCode.Free.ToString(), StringComparison.OrdinalIgnoreCase) &&
                dto.PurchaseEnabled && dto.Price < 10000)
                return new BaseResultDto<PastilAiPlanVDto>(false, Resource.Notification.PastilAiPlanPriceRequiredForPurchase, null);

            plan.Name = dto.Name.Trim();
            plan.Description = dto.Description?.Trim();
            plan.Price = dto.Price;
            plan.DurationDays = dto.DurationDays;
            plan.DailyChatLimit = dto.DailyChatLimit;
            plan.DailyImageLimit = dto.DailyImageLimit;
            plan.DailyAudioLimit = dto.DailyAudioLimit;
            plan.DailyVideoLimit = dto.DailyVideoLimit;
            plan.PurchaseEnabled = dto.PurchaseEnabled;
            plan.Active = dto.Active;
            plan.SortOrder = dto.SortOrder;
            plan.UpdateDateUtc = DateTime.UtcNow;
            await _context.SaveChangesAsync(cancellationToken);
            return new BaseResultDto<PastilAiPlanVDto>(true, ToDto(plan));
        }

        public async Task<BaseResultDto<PastilAiQuotaDto>> GetQuotaAsync(long userId, CancellationToken cancellationToken)
        {
            var resolved = await ResolvePlanAsync(userId, cancellationToken);
            var today = DateTime.UtcNow.Date;
            var usage = await _context.PastilAiDailyUsages.AsNoTracking()
                .FirstOrDefaultAsync(x => x.UserId == userId && x.UsageDate == today, cancellationToken);
            return new BaseResultDto<PastilAiQuotaDto>(true, new PastilAiQuotaDto
            {
                PlanCode = resolved.Plan.Code,
                PlanName = resolved.Plan.Name,
                SubscriptionEndDateUtc = resolved.Subscription?.EndDateUtc,
                RemainingGiftChats = await PastilAiQuotaPolicy.MessageCredits(_context, userId)
                    .SumAsync(x => x.RemainingAiMessages, cancellationToken) ?? 0,
                UsedChats = usage?.ChatCount ?? 0,
                UsedImages = usage?.ImageCount ?? 0,
                UsedAudio = usage?.AudioCount ?? 0,
                UsedVideo = usage?.VideoCount ?? 0,
                DailyChatLimit = resolved.Plan.DailyChatLimit,
                DailyImageLimit = resolved.Plan.DailyImageLimit,
                DailyAudioLimit = resolved.Plan.DailyAudioLimit,
                DailyVideoLimit = resolved.Plan.DailyVideoLimit
            });
        }

        public async Task<BaseResultDto<PastilAiPriceDto>> QuoteAsync(long userId, PastilAiPurchaseDto dto, CancellationToken cancellationToken)
        {
            if (dto.PlanId <= 0)
                return new BaseResultDto<PastilAiPriceDto>(false, Resource.Notification.InvalidData, null);

            var plan = await _context.PastilAiPlans.AsNoTracking().FirstOrDefaultAsync(x =>
                x.Id == dto.PlanId && x.Active && x.PurchaseEnabled && x.Price >= 10000 &&
                x.Code != PastilAiPlanCode.Free.ToString(), cancellationToken);
            if (plan == null)
                return new BaseResultDto<PastilAiPriceDto>(false, Resource.Notification.NothingFound, null);

            decimal rebatePrice = 0;
            long? rebateId = null;
            if (!string.IsNullOrWhiteSpace(dto.RebateCode))
            {
                var rebateResult = _rebateService.GetRebateByCodeAsync(
                    (double)plan.Price,
                    userId,
                    RebateTypeLabels.PastilAI,
                    dto.RebateCode,
                    plan.Id);
                if (!rebateResult.IsSuccess)
                    return new BaseResultDto<PastilAiPriceDto>(false, rebateResult.Messages, null);

                rebateId = rebateResult.Data.Id;
                rebatePrice = Math.Min(plan.Price, (decimal)rebateResult.Data.FinalPrice);
            }

            var payableAmount = Math.Max(0, plan.Price - rebatePrice);
            var walletBalance = dto.FromWallet
                ? await _walletService.GetSpendableAmountValueAsync(
                    userId,
                    Entities.Entities.PastilClubField.ClubRewardTargetTypeEnum.PastilAIPlan,
                    plan.Id)
                : 0;
            var walletPrice = (decimal)PaymentAmountHelper.GetWalletContribution(walletBalance, (double)payableAmount);
            var gatewayAmount = payableAmount - walletPrice;

            return new BaseResultDto<PastilAiPriceDto>(true, new PastilAiPriceDto
            {
                Price = plan.Price, Discount = rebatePrice, RebateId = rebateId, Wallet = walletPrice,
                Gateway = gatewayAmount, DurationDays = plan.DurationDays
            });
        }

        public async Task<BaseResultDto> PurchaseAsync(long userId, PastilAiPurchaseDto dto, CancellationToken cancellationToken)
        {
            var quoted = await QuoteAsync(userId, dto, cancellationToken);
            if (!quoted.IsSuccess)
                return new BaseResultDto(false, quoted.Messages);
            var price = quoted.Data;
            if (dto.Expected is { } expected && (expected.Price != price.Price || expected.Discount != price.Discount ||
                expected.Wallet != price.Wallet || expected.Gateway != price.Gateway || expected.DurationDays != price.DurationDays))
                return new BaseResultDto(false, "صورت‌حساب تغییر کرده است. مبلغ تازه را بررسی و تأیید کنید.");

            var rebateId = price.RebateId;
            var rebatePrice = price.Discount;
            var payableAmount = price.Price - rebatePrice;
            var walletPrice = price.Wallet;
            var gatewayAmount = price.Gateway;

            var user = await _context.Users.AsNoTracking().FirstOrDefaultAsync(x => x.Id == userId, cancellationToken);
            if (user == null)
                return new BaseResultDto(false, Resource.Notification.UserNotFound);

            var typeId = await _context.Codes.AsNoTracking()
                .Where(x => x.Label == PaymentTypeEnum.PaymentType_PastilAI.ToString() && x.Active)
                .Select(x => (long?)x.Id)
                .FirstOrDefaultAsync(cancellationToken);
            if (!typeId.HasValue)
                return new BaseResultDto(false, Resource.Notification.PastilAiPaymentTypeNotConfigured);

            await ReleaseFailedInternalPaymentsAsync(userId, rebateId, cancellationToken);
            await PaymentAttemptRules.SupersedeUserPendingAsync(_context, userId, CallbackType);
            var stalePendingIds = await _context.PastilAiSubscriptions.AsNoTracking()
                .Where(x => x.UserId == userId && x.Status == PastilAiSubscriptionStatus.PendingPayment)
                .Select(x => x.Id)
                .ToListAsync(cancellationToken);
            if (stalePendingIds.Count > 0)
            {
                var staleKeys = stalePendingIds.Select(id => id.ToString()).ToList();
                var verifying = await _context.Payments.AsNoTracking().AnyAsync(x =>
                    x.UserId == userId && x.CallBackTypeLabel == CallbackType && staleKeys.Contains(x.CallBackId) &&
                    (x.IsSuccess == true || x.IsSuccess == null && x.AppliedDate == null), cancellationToken);
                if (verifying)
                    return new BaseResultDto(false, Resource.Notification.PaymentPreviousAttemptVerifying);
                await _context.PastilAiSubscriptions
                    .Where(x => stalePendingIds.Contains(x.Id) && x.Status == PastilAiSubscriptionStatus.PendingPayment)
                    .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.Status, PastilAiSubscriptionStatus.PaymentFailed), cancellationToken);
            }

            var subscription = new PastilAiSubscription
            {
                UserId = userId,
                PlanId = dto.PlanId,
                Status = PastilAiSubscriptionStatus.PendingPayment,
                PriceSnapshot = payableAmount,
                RebateId = rebateId,
                RebatePrice = rebatePrice,
                FromWallet = dto.FromWallet,
                WalletPrice = walletPrice,
                CreateDateUtc = DateTime.UtcNow
            };
            await _context.PastilAiSubscriptions.AddAsync(subscription, cancellationToken);
            await _context.SaveChangesAsync(cancellationToken);

            var paymentDto = new PaymentStartDto
            {
                MerchantId = dto.MerchantId,
                Amount = (double)gatewayAmount,
                GrossAmount = (double)(payableAmount + rebatePrice),
                RebateAmount = (double)rebatePrice,
                WalletAmount = (double)walletPrice,
                RebateId = rebateId,
                UserId = userId,
                User = new Application.Services.Dto.UserMinVDto
                {
                    Id = user.Id,
                    Mobile = user.Mobile,
                    Email = user.Email
                },
                TypeId = typeId.Value,
                CallBackTypeLabel = CallbackType,
                CallBackId = subscription.Id.ToString()
            };
            var result = await _paymentService.StartPayment(paymentDto);
            if (!result.IsSuccess)
            {
                // A verified bank payment can still be applied after its start response fails.
                await _context.PastilAiSubscriptions
                    .Where(x => x.Id == subscription.Id && x.Status == PastilAiSubscriptionStatus.PendingPayment &&
                        !_context.Payments.Any(p => p.UserId == userId && p.CallBackTypeLabel == CallbackType &&
                            p.CallBackId == paymentDto.CallBackId && p.IsSuccess == true && p.GatewayStatus != "WALLET_APPROVED"))
                    .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.Status, PastilAiSubscriptionStatus.PaymentFailed), cancellationToken);
                await ReleaseFailedInternalPaymentsAsync(userId, rebateId, cancellationToken);
                return result;
            }

            var paymentId = await _context.Payments.AsNoTracking()
                .Where(x => x.UserId == userId && x.CallBackTypeLabel == CallbackType && x.CallBackId == paymentDto.CallBackId)
                .OrderByDescending(x => x.Id).Select(x => (long?)x.Id).FirstOrDefaultAsync(cancellationToken);
            if (paymentId.HasValue)
            {
                await _context.PastilAiSubscriptions.Where(x => x.Id == subscription.Id && x.PaymentId == null)
                    .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.PaymentId, paymentId), cancellationToken);
            }
            return result;
        }

        private Task<int> ReleaseFailedInternalPaymentsAsync(long userId, long? rebateId, CancellationToken cancellationToken)
        {
            // Older failed settlements could leave an approved payment holding a rebate without debiting the wallet.
            return _context.Payments
                .Where(p => p.CallBackTypeLabel == CallbackType && p.IsSuccess == true && p.AppliedDate == null &&
                    p.Amount == 0 && p.GatewayStatus == "WALLET_APPROVED" &&
                    (p.UserId == userId || rebateId.HasValue && p.RebateId == rebateId) &&
                    _context.PastilAiSubscriptions.Any(s => s.Id.ToString() == p.CallBackId && s.UserId == p.UserId &&
                        s.Status == PastilAiSubscriptionStatus.PaymentFailed &&
                        !_context.Wallets.Any(w => w.PastilAiSubscriptionId == s.Id && !w.Deleted && !w.Painding) &&
                        !_context.ClubPromotionalCreditUsages.Any(u => u.ReferenceKey == "pastil-ai:" + s.Id.ToString())))
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(p => p.IsSuccess, false)
                    .SetProperty(p => p.GatewayStatus, "WALLET_TARGET_FAILED"), cancellationToken);
        }

        internal async Task<(PastilAiPlan Plan, PastilAiSubscription Subscription)> ResolvePlanAsync(long userId, CancellationToken cancellationToken)
        {
            var now = DateTime.UtcNow;
            var subscription = await _context.PastilAiSubscriptions.AsNoTracking().Include(x => x.Plan)
                .Where(x => x.UserId == userId && x.Status == PastilAiSubscriptionStatus.Active &&
                            x.StartDateUtc <= now && x.EndDateUtc > now)
                .OrderByDescending(x => x.Plan.SortOrder).ThenByDescending(x => x.EndDateUtc)
                .FirstOrDefaultAsync(cancellationToken);
            if (subscription != null)
                return (subscription.Plan, subscription);

            var free = await _context.PastilAiPlans.AsNoTracking()
                .FirstAsync(x => x.Code == PastilAiPlanCode.Free.ToString() && x.Active, cancellationToken);
            return (free, null);
        }

        private static PastilAiPlanVDto ToDto(PastilAiPlan x) => new()
        {
            Id = x.Id, Code = x.Code, Name = x.Name, Description = x.Description, Price = x.Price,
            DurationDays = x.DurationDays, DailyChatLimit = x.DailyChatLimit, DailyImageLimit = x.DailyImageLimit,
            DailyAudioLimit = x.DailyAudioLimit, DailyVideoLimit = x.DailyVideoLimit,
            PurchaseEnabled = x.PurchaseEnabled, Active = x.Active, SortOrder = x.SortOrder
        };
    }
}
