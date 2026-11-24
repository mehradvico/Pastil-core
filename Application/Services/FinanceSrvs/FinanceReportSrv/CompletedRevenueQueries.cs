using Application.Common.Enumerable;
using Application.Common.Enumerable.Code;
using Entities.Entities;
using Entities.Entities.ClinicField;
using Entities.Entities.CoachField;
using Entities.Entities.GroomerField;
using Entities.Entities.PansionField;
using Entities.Entities.PastilAIField;
using Entities.Entities.SchoolField;
using System;
using System.Linq;

namespace Application.Services.FinanceSrvs.FinanceReportSrv
{
    // One fact per fulfilled purchase, regardless of payment attempts, wallet use or package count.
    public sealed class CompletedRevenueFact
    {
        public string OrderId { get; set; }
        public DateTime CompletedAt { get; set; }
        public double GrossAmount { get; set; }
        public double SiteShare { get; set; }
    }

    public static class CompletedRevenueQueries
    {
        // Delivered legacy orders predate UserReceived. An explicit negative receipt remains excluded.
        public static IQueryable<CompletedRevenueFact> Orders(IQueryable<ProductOrder> rows) => rows
            .Where(x => x.IsPaid && !x.Deleted && x.UserReceived != false
                && x.ProductOrderStatusId == (long)ProductOrderStatusEnum.ProductOrderStatus_Delivered
                && x.ProductOrderStateId != (long)ProductOrderStateEnum.ProductOrderState_Canceled)
            .Select(x => new CompletedRevenueFact { OrderId = x.Id, CompletedAt = x.UserReceivedDate ?? x.CreateDate,
                GrossAmount = x.PaymentPrice, SiteShare = x.SiteShare });

        // Completed status is the source of truth. Some historical completions have no DoneDate.
        // Price is a fallback only for records completed before independent FinalAmount was introduced.
        public static IQueryable<CompletedRevenueFact> Clinics(IQueryable<ClinicReserve> rows) => rows
            .Where(x => x.IsReserved && !x.IsCancel && x.Status == 2)
            .Select(x => new CompletedRevenueFact { CompletedAt = x.DoneDate ?? x.CreateDate,
                GrossAmount = x.FinalAmount ?? x.Price, SiteShare = x.SiteShare });
        public static IQueryable<CompletedRevenueFact> Groomers(IQueryable<GroomerReserve> rows) => rows
            .Where(x => x.IsReserved && !x.IsCancel && x.Status == 2)
            .Select(x => new CompletedRevenueFact { CompletedAt = x.DoneDate ?? x.CreateDate,
                GrossAmount = x.FinalAmount ?? x.Price, SiteShare = x.SiteShare });
        public static IQueryable<CompletedRevenueFact> Coaches(IQueryable<CoachReserve> rows) => rows
            .Where(x => x.IsReserved && !x.IsCancel && x.Status == 2)
            .Select(x => new CompletedRevenueFact { CompletedAt = x.DoneDate ?? x.CreateDate,
                GrossAmount = x.FinalAmount ?? x.Price, SiteShare = x.SiteShare });
        public static IQueryable<CompletedRevenueFact> Pansions(IQueryable<PansionReserve> rows) => rows
            .Where(x => x.IsReserved && !x.IsCancel && x.StatusId == (long)PansionReserveStatusEnum.PansionReserveState_Complete)
            .Select(x => new CompletedRevenueFact { CompletedAt = x.DoneDate ?? x.CreateDate,
                GrossAmount = x.FinalAmount ?? x.Price, SiteShare = x.SiteShare });
        public static IQueryable<CompletedRevenueFact> Schools(IQueryable<SchoolReserve> rows) => rows
            .Where(x => x.IsReserved && !x.IsCancel && x.StatusId == (long)SchoolReserveStatusEnum.Complete)
            .Select(x => new CompletedRevenueFact { CompletedAt = x.DoneDate ?? x.CreateDate,
                GrossAmount = x.FinalAmount ?? x.Price, SiteShare = x.SiteShare });
        // Each consultation purchase belongs to exactly one owner; count it once independently of venue reserves.
        public static IQueryable<CompletedRevenueFact> Consultations(IQueryable<ConsultationPurchase> rows) => rows
            .Where(x => x.Status == (int)ConsultationPurchaseStatusEnum.Completed)
            .Select(x => new CompletedRevenueFact { CompletedAt = (x.OnlineSession != null ? x.OnlineSession.EndDate : null) ?? x.ExpireDate ?? x.StartDate ?? x.CreateDate,
                GrossAmount = x.Price, SiteShare = x.SiteShare });

        public static IQueryable<CompletedRevenueFact> Trips(IQueryable<Trip> rows) => rows
            .Where(x => x.IsPaid && x.TripStatusId == (long)TripStatusEnum.TripStatus_Compeleted)
            .Select(x => new CompletedRevenueFact { CompletedAt = x.ProgressUpdateDate ?? x.TripStartDateTime ?? x.CreateDate,
                GrossAmount = x.PaymentPrice, SiteShare = x.SiteShare });

        // Subscription fulfillment is successful activation, not the end of the subscription term.
        // AI stores UTC timestamps; the other domains store business-local timestamps (Tehran).
        public static IQueryable<CompletedRevenueFact> Ai(IQueryable<PastilAiSubscription> rows) => rows
            .Where(x => x.ClubRewardRedemptionId == null && x.PaymentId != null && x.Payment != null
                && x.Payment.IsSuccess == true && x.Payment.UserId == x.UserId
                && x.Payment.CallBackTypeLabel == "PastilAI" && x.Payment.CallBackId == x.Id.ToString()
                && x.StartDateUtc != null
                && (x.Status == PastilAiSubscriptionStatus.Active || x.Status == PastilAiSubscriptionStatus.Expired))
            .Select(x => new CompletedRevenueFact { CompletedAt = x.StartDateUtc.Value.AddMinutes(210),
                // PriceSnapshot was saved after rebate by PastilAiPlanService; do not deduct it again.
                GrossAmount = (double)x.PriceSnapshot, SiteShare = (double)x.PriceSnapshot });

        public static IQueryable<CompletedRevenueFact> InPeriod(IQueryable<CompletedRevenueFact> rows,
            DateTime? fromInclusive, DateTime? toExclusive)
        {
            if (fromInclusive.HasValue) rows = rows.Where(x => x.CompletedAt >= fromInclusive.Value);
            if (toExclusive.HasValue) rows = rows.Where(x => x.CompletedAt < toExclusive.Value);
            return rows;
        }
    }
}
