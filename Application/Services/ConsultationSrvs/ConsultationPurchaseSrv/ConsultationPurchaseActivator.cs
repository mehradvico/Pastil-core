using Application.Common.Dto.Result;
using Application.Common.Enumerable;
using Application.Services.ConsultationSrvs.ConsultationNotificationSrv.Iface;
using Application.Services.ConsultationSrvs.ConsultationPurchaseSrv.Iface;
using Application.Services.Order.RebateSrv.Iface;
using Application.Services.ProductSrvs.WalletSrv.Dto;
using Application.Services.ProductSrvs.WalletSrv.IFace;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Application.Common.Interface;
using System;
using System.Linq;

using System.Threading.Tasks;

namespace Application.Services.ConsultationSrvs.ConsultationPurchaseSrv
{
    public class ConsultationPurchaseActivator : IConsultationPurchaseActivator
    {
        private readonly IDataBaseContext _context;
        private readonly IWalletService _walletService;
        private readonly IRebateService _rebateService;
        private readonly IServiceScopeFactory _scopeFactory;

        public ConsultationPurchaseActivator(IDataBaseContext context, IWalletService walletService, IRebateService rebateService, IServiceScopeFactory scopeFactory)
        {
            _scopeFactory = scopeFactory;
            _context = context;
            _walletService = walletService;
            _rebateService = rebateService;
        }

        public async Task<BaseResultDto> ActivateAfterPaymentAsync(long purchaseId, long paymentId)
        {
            await using var transaction = _context.CurrentTransaction == null
                ? await _context.BeginTransactionAsync(System.Data.IsolationLevel.Serializable)
                : null;

            var purchase = await _context.ConsultationPurchases.AsTracking()
                .Include(s => s.Rebate)
                .FirstOrDefaultAsync(s => s.Id == purchaseId);
            if (purchase == null)
                return new BaseResultDto(false, Resource.Notification.NothingFound);

            if (purchase.Status != (int)ConsultationPurchaseStatusEnum.PendingPayment)
                return new BaseResultDto(purchase.PaymentId == paymentId && purchase.PaidDate.HasValue);

            var paymentIsValid = await _context.Payments.AsNoTracking().AnyAsync(s =>
                s.Id == paymentId &&
                s.UserId == purchase.UserId &&
                s.IsSuccess == true &&
                s.CallBackTypeLabel == PaymentCallbackTypeEnum.ConsultationPurchase.ToString() &&
                s.CallBackId == purchaseId.ToString());
            if (!paymentIsValid)
                return new BaseResultDto(false, Resource.Notification.Unsuccess);

            if (purchase.FromWallet && purchase.WalletPrice > 0)
            {
                var walletResult = await _walletService.InsertUpdateConsultationPurchaseAsync(new WalletDto
                {
                    Amount = purchase.WalletPrice,
                    UserId = purchase.UserId,
                    ConsultationPurchaseId = purchase.Id,
                    Painding = false
                }, true);
                if (!walletResult.IsSuccess)
                    return new BaseResultDto(false, Resource.Notification.InsufficientFunds);
            }

            var now = DateTime.Now;
            purchase.PaymentId = paymentId;
            purchase.Status = (int)ConsultationPurchaseStatusEnum.Paid;
            purchase.PaidDate = now;
            purchase.StartDeadline = purchase.IsChatReservation ? now + ConsultationRules.ChatResponseDeadline : purchase.ScheduledStart.HasValue
                ? ConsultationBookingSrv.ConsultationBookingRules.StartDeadline(purchase.ScheduledStart.Value)
                : ConsultationPurchaseRules.ComputeStartDeadline(now);
            var shares = ConsultationPurchaseRules.ComputeShares(purchase.PaymentPrice, purchase.CommissionPercent);
            purchase.SiteShare = shares.Site;
            purchase.ProviderShare = shares.Provider;

            if (purchase.Rebate != null)
                _rebateService.IncreaseUseCount(purchase.Rebate, purchase.UserId, purchase.RebatePrice);

            await _context.SaveChangesAsync();
            if (transaction != null)
                await transaction.CommitAsync();

            ScheduleNotification(purchase.Id);
            return new BaseResultDto(true);
        }

        private void ScheduleNotification(long purchaseId)
        {
            _ = Task.Run(async () =>
            {
                try
                {
                    await Task.Delay(TimeSpan.FromSeconds(3));
                    using var scope = _scopeFactory.CreateScope();
                    await scope.ServiceProvider.GetRequiredService<IConsultationNotificationService>().NotifyPurchasedAsync(purchaseId);
                }
                catch
                {
                }
            });
        }

        public async Task<BaseResultDto> MarkPaymentFailedAsync(long purchaseId, long paymentId)
        {
            var affected = await _context.ConsultationPurchases
                .Where(s => s.Id == purchaseId && s.Status == (int)ConsultationPurchaseStatusEnum.PendingPayment)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(s => s.Status, (int)ConsultationPurchaseStatusEnum.Cancelled)
                    .SetProperty(s => s.PaymentId, (long?)paymentId)
                    .SetProperty(s => s.CancelDate, (DateTime?)DateTime.Now)
                    .SetProperty(s => s.CancelReason, "PaymentFailed"));
            return new BaseResultDto(affected > 0);
        }
    }
}
