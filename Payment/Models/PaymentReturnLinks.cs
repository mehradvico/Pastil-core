using Application.Services.Order.PaymentSrv.Dto;

namespace Payment.Models
{
    // دکمه‌های صفحه‌ی نتیجه‌ی پرداخت: کاربر مستقیم به همان رزرو/سفارش برمی‌گردد (موفق: جزئیات؛ ناموفق/لغو: جایی که بتواند دوباره پرداخت کند)
    public sealed record PaymentReturnLinks(string PrimaryUrl, string PrimaryLabel, string SecondaryUrl, string SecondaryLabel)
    {
        public static PaymentReturnLinks For(PaymentDto payment, bool isSuccess, string baseUrl)
        {
            var target = ForTarget(payment, isSuccess, baseUrl);
            var links = target with
            {
                PrimaryUrl = AppendQuery(target.PrimaryUrl, "paymentReturn=1"),
                SecondaryUrl = AppendQuery(target.SecondaryUrl, "paymentReturn=1")
            };

            // This locator is not proof of success. The app rechecks authenticated ownership and APPLIED status.
            if (!isSuccess || payment is null || payment.Id <= 0 || !payment.AppliedDate.HasValue || payment.IsSuccess != true
                || payment.CallBackTypeLabel is not ("ProductOrder" or "ClinicReserve" or "GroomerReserve" or "CoachReserve" or "SchoolReserve" or "PansionReserve"))
                return links;

            var receipt = payment.Id.ToString(System.Globalization.CultureInfo.InvariantCulture);
            return links with { PrimaryUrl = AppendQuery(links.PrimaryUrl, $"paymentReceipt={receipt}") };
        }

        private static string AppendQuery(string url, string query) =>
            url + (url.Contains('?') ? "&" : "?") + query;

        private static PaymentReturnLinks ForTarget(PaymentDto payment, bool isSuccess, string baseUrl)
        {
            var site = (baseUrl ?? string.Empty).TrimEnd('/');
            string Url(string path) => site + path;
            var id = System.Uri.EscapeDataString(payment?.CallBackId ?? string.Empty);
            var hasId = !string.IsNullOrWhiteSpace(payment?.CallBackId);

            switch (payment?.CallBackTypeLabel)
            {
                case Application.Services.ReservationTransferSrv.TransferSettlementService.CallbackLabel
                    when Application.Services.ReservationTransferSrv.TransferSettlementService.ParseTarget(payment.CallBackId, out var kind, out var reserveId, out _):
                    var section = kind == "school" ? "training" : kind;
                    var detail = kind is "clinic" or "coach" ? "reserve-center" : "reserve";
                    return new(Url($"/{kind}/{detail}-{reserveId}"), "بازگشت به جزئیات رزرو", Url($"/reserve?section={section}"), "همه‌ی رزروها");
                case "ProductOrder":
                    return isSuccess && hasId
                        ? new(Url($"/reserve/order-{id}"), "مشاهده سفارش", Url("/"), "بازگشت به اپ پاستیل")
                        : new(Url("/basket"), "بازگشت به سبد خرید", Url("/"), "بازگشت به اپ پاستیل");

                case "PansionReserve":
                    return new(hasId ? Url($"/pansion/reserve-{id}") : Url("/reserve?section=pansion"), isSuccess ? "مشاهده رزرو" : "بازگشت به رزرو و پرداخت دوباره", Url("/reserve?section=pansion"), "همه‌ی رزروها");
                case "GroomerReserve":
                    return new(hasId ? Url($"/groomer/reserve-{id}") : Url("/reserve?section=groomer"), isSuccess ? "مشاهده رزرو" : "بازگشت به رزرو و پرداخت دوباره", Url("/reserve?section=groomer"), "همه‌ی رزروها");
                case "ClinicReserve":
                    return new(hasId ? Url($"/clinic/reserve-center-{id}") : Url("/reserve?section=clinic"), isSuccess ? "مشاهده رزرو" : "بازگشت به رزرو و پرداخت دوباره", Url("/reserve?section=clinic"), "همه‌ی رزروها");
                case "CoachReserve":
                    return new(hasId ? Url($"/coach/reserve-center-{id}") : Url("/reserve?section=coach"), isSuccess ? "مشاهده رزرو" : "بازگشت به رزرو و پرداخت دوباره", Url("/reserve?section=coach"), "همه‌ی رزروها");
                case "SchoolReserve":
                    return new(hasId ? Url($"/school/reserve-{id}") : Url("/reserve?section=training"), isSuccess ? "مشاهده ثبت‌نام" : "بازگشت به ثبت‌نام و پرداخت دوباره", Url("/reserve?section=training"), "همه‌ی رزروها");
                case "ConsultationPurchase":
                    return new(isSuccess && hasId ? Url($"/consultations/{id}") : Url("/consultations"), isSuccess ? "مشاهده مشاوره" : "بازگشت به مشاوره‌ها", Url("/"), "بازگشت به اپ پاستیل");
                case "Trip":
                    return new(hasId ? Url($"/trip/{id}") : Url("/transportation"), isSuccess ? "مشاهده سفر" : "بازگشت به سفر و پرداخت دوباره", Url("/"), "بازگشت به اپ پاستیل");
                case "TripCheckout":
                    var callbackId = payment.CallBackId ?? string.Empty;
                    var checkoutId = callbackId[(callbackId.LastIndexOf(':') + 1)..];
                    var returnPath = isSuccess && payment.AppliedDate.HasValue && payment.TripId.HasValue
                        ? $"/trip/{payment.TripId.Value}" : "/transportation";
                    if (System.Guid.TryParse(checkoutId, out var checkout))
                        returnPath += $"?tripCheckoutId={checkout:D}";
                    return new(Url(returnPath), isSuccess ? "مشاهده سفر" : "بازگشت به پت‌رسان",
                        Url("/transportation"), "پت‌رسان");
                case "Wallet":
                    return new(Url("/wallet"), "بازگشت به کیف پول", Url("/"), "بازگشت به اپ پاستیل");
                case "PastilAI":
                    return new(Url("/ai"), "بازگشت به پاستیل AI", Url("/"), "بازگشت به اپ پاستیل");
                default:
                    return new(Url("/"), "بازگشت به اپ پاستیل", Url("/reserve"), "مشاهده رزروها و سفارش‌ها");
            }
        }
    }
}

