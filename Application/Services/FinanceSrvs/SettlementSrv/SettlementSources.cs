using Application.Common.Enumerable;
using Entities.Entities;
using Entities.Entities.ServiceCatalogField;
using Entities.Entities.PansionField;
using Entities.Entities.SchoolField;
using Persistence.Interface;
using System.Collections.Generic;
using System.Linq;

namespace Application.Services.FinanceSrvs.SettlementSrv
{
    /// <summary>
    /// تعریف یگانه‌ی «چه ردیف‌هایی قابل تسویه‌اند». هم ثبت تسویه (SettlementService) و هم محاسبه‌ی مانده‌ها (ProviderFinanceService)
    /// از همین‌جا می‌خوانند تا عددی که ادمین می‌بیند دقیقاً همان چیزی باشد که تسویه می‌شود.
    /// فیلتر Permitted عمداً اینجا نیست: مصرف‌کننده تصمیم می‌گیرد مانده (false) یا تسویه‌شده (true) را بخواهد.
    /// </summary>
    public static class SettlementSources
    {
        internal static IReadOnlyList<SettlementKindEnum> ActivityKinds { get; } = System.Array.AsReadOnly(new[]
        {
            SettlementKindEnum.Store, SettlementKindEnum.Groomer, SettlementKindEnum.Clinic, SettlementKindEnum.Coach,
            SettlementKindEnum.School, SettlementKindEnum.Pansion, SettlementKindEnum.Consultation,
        });

        /// <summary>
        /// رزرو پانسیون/مهد: پرداخت‌شده، لغونشده، «تکمیل‌شده» و تأییدشده توسط مرکز (یا بدون نیاز به تأیید).
        /// رزروی که هنوز منتظر تأیید است ممکن است رد/منقضی شود و پولش به کیف پول برگردد؛ پس وارد استخر تسویه نمی‌شود.
        /// </summary>
        internal static IQueryable<PansionReserve> SettleablePansionReserves(IDataBaseContext context)
        {
            var complete = (long)Application.Common.Enumerable.Code.PansionReserveStatusEnum.PansionReserveState_Complete;
            var notRequired = (int)Application.Common.Enumerable.Code.PansionReserveOwnerDecisionEnum.NotRequired;
            var approved = (int)Application.Common.Enumerable.Code.PansionReserveOwnerDecisionEnum.Approved;
            return context.PansionReserves
                .Where(r => r.IsReserved && !r.IsCancel && r.FinalCommissionApplied && r.StatusId == complete
                            && (r.OwnerDecision == notRequired || r.OwnerDecision == approved));
        }

        /// <summary>
        /// رزرو پانسیون‌های قدیمیِ بدون ارائه‌دهنده که فقط زیر نمایندگی‌اند؛ در مجموع همان نمایندگی حساب می‌شوند.
        /// پانسیونِ دارای ProviderId در استخر جدای «پانسیون» است (ProviderPansionReserves) تا دوبار شمرده نشود.
        /// </summary>



        /// <summary>رزرو همه‌ی پانسیون‌های ارائه‌دهنده (Pansion.ProviderId، با یا بدون نمایندگی)؛ استخر جدای «پانسیون» (SettlementKindEnum.Pansion).</summary>
        public static IQueryable<PansionReserve> ProviderPansionReserves(IDataBaseContext context, long providerId)
            => SettleablePansionReserves(context).Where(r => r.Pansion.ProviderId == providerId);

        public static IQueryable<PansionReserve> ProviderPansionReserves(IDataBaseContext context, IReadOnlyCollection<long> providerIds)
            => SettleablePansionReserves(context).Where(r => r.Pansion.ProviderId != null && providerIds.Contains(r.Pansion.ProviderId.Value));

        /// <summary>مشاوره‌ی آنلاین: فقط «تکمیل‌شده» (بعد از آن دیگر قابل بازپرداخت نیست).</summary>



        /// <summary>مشاوره‌ی آنلاین کلینیک‌های مستقل: فقط «تکمیل‌شده» (مثل نمایندگی قدیمی).</summary>
        public static IQueryable<ConsultationPurchase> ProviderConsultationPurchases(IDataBaseContext context, IReadOnlyCollection<long> providerIds)
        {
            var completed = (int)ConsultationPurchaseStatusEnum.Completed;
            return context.ConsultationPurchases
                .Where(p => p.ProviderId != null && providerIds.Contains(p.ProviderId.Value) && p.Status == completed && (p.ProviderShare != 0 || p.SiteShare != 0));
        }

        public static IQueryable<ConsultationPurchase> ClinicConsultationPurchases(IDataBaseContext context, IReadOnlyCollection<long> clinicIds)
        {
            var completed = (int)ConsultationPurchaseStatusEnum.Completed;
            return context.ConsultationPurchases
                .Where(p => p.ClinicId != null && clinicIds.Contains(p.ClinicId.Value) && p.Status == completed && (p.ProviderShare != 0 || p.SiteShare != 0));
        }

        /// <summary>مشاوره‌ی آنلاین مربی‌های مستقل: فقط «تکمیل‌شده».</summary>
        public static IQueryable<ConsultationPurchase> CoachConsultationPurchases(IDataBaseContext context, IReadOnlyCollection<long> coachIds)
        {
            var completed = (int)ConsultationPurchaseStatusEnum.Completed;
            return context.ConsultationPurchases
                .Where(p => p.CoachId != null && coachIds.Contains(p.CoachId.Value) && p.Status == completed && (p.ProviderShare != 0 || p.SiteShare != 0));
        }

        /// <summary>
        /// ثبت‌نام همه‌ی مدرسه‌های ارائه‌دهنده (School.ProviderId)؛ استخر جدای «مدرسه» (SettlementKindEnum.School، ۲۰۲۶-۱۰-۲۷).
        /// لینک تسویه همان SettlementReservation.SchoolReserveId است.
        /// </summary>
        public static IQueryable<SchoolReserve> ProviderSchoolReserves(IDataBaseContext context, long providerId)
            => SettleableSchoolReserves(context).Where(r => r.SchoolCourse.School.ProviderId == providerId);

        public static IQueryable<SchoolReserve> ProviderSchoolReserves(IDataBaseContext context, IReadOnlyCollection<long> providerIds)
            => SettleableSchoolReserves(context).Where(r => r.SchoolCourse.School.ProviderId != null
                && providerIds.Contains(r.SchoolCourse.School.ProviderId.Value));

        internal static IQueryable<SchoolReserve> SettleableSchoolReserves(IDataBaseContext context)
            => context.SchoolReserves.Where(r => r.IsReserved && !r.IsCancel && r.FinalCommissionApplied
                && r.StatusId == (int)Application.Common.Enumerable.Code.SchoolReserveStatusEnum.Complete);

        /// <summary>رزرو آرایشگاه: فقط «تکمیل‌شده»، پرداخت‌شده و لغونشده (بعد از تکمیل دیگر خطر لغو/برگشت وجه ندارد).</summary>
        public static IQueryable<Entities.Entities.GroomerField.GroomerReserve> GroomerReserves(IDataBaseContext context, IReadOnlyCollection<long> groomerIds)
        {
            var complete = (int)Application.Services.GroomerSrvs.GroomerReserveSrv.GroomerReserveStatusEnum.Complete;
            return context.GroomerReserves
                .Where(r => r.IsReserved && !r.IsCancel && r.FinalCommissionApplied && r.Status == complete && groomerIds.Contains(r.GroomerId));
        }

        public static IQueryable<Entities.Entities.ClinicField.ClinicReserve> ClinicReserves(IDataBaseContext context, IReadOnlyCollection<long> clinicIds)
        {
            var complete = (int)Application.Services.ClinicSrvs.ClinicReserveSrv.ClinicReserveStatusEnum.Complete;
            return context.ClinicReserves
                .Where(r => r.IsReserved && !r.IsCancel && r.FinalCommissionApplied && r.Status == complete && clinicIds.Contains(r.ClinicId));
        }
        public static IQueryable<Entities.Entities.CoachField.CoachReserve> CoachReserves(IDataBaseContext context, IReadOnlyCollection<long> coachIds)
        {
            var complete = (int)Application.Services.CoachSrvs.CoachReserveSrv.CoachReserveStatusEnum.Complete;
            return context.CoachReserves
                .Where(r => r.IsReserved && !r.IsCancel && r.FinalCommissionApplied && r.Status == complete && coachIds.Contains(r.CoachId));
        }

        /// <summary>سفارش فروشگاه‌ها؛ سفارشی که چند فروشگاه‌ِ یک ارائه‌دهنده دارد فقط یک‌بار شمرده می‌شود.</summary>
        public static IQueryable<ProductOrder> CompletedStoreOrders(IDataBaseContext context)
            => context.ProductOrders
                .Where(o => !o.Deleted && o.IsPaid && o.UserReceived != false
                    && o.ProductOrderStatusId == (long)Application.Common.Enumerable.ProductOrderStatusEnum.ProductOrderStatus_Delivered
                    && o.ProductOrderStateId != (long)Application.Common.Enumerable.ProductOrderStateEnum.ProductOrderState_Canceled
                    && (o.StoreShare != 0 || o.SiteShare != 0));

        // An order-wide share is safe only when every store belongs to the same provider.
        // Multi-provider orders have no persisted per-provider allocation yet.
        public static IQueryable<ProductOrder> StoreOrders(IDataBaseContext context, IReadOnlyCollection<long> storeIds)
            => CompletedStoreOrders(context)
                .Where(o => o.ProductOrderStores.Any(s => !s.Deleted && storeIds.Contains(s.StoreId))
                    && o.ProductOrderStores.Where(s => !s.Deleted).Select(s => s.Store.ProviderId ?? -1).Distinct().Count() == 1
                    && !o.ProductOrderStores.Any(s => !s.Deleted && s.Store.ProviderId == null)
                    && (o.Permitted || context.SettlementStores.Any(l => l.ProductOrderId == o.Id) || System.Math.Abs(o.PaymentPrice - o.StoreShare - o.SiteShare) <= 0.01));

        public static IQueryable<ProductOrder> InconsistentStoreOrders(IDataBaseContext context, IReadOnlyCollection<long> storeIds)
            => CompletedStoreOrders(context)
                .Where(o => !o.Permitted && !context.SettlementStores.Any(l => l.ProductOrderId == o.Id) && o.ProductOrderStores.Any(s => !s.Deleted && storeIds.Contains(s.StoreId))
                    && System.Math.Abs(o.PaymentPrice - o.StoreShare - o.SiteShare) > 0.01);

        public static IQueryable<ProductOrder> UnallocatedStoreOrders(IDataBaseContext context, IReadOnlyCollection<long> storeIds)
            => CompletedStoreOrders(context)
                .Where(o => !o.Permitted && !context.SettlementStores.Any(l => l.ProductOrderId == o.Id) && o.ProductOrderStores.Any(s => !s.Deleted && storeIds.Contains(s.StoreId))
                    && (o.ProductOrderStores.Where(s => !s.Deleted).Select(s => s.Store.ProviderId ?? -1).Distinct().Count() > 1
                        || o.ProductOrderStores.Any(s => !s.Deleted && s.Store.ProviderId == null)));
    }
}
