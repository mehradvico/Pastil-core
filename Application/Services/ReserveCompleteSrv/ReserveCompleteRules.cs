using System;

namespace Application.Services.ReserveCompleteSrv
{
    /// <summary>
    /// بدنه‌ی اختیاری PUT /api/Provider/{Coach|Clinic|Groomer}Reserve/Complete?id=؛ بدون بدنه رفتار قبلی حفظ می‌شود.
    /// </summary>
    public class ReserveCompleteDto
    {
        /// <summary>مبلغ نهایی خدمت (≥ ۰ و ≥ مبلغ پرداخت آنلاین)؛ خالی = قیمت رزرو.</summary>
        public double? FinalAmount { get; set; }
        /// <summary>مبلغ دریافتی در محل (۰ تا FinalAmount − پرداخت آنلاین)؛ خالی = کل باقی‌مانده (یا ۰ اگر NotReceived).</summary>
        public double? ReceivedAtVenue { get; set; }
        /// <summary>true = باقی‌مانده‌ی دریافت‌نشده بدهی مشتری می‌شود.</summary>
        public bool NotReceived { get; set; }
        /// <summary>توضیح (حداکثر ۵۰۰ کاراکتر).</summary>
        public string Detail { get; set; }
        /// <summary>Optional package edits committed atomically with completion.</summary>
        public ReserveCompletionPackageChanges PackageChanges { get; set; }
    }

    public sealed record ReserveCompleteResult(string Error, double FinalAmount, double ReceivedAtVenue, bool NotReceived, double DebtAmount, string Detail);

    // طراحی و پاسخ سؤال‌های تیم اپ: backend/Docs/RESERVE_COMPLETE_FINAL_AMOUNT_NEMAYANDE_APP_FA.md
    public static class ReserveCompleteRules
    {
        public const int MaxDetailLength = 500;
        // تلورانس گرد کردن ریال (مثل PayFromWalletAsync)
        private const double Tolerance = 0.01;

        /// <summary>
        /// The provider has already collected the venue payment. Settlement therefore pays out
        /// the online receipt minus Pastil's commission on the entire final service amount.
        /// Keep the rebate adjustment already reflected in the online site share.
        /// </summary>
        public static (double Provider, double Site) FinalShares(
            double finalAmount, double onlineAmount, double paymentPrice,
            double onlineSiteShare, decimal commissionPercent)
        {
            var percent = Math.Clamp(commissionPercent, 0m, 100m);
            var extraCommission = Math.Round(
                (decimal)Math.Max(0, finalAmount - onlineAmount) * percent / 100m,
                0, MidpointRounding.AwayFromZero);
            var site = onlineSiteShare + (double)extraCommission;
            return (paymentPrice - site, site);
        }

        /// <summary>
        /// price = قیمت رزرو، paidOnline = سهم پرداخت آنلاین از قیمت (OnlineAmount؛ تخفیف هم جزو همین سهم است).
        /// بدهی = باقی‌مانده‌ی دریافت‌نشده فقط وقتی NotReceived؛ اگر NotReceived=false و دریافتی کمتر از باقی‌مانده بود، تفاوت را ارائه‌دهنده بخشیده است.
        /// </summary>
        public static ReserveCompleteResult Evaluate(double price, double paidOnline, ReserveCompleteDto dto, double? acceptedPrice = null)
        {
            dto ??= new ReserveCompleteDto();
            var detail = string.IsNullOrWhiteSpace(dto.Detail) ? null : dto.Detail.Trim();
            if (detail != null && detail.Length > MaxDetailLength)
                return Fail(Resource.Notification.ReserveCompleteDetailTooLong);

            var final = dto.FinalAmount ?? price;
            if (double.IsNaN(final) || double.IsInfinity(final) || final < 0 || final > 1e15)
                return Fail(Resource.Notification.ReserveCompleteFinalAmountInvalid);
            if (final + Tolerance < paidOnline)
                return Fail(Resource.Notification.ReserveCompleteFinalBelowOnline);

            var remainder = Math.Max(0, final - paidOnline);
            var received = dto.ReceivedAtVenue ?? (dto.NotReceived ? 0 : remainder);
            if (double.IsNaN(received) || double.IsInfinity(received) || received < 0 || received > remainder + Tolerance)
                return Fail(Resource.Notification.ReserveCompleteReceivedInvalid);
            received = Math.Min(received, remainder);

            var debt = dto.NotReceived ? Math.Round(remainder - received, 2) : 0;
            // بدهی خودکار از کیف پول مشتری کسر می‌شود؛ پس سقفش همان باقی‌مانده‌ی قیمتی است که مشتری پذیرفته (قیمت − آنلاین).
            // هزینه‌ی اضافه بالاتر از قیمت رزرو باید در محل دریافت شود، نه بدهی.
            if (debt > Math.Max(0, (acceptedPrice ?? price) - paidOnline) + Tolerance)
                return Fail(Resource.Notification.ReserveCompleteDebtAbovePrice);
            var notReceived = dto.NotReceived && debt > 0;
            return new ReserveCompleteResult(null, final, received, notReceived, notReceived ? debt : 0, detail);
        }

        /// <summary>فقط مالک یا پرسنلِ انتخاب‌شده‌ی همان رزرو؛ userId خالی = ادمین.</summary>
        public static bool CanComplete(long? userId, long ownerId, long? assigneeUserId)
            => !userId.HasValue || userId.Value == ownerId || (assigneeUserId.HasValue && assigneeUserId.Value == userId.Value);

        private static ReserveCompleteResult Fail(string error) => new(error, 0, 0, false, 0, null);
    }
}
