using Application.Services.Order.PaymentSrv.Dto;

namespace Payment.Models
{
    // دکمه‌های صفحه‌ی نتیجه‌ی پرداخت: کاربر مستقیم به همان رزرو/سفارش برمی‌گردد (موفق: جزئیات؛ ناموفق/لغو: جایی که بتواند دوباره پرداخت کند)
    public sealed record PaymentReturnLinks(string PrimaryUrl, string PrimaryLabel, string SecondaryUrl, string SecondaryLabel)
    {
        public static PaymentReturnLinks For(PaymentDto? payment, bool isSuccess, string? baseUrl, bool fromAndroid = false)
        {
            var target = ForTarget(payment, isSuccess);
            var links = target with
            {
                PrimaryUrl = AppendQuery(target.PrimaryUrl, "paymentReturn=1"),
                SecondaryUrl = AppendQuery(target.SecondaryUrl, "paymentReturn=1")
            };

            // This locator is not proof of success. The app rechecks authenticated ownership and APPLIED status.
            if (isSuccess && payment is { Id: > 0, AppliedDate: not null, IsSuccess: true } &&
                payment.CallBackTypeLabel is ("ProductOrder" or "ClinicReserve" or "GroomerReserve" or "CoachReserve" or "SchoolReserve" or "PansionReserve"))
            {
                var receipt = payment.Id.ToString(System.Globalization.CultureInfo.InvariantCulture);
                links = links with { PrimaryUrl = AppendQuery(links.PrimaryUrl, $"paymentReceipt={receipt}") };
            }

            var webBase = string.IsNullOrWhiteSpace(baseUrl) ? "https://app.pastil.pet" : baseUrl.TrimEnd('/');
            string ReturnUrl(string path)
            {
                var web = $"{webBase}/payment/return?paymentReturn=1&target={Uri.EscapeDataString(path)}";
                if (!fromAndroid) return web;
                return $"intent://app.pastil.pet{path}#Intent;scheme=https;package=pet.pastil.app;" +
                    $"S.browser_fallback_url={Uri.EscapeDataString(web)};end";
            }
            return links with { PrimaryUrl = ReturnUrl(links.PrimaryUrl), SecondaryUrl = ReturnUrl(links.SecondaryUrl) };
        }

        private static string AppendQuery(string url, string query) =>
            url + (url.Contains('?') ? "&" : "?") + query;

        private static PaymentReturnLinks ForTarget(PaymentDto? payment, bool isSuccess)
        {
            var id = System.Uri.EscapeDataString(payment?.CallBackId ?? string.Empty);
            var hasId = !string.IsNullOrWhiteSpace(payment?.CallBackId);

            switch (payment?.CallBackTypeLabel)
            {
                case Application.Services.ReservationTransferSrv.TransferSettlementService.CallbackLabel
                    when Application.Services.ReservationTransferSrv.TransferSettlementService.ParseTarget(payment.CallBackId, out var kind, out var reserveId, out _):
                    var section = kind == "school" ? "training" : kind;
                    var detail = kind is "clinic" or "coach" ? "reserve-center" : "reserve";
                    return new($"/{kind}/{detail}-{reserveId}", "بازگشت به جزئیات رزرو", $"/reserve?section={section}", "همه‌ی رزروها");
                case "ProductOrder":
                    return isSuccess && hasId
                        ? new($"/reserve/order-{id}", "مشاهده سفارش", "/", "بازگشت به اپ پاستیل")
                        : new("/basket", "بازگشت به سبد خرید", "/", "بازگشت به اپ پاستیل");

                case "PansionReserve":
                    return new(hasId ? $"/pansion/reserve-{id}" : "/reserve?section=pansion", isSuccess ? "مشاهده رزرو" : "بازگشت به رزرو و پرداخت دوباره", "/reserve?section=pansion", "همه‌ی رزروها");
                case "GroomerReserve":
                    return new(hasId ? $"/groomer/reserve-{id}" : "/reserve?section=groomer", isSuccess ? "مشاهده رزرو" : "بازگشت به رزرو و پرداخت دوباره", "/reserve?section=groomer", "همه‌ی رزروها");
                case "ClinicReserve":
                    return new(hasId ? $"/clinic/reserve-center-{id}" : "/reserve?section=clinic", isSuccess ? "مشاهده رزرو" : "بازگشت به رزرو و پرداخت دوباره", "/reserve?section=clinic", "همه‌ی رزروها");
                case "CoachReserve":
                    return new(hasId ? $"/coach/reserve-center-{id}" : "/reserve?section=coach", isSuccess ? "مشاهده رزرو" : "بازگشت به رزرو و پرداخت دوباره", "/reserve?section=coach", "همه‌ی رزروها");
                case "SchoolReserve":
                    return new(hasId ? $"/school/reserve-{id}" : "/reserve?section=training", isSuccess ? "مشاهده ثبت‌نام" : "بازگشت به ثبت‌نام و پرداخت دوباره", "/reserve?section=training", "همه‌ی رزروها");
                case "ConsultationPurchase":
                    return new(isSuccess && hasId ? $"/consultations/{id}" : "/consultations", isSuccess ? "مشاهده مشاوره" : "بازگشت به مشاوره‌ها", "/", "بازگشت به اپ پاستیل");
                case "Trip":
                    return new(hasId ? $"/trip/{id}" : "/transportation", isSuccess ? "مشاهده سفر" : "بازگشت به سفر و پرداخت دوباره", "/", "بازگشت به اپ پاستیل");
                case "TripCheckout":
                    var callbackId = payment.CallBackId ?? string.Empty;
                    var checkoutId = callbackId[(callbackId.LastIndexOf(':') + 1)..];
                    var returnPath = isSuccess && payment.AppliedDate.HasValue && payment.TripId.HasValue
                        ? $"/trip/{payment.TripId.Value}" : "/transportation";
                    if (System.Guid.TryParse(checkoutId, out var checkout))
                        returnPath += $"?tripCheckoutId={checkout:D}";
                    return new(returnPath, isSuccess ? "مشاهده سفر" : "بازگشت به پت‌رسان",
                        "/transportation", "پت‌رسان");
                case "Wallet":
                    return new("/wallet", "بازگشت به کیف پول", "/", "بازگشت به اپ پاستیل");
                case "PastilAI":
                    return new("/ai", "بازگشت به پاستیل AI", "/", "بازگشت به اپ پاستیل");
                default:
                    return new("/", "بازگشت به اپ پاستیل", "/reserve", "مشاهده رزروها و سفارش‌ها");
            }
        }
    }
}

