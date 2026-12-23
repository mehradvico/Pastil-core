using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Application.Common.Helpers;

namespace Application.Services.Setting.NoticeSrv
{
    public static class NoticeDisplayText
    {
        private static readonly Regex Placeholder = new(@"#?\{(?<name>[a-zA-Z][a-zA-Z0-9_]*)\}");

        internal static string RegistrationVenue(string label) => label switch
        {
            NoticeTypeLabels.PansionReserveRegistered => "پانسیون",
            NoticeTypeLabels.GroomerReserveRegistered => "آرایشگاه",
            NoticeTypeLabels.ClinicReserveRegistered => "کلینیک",
            NoticeTypeLabels.CoachReserveRegistered => "مربی",
            "SchoolReserve.Registered" => "مدرسه",
            _ => null
        };

        internal static bool UsesActorName(string label) => label is
            NoticeTypeLabels.UserBankCardSubmitted or NoticeTypeLabels.UserBankCardUpdated or
            NoticeTypeLabels.PansionCommentSubmitted or NoticeTypeLabels.PastilMatchProfileSubmitted or
            NoticeTypeLabels.PastilMatchVerificationRequested or NoticeTypeLabels.PastilMatchReportSubmitted or
            NoticeTypeLabels.TripDriverRequested or NoticeTypeLabels.TripCancelledByUser or
            NoticeTypeLabels.TripVenueDropOff or NoticeTypeLabels.TripVenuePickedUp or
            NoticeTypeLabels.PansionSubmitted or NoticeTypeLabels.PansionUpdated or
            NoticeTypeLabels.StoreSubmitted or NoticeTypeLabels.StoreUpdated or
            NoticeTypeLabels.DriverSubmitted or NoticeTypeLabels.DriverUpdated or
            NoticeTypeLabels.ClinicSubmitted or NoticeTypeLabels.ClinicUpdated or
            NoticeTypeLabels.CoachSubmitted or NoticeTypeLabels.CoachUpdated or
            NoticeTypeLabels.GroomerSubmitted or NoticeTypeLabels.GroomerUpdated or NoticeTypeLabels.SchoolSubmitted or
            NoticeTypeLabels.VenueServiceSubmitted or NoticeTypeLabels.ConsultationPackageSubmitted or NoticeTypeLabels.ConsultationPackageUpdated or
            NoticeTypeLabels.ProviderOnboardingSubmitted or NoticeTypeLabels.AgencyOnboardingSubmitted or
            NoticeTypeLabels.DiscussionQuestionSubmitted or NoticeTypeLabels.DiscussionAnswerSubmitted or NoticeTypeLabels.TicketMessageSubmitted;

        public static string RenderMessage(string label, string template, IReadOnlyDictionary<string, string> metadata,
            string reserveCode = null, string actorName = null, bool isProvider = false)
        {
            var venue = RegistrationVenue(label);
            if (venue != null)
                return Registration("رزرو", reserveCode, venue, Value(metadata, "venueName") ?? Value(metadata, "pansionName"));
            if (label == NoticeTypeLabels.ProductOrderRegistered)
                return Registration("سفارش", Value(metadata, "orderCode"), "فروشگاه", Value(metadata, "storeNames"));

            var contextual = ContextualMessage(label, metadata, actorName, reserveCode);
            if (contextual != null)
                return contextual;

            var actor = Named(isProvider ? "ارائه‌دهنده" : "کاربر", Value(metadata, "actorName") ?? actorName);
            return label switch
            {
                NoticeTypeLabels.UserBankCardSubmitted => $"{actor} کارت بانکی جدیدی ثبت کرد.",
                NoticeTypeLabels.UserBankCardUpdated => $"{actor} اطلاعات کارت بانکی‌اش را تغییر داد.",
                NoticeTypeLabels.PastilMatchProfileSubmitted => $"{actor} پروفایل جدیدی در پاستیل مچ ثبت کرد.",
                NoticeTypeLabels.PastilMatchVerificationRequested => $"{actor} درخواست تأیید پروفایل پاستیل مچ را ثبت کرد.",
                NoticeTypeLabels.PastilMatchReportSubmitted => $"{actor} گزارشی در پاستیل مچ ثبت کرد.",
                _ => Render(template, metadata, reserveCode)
            };
        }

        internal static string ContextualMessage(string label, IReadOnlyDictionary<string, string> metadata, string actorName, string reserveCode = null)
        {
            var actor = Value(metadata, "actorName") ?? actorName;
            var by = By(actor);
            var applicant = Value(metadata, "applicantName") ?? actor;
            var venueName = Value(metadata, "venueName");
            var venueType = VenueType(Value(metadata, "venueKind")) ?? Value(metadata, "venue") ?? "مرکز";
            var venue = Named(venueType, venueName);
            var package = Named("بستهٔ مشاوره", Value(metadata, "packageName"));
            var productName = Value(metadata, "productName");
            var product = Named("محصول", productName == "محصول" ? null : productName);
            var trip = WithCode("درخواست پت‌رسان", reserveCode ?? Value(metadata, "reserveCode"));

            var text = label switch
            {
                NoticeTypeLabels.VenueServiceSubmitted =>
                    $"{Named("خدمت", Value(metadata, "serviceName"))} برای {venue}{by} ثبت شد. در انتظار تأیید است.",
                NoticeTypeLabels.ConsultationPackageSubmitted =>
                    $"{package} برای {venue}{by} ثبت شد. در انتظار تأیید است.",
                NoticeTypeLabels.ConsultationPackageUpdated =>
                    $"{package} در {venue}{by} ویرایش شد. در انتظار تأیید دوباره است.",
                NoticeTypeLabels.PansionSubmitted =>
                    $"درخواست {Named("پانسیون", Value(metadata, "pansionName"))}{by} برای بررسی ارسال شد.",
                NoticeTypeLabels.PansionUpdated =>
                    $"درخواست {Named("پانسیون", Value(metadata, "pansionName"))}{by} دوباره برای بررسی ارسال شد.",
                NoticeTypeLabels.StoreSubmitted =>
                    $"درخواست {Named("فروشگاه", Value(metadata, "storeName"))}{by} برای بررسی ارسال شد.",
                NoticeTypeLabels.StoreUpdated =>
                    $"درخواست {Named("فروشگاه", Value(metadata, "storeName"))}{by} دوباره برای بررسی ارسال شد.",
                NoticeTypeLabels.DriverSubmitted =>
                    $"{Named("درخواست رانندگی", Value(metadata, "driverName") ?? actor)} برای بررسی ارسال شد.",
                NoticeTypeLabels.DriverUpdated =>
                    $"{Named("درخواست رانندگی", Value(metadata, "driverName") ?? actor)} دوباره برای بررسی ارسال شد.",
                NoticeTypeLabels.ClinicSubmitted or NoticeTypeLabels.CoachSubmitted or NoticeTypeLabels.GroomerSubmitted or NoticeTypeLabels.SchoolSubmitted =>
                    $"درخواست {Named(VenueType(label.Split('.')[0]), venueName)}{by} برای بررسی ارسال شد.",
                NoticeTypeLabels.ClinicUpdated or NoticeTypeLabels.CoachUpdated or NoticeTypeLabels.GroomerUpdated =>
                    $"{Named(VenueType(label.Split('.')[0]), venueName)}{by} ویرایش شد. در انتظار تأیید دوباره است.",
                NoticeTypeLabels.ProviderOnboardingSubmitted =>
                    $"درخواست {Named("ارائه‌دهندگی", applicant)} برای بررسی ارسال شد.",
                NoticeTypeLabels.AgencyOnboardingSubmitted =>
                    $"درخواست {Named(VenueType(Value(metadata, "role")) ?? "نمایندگی", Value(metadata, "businessName"))}{By(applicant)} برای بررسی ارسال شد.",
                NoticeTypeLabels.PansionCommentSubmitted =>
                    $"نظر جدید برای {Named("پانسیون", Value(metadata, "pansionName"))}{by} ثبت شد.",
                NoticeTypeLabels.ProductImageSuggestionSubmitted =>
                    $"عکس پیشنهادی {product} از {Named("فروشگاه", Value(metadata, "storeName"))} برای بررسی ارسال شد.",
                NoticeTypeLabels.DiscussionQuestionSubmitted =>
                    $"پرسش جدید دربارهٔ {product}{by} ثبت شد. در انتظار بررسی است.",
                NoticeTypeLabels.DiscussionAnswerSubmitted =>
                    $"پاسخ جدید به پرسش {product}{by} ثبت شد. در انتظار بررسی است.",
                NoticeTypeLabels.TicketMessageSubmitted =>
                    $"پیام تازه در {Named("تیکت", Value(metadata, "ticketName"))}{by} ثبت شد.",
                NoticeTypeLabels.TripDriverRequested => $"{trip}{by} ثبت شد.",
                NoticeTypeLabels.TripCancelledByUser => $"{trip}{by} لغو شد.",
                NoticeTypeLabels.TripVenueDropOff => $"{Driver(metadata, actor)} {Named("پت", Value(metadata, "petName"))} را به {venue} تحویل داد. زمان انتظار شروع شد. {trip}.",
                NoticeTypeLabels.TripVenuePickedUp => $"{Driver(metadata, actor)} {Named("پت", Value(metadata, "petName"))} را از {venue} تحویل گرفت و به سمت صاحب پت در حرکت است.{WaitingPrice(metadata)} {trip}.",
                _ => null
            };

            return text?.Length > 1000 ? text[..999].TrimEnd() + "…" : text;
        }

        public static string Render(string template, IReadOnlyDictionary<string, string> metadata, string reserveCode = null)
        {
            return Placeholder.Replace(template ?? string.Empty, match =>
            {
                var name = match.Groups["name"].Value;
                var value = name.ToLowerInvariant() switch
                {
                    "referenceid" or "reserveid" or "reservecode" => reserveCode,
                    "orderid" => Value(metadata, "orderCode"),
                    _ when name.EndsWith("Id", StringComparison.OrdinalIgnoreCase) || name.EndsWith("Url", StringComparison.OrdinalIgnoreCase) => null,
                    _ => Value(metadata, name)
                };
                if (value == null)
                    return string.Empty;
                return match.Value.StartsWith('#') && value != ReservationPublicCode.Missing ? "#" + value : value;
            }).Trim();
        }

        private static string Registration(string subject, string code, string venue, string venueName)
        {
            var number = string.IsNullOrWhiteSpace(code) || code == ReservationPublicCode.Missing ? string.Empty : $" شماره {code}";
            var source = string.IsNullOrWhiteSpace(venueName) ? string.Empty : $" از {Named(venue, venueName)}";
            return $"{subject} جدید{number}{source} ثبت شد.";
        }

        private static string Named(string subject, string name) =>
            string.IsNullOrWhiteSpace(name) ? subject : $"{subject} «{name.Trim()}»";

        private static string By(string name) =>
            string.IsNullOrWhiteSpace(name) ? string.Empty : $" توسط «{name.Trim()}»";

        private static string WithCode(string subject, string code) =>
            string.IsNullOrWhiteSpace(code) || code == ReservationPublicCode.Missing ? subject : $"{subject} شماره {code}";

        private static string Driver(IReadOnlyDictionary<string, string> metadata, string actorName)
        {
            var name = Value(metadata, "driverName");
            return Named("راننده", name is null or "پت‌رسان" ? actorName : name);
        }

        private static string WaitingPrice(IReadOnlyDictionary<string, string> metadata) =>
            Value(metadata, "waitingPrice") is string price ? $" هزینهٔ انتظار {price} تومان است." : string.Empty;

        private static string VenueType(string kind) => kind?.Trim().ToLowerInvariant() switch
        {
            "clinic" => "کلینیک",
            "groomer" => "آرایشگاه",
            "coach" => "مربی",
            "pansion" => "پانسیون",
            "store" => "فروشگاه",
            "school" => "مدرسه",
            _ => null
        };

        internal static string Value(IReadOnlyDictionary<string, string> metadata, string key) =>
            metadata != null && metadata.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value) ? value : null;
    }
}
