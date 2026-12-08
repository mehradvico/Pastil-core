using System.Threading.Tasks;

namespace Application.Services.ConsultationSrvs.ConsultationNotificationSrv.Iface
{
    public interface IConsultationNotificationService
    {
        Task NotifyPurchasedAsync(long purchaseId);

        Task NotifyExpiredRefundAsync(long purchaseId);

        Task<int> NotifyPendingPurchasesAsync();

        Task<int> NotifyEndingSoonAsync();

        Task NotifyAssignedAsync(long purchaseId, long agentUserId);

        Task NotifyTakenByColleagueAsync(long purchaseId, long takerUserId);

        Task<int> NotifyUnclaimedAsync();

        Task<int> NotifyBookingRemindersAsync();
        Task<int> NotifyOverdueChatReservationsAsync();
    }
}
