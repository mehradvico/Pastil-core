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
            NoticeTypeLabels.TripDriverRequested or NoticeTypeLabels.TripCancelledByUser;

        public static string RenderMessage(string label, string template, IReadOnlyDictionary<string, string> metadata,
            string reserveCode = null, string actorName = null, bool isProvider = false)
        {
            var venue = RegistrationVenue(label);
            if (venue != null)
                return Registration("رزرو", reserveCode, venue, Value(metadata, "venueName") ?? Value(metadata, "pansionName"));
            if (label == NoticeTypeLabels.ProductOrderRegistered)
                return Registration("سفارش", Value(metadata, "orderCode"), "فروشگاه", Value(metadata, "storeNames"));

            var actor = Named(isProvider ? "ارائه‌دهنده" : "کاربر", actorName);
            return label switch
            {
                NoticeTypeLabels.UserBankCardSubmitted => $"{actor} کارت بانکی جدیدی ثبت کرد.",
                NoticeTypeLabels.UserBankCardUpdated => $"{actor} اطلاعات کارت بانکی‌اش را تغییر داد.",
                NoticeTypeLabels.PansionCommentSubmitted => $"{actor} نظر جدیدی برای پانسیون ثبت کرد.",
                NoticeTypeLabels.PastilMatchProfileSubmitted => $"{actor} پروفایل جدیدی در پاستیل مچ ثبت کرد.",
                NoticeTypeLabels.PastilMatchVerificationRequested => $"{actor} درخواست تأیید پروفایل پاستیل مچ را ثبت کرد.",
                NoticeTypeLabels.PastilMatchReportSubmitted => $"{actor} گزارشی در پاستیل مچ ثبت کرد.",
                NoticeTypeLabels.TripDriverRequested => $"{actor} درخواست راننده ثبت کرد.",
                NoticeTypeLabels.TripCancelledByUser => $"{actor} سفر را لغو کرد.",
                _ => Render(template, metadata, reserveCode)
            };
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

        private static string Value(IReadOnlyDictionary<string, string> metadata, string key) =>
            metadata.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value) ? value : null;
    }
}
