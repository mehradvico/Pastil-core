using Entities.Entities.SchoolField;
using System.Linq;

namespace Application.Services.SchoolSrvs.SchoolReserveSrv
{
    public static class SchoolReserveRules
    {
        public const int AcceptanceNotRequired = 0, PendingAcceptance = 1, Accepted = 2;
        public const string AwaitingAcceptance = "مدرسهٔ مقصد هنوز ثبت‌نام منتقل‌شده را تأیید نکرده است.";

        public static IQueryable<SchoolReserve> WithServiceAccess(this IQueryable<SchoolReserve> reserves) =>
            reserves.Where(r => r.OwnerDecision == AcceptanceNotRequired || r.OwnerDecision == Accepted);

        // نام ردیف دفتر کیف پول برای برگشت وجه لغو ثبت‌نام؛ یکتا بودنش جلوی برگشت دوباره را می‌گیرد
        public static string RefundLedgerName(long reserveId) => $"SchoolReserveRefund:{reserveId}";
    }
}
