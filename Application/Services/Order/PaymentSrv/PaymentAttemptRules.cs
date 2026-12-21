using Application.Common.Dto.Result;
using Application.Common.Enumerable;
using Application.Services.Order.PaymentSrv.Dto;
using Application.Services.ReservationTransferSrv;
using Microsoft.EntityFrameworkCore;
using Application.Common.Interface;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace Application.Services.Order.PaymentSrv
{
    public static class PaymentAttemptRules
    {
        public const string SupersededGatewayStatus = "SUPERSEDED";
        public const string VerifyingGatewayStatus = "VERIFYING";
        public const string TransferBankPending = "TRANSFER_BANK_PENDING";
        public const string TransferVerifyingPending = "TRANSFER_VERIFYING_PENDING";
        private const string SupersededDescription = "Superseded by a newer payment attempt";

        public static readonly TimeSpan PendingAttemptLifetime = TimeSpan.FromMinutes(30);
        public static readonly TimeSpan TransferVerifyLease = TimeSpan.FromMinutes(3);

        public enum TargetState
        {
            Free,
            Verifying,
            Paid
        }

        public static Task<int> SupersedePendingAsync(IDataBaseContext context, string callBackTypeLabel, string callBackId)
        {
            var verifyingSince = DateTime.Now - PendingAttemptLifetime;
            return context.Payments
                .Where(s => s.CallBackTypeLabel == callBackTypeLabel &&
                            s.CallBackId == callBackId &&
                            s.IsSuccess == null &&
                            s.AppliedDate == null &&
                            (s.GatewayStatus == null || s.GatewayStatus != VerifyingGatewayStatus || s.CreateDate < verifyingSince))
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(s => s.IsSuccess, false)
                    .SetProperty(s => s.GatewayStatus, SupersededGatewayStatus)
                    .SetProperty(s => s.Description, SupersededDescription));
        }

        public static Task<int> SupersedeUserPendingAsync(IDataBaseContext context, long userId, string callBackTypeLabel)
        {
            var verifyingSince = DateTime.Now - PendingAttemptLifetime;
            return context.Payments
                .Where(s => s.UserId == userId &&
                            s.CallBackTypeLabel == callBackTypeLabel &&
                            s.IsSuccess == null &&
                            s.AppliedDate == null &&
                            (s.GatewayStatus == null || s.GatewayStatus != VerifyingGatewayStatus || s.CreateDate < verifyingSince))
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(s => s.IsSuccess, false)
                    .SetProperty(s => s.GatewayStatus, SupersededGatewayStatus)
                    .SetProperty(s => s.Description, SupersededDescription));
        }

        public static Task<bool> HasSuccessfulAsync(IDataBaseContext context, string callBackTypeLabel, string callBackId)
        {
            return context.Payments.AsNoTracking().AnyAsync(s =>
                s.CallBackTypeLabel == callBackTypeLabel &&
                s.CallBackId == callBackId &&
                s.IsSuccess == true);
        }

        public static async Task<TargetState> ReleaseForRetryAsync(IDataBaseContext context, string callBackTypeLabel, string callBackId)
        {
            if (string.IsNullOrWhiteSpace(callBackTypeLabel) || string.IsNullOrWhiteSpace(callBackId))
                return TargetState.Free;

            await SupersedePendingAsync(context, callBackTypeLabel, callBackId);
            var remaining = await context.Payments.AsNoTracking()
                .Where(s => s.CallBackTypeLabel == callBackTypeLabel &&
                            s.CallBackId == callBackId &&
                            (s.IsSuccess == true || s.IsSuccess == null && s.AppliedDate == null))
                .Select(s => s.IsSuccess)
                .ToListAsync();
            if (remaining.Any(s => s == true))
                return TargetState.Paid;
            return remaining.Count > 0 ? TargetState.Verifying : TargetState.Free;
        }

        public static BaseResultDto AlreadyPaid(string message, string callBackTypeLabel, string callBackId)
        {
            return new BaseResultDto<PaymentAlreadyPaidDto>(
                false,
                message,
                new PaymentAlreadyPaidDto { CallBackTypeLabel = callBackTypeLabel, CallBackId = callBackId },
                (int)ResultCodeEnum.PaymentAlreadyPaid);
        }

        public static async Task<BaseResultDto> GuardUserRetryAsync(
            IDataBaseContext context, string callBackTypeLabel, string callBackId, string alreadyPaidMessage)
        {
            var state = await ReleaseForRetryAsync(context, callBackTypeLabel, callBackId);
            return state switch
            {
                TargetState.Paid => AlreadyPaid(alreadyPaidMessage, callBackTypeLabel, callBackId),
                TargetState.Verifying => new BaseResultDto(false, Resource.Notification.PaymentPreviousAttemptVerifying),
                _ => null
            };
        }

        public static Task<bool> HasLiveAttemptAsync(IDataBaseContext context, string callBackTypeLabel, string callBackId)
        {
            var liveSince = DateTime.Now - PendingAttemptLifetime;
            return context.Payments.AsNoTracking().AnyAsync(s =>
                s.CallBackTypeLabel == callBackTypeLabel &&
                s.CallBackId == callBackId &&
                (s.IsSuccess == true || s.IsSuccess == null && s.AppliedDate == null && s.CreateDate >= liveSince));
        }

        public static async Task<bool> TryMarkVerifyingAsync(IDataBaseContext context, long paymentId)
        {
            var now = DateTime.UtcNow;
            var reclaimBefore = now - TransferVerifyLease;
            const string tripCheckout = nameof(PaymentCallbackTypeEnum.TripCheckout);
            var affected = await context.Payments
                .Where(s => s.Id == paymentId && s.IsSuccess == null && s.AppliedDate == null &&
                    (s.CallBackTypeLabel != TransferSettlementService.CallbackLabel && s.CallBackTypeLabel != tripCheckout ||
                     s.GatewayStatus != VerifyingGatewayStatus && s.GatewayStatus != TransferVerifyingPending ||
                     s.TransferVerificationStartedAt == null || s.TransferVerificationStartedAt < reclaimBefore))
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(s => s.TransferVerificationStartedAt, s =>
                        s.CallBackTypeLabel == TransferSettlementService.CallbackLabel || s.CallBackTypeLabel == tripCheckout
                            ? now : s.TransferVerificationStartedAt)
                    .SetProperty(s => s.GatewayStatus, s =>
                        s.GatewayStatus == TransferBankPending || s.GatewayStatus == TransferVerifyingPending ||
                        s.CallBackTypeLabel == TransferSettlementService.CallbackLabel && s.GatewayStatus == VerifyingGatewayStatus
                        ? TransferVerifyingPending : VerifyingGatewayStatus));
            return affected > 0;
        }

        public static Task<int> ClearVerifyingAsync(IDataBaseContext context, long paymentId)
        {
            return context.Payments
                .Where(s => s.Id == paymentId && s.IsSuccess == null &&
                    (s.GatewayStatus == VerifyingGatewayStatus || s.GatewayStatus == TransferVerifyingPending))
                .ExecuteUpdateAsync(setters => setters.SetProperty(s => s.GatewayStatus, s =>
                    s.GatewayStatus == TransferVerifyingPending ? TransferBankPending : (string)null));
        }
    }
}
