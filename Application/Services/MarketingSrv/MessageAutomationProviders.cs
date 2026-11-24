using Application.Common.Enumerable.Code;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Application.Services.MarketingSrv
{
    public partial class MessageAutomationService
    {
        private async Task CollectProvidersAsync(DateTime now, CancellationToken ct)
        {
            var from = now.AddDays(-1);
            var enrollments = await _context.SchoolReserves.AsNoTracking()
                .Where(r => r.IsReserved && !r.IsCancel && r.StatusId == (int)SchoolReserveStatusEnum.Paid &&
                    (r.CreateDate >= from || _context.Payments.Any(p => p.IsSuccess == true && p.CallBackTypeLabel == "SchoolReserve" && p.CallBackId == r.Id.ToString() && p.CreateDate >= from)))
                .Select(r => new { r.Id, r.BookerId, Pet = r.UserPet.Name, Course = r.SchoolCourse.Name,
                    OwnerId = r.SchoolCourse.School.Provider.UserId,
                    r.SchoolCourse.Capacity, Enrolled = r.SchoolCourse.SchoolReserves.Count(s => s.IsReserved && !s.IsCancel) }).ToListAsync(ct);
            foreach (var r in enrollments)
            {
                Add("PushAutomationAFT13", r.BookerId, "school-enrolled:" + r.Id, "/reserve", tokens: new[] { r.Pet, r.Course });
                Add("PushAutomationPRV12", r.OwnerId, "school-enrolled:" + r.Id, "/operator",
                    tokens: new[] { r.Pet, r.Course, r.Capacity.HasValue ? Math.Max(0, r.Capacity.Value - r.Enrolled).ToString() : "بدون محدودیت" });
            }
            var settlements = await _context.Settlements.AsNoTracking()
                .Where(s => s.CreateDate >= from && s.PaidPrice > 0 && s.TrackingCode != null && s.TrackingCode != "")
                .Select(s => new { s.Id, s.PaidPrice, UserId = s.ProviderId != null ? s.Provider.UserId : s.UserBankCard.UserId }).ToListAsync(ct);
            foreach (var s in settlements)
                Add("PushAutomationPRV7", s.UserId, "settlement:" + s.Id, "/operator", tokens: new[] { MessageAutomationRules.Amount(s.PaidPrice) });

            await CollectProviderProfileRemindersAsync(now, ct);
            await CollectReviewNotificationsAsync(now, ct);
            await CollectWeeklyProviderStatsAsync(now, ct);
            await CollectPartnerReferralsAsync(now, ct);
        }

        private async Task CollectPartnerReferralsAsync(DateTime now, CancellationToken ct)
        {
            var recent = await _context.Users.AsNoTracking().Where(u => !u.Deleted && u.CreateDate >= now.AddDays(-1) &&
                (u.ReferredByClinicId != null || u.ReferredByStoreId != null))
                .Select(u => new { u.Id, u.ReferredByClinicId, u.ReferredByStoreId }).ToListAsync(ct);
            var tehran = MarketingQuietHours.TehranNow();
            var calendar = new System.Globalization.PersianCalendar();
            var month = calendar.ToDateTime(calendar.GetYear(tehran), calendar.GetMonth(tehran), 1, 0, 0, 0, 0).AddMinutes(-210);
            var monthStart = DateTime.SpecifyKind(month, DateTimeKind.Utc).ToLocalTime();
            foreach (var group in recent.Where(u => u.ReferredByClinicId != null).GroupBy(u => u.ReferredByClinicId.Value))
            {
                var venue = await _context.Clinics.AsNoTracking().Where(v => v.Id == group.Key && !v.Deleted && v.Active && v.Approved)
                    .Select(v => new { v.Name, v.OwnerId }).FirstOrDefaultAsync(ct);
                if (venue == null) continue;
                var count = await _context.Users.CountAsync(u => !u.Deleted && u.ReferredByClinicId == group.Key && u.CreateDate >= monthStart, ct);
                Add("PushAutomationPRV13", venue.OwnerId, $"partner-referral:clinic:{group.Key}:{group.Max(u => u.Id)}", "/operator", marketing: true,
                    tokens: new[] { venue.Name, count.ToString() });
            }
            foreach (var group in recent.Where(u => u.ReferredByStoreId != null).GroupBy(u => u.ReferredByStoreId.Value))
            {
                var store = await _context.Stores.AsNoTracking().Where(v => v.Id == group.Key && !v.Deleted && v.Active)
                    .Select(v => new { v.Name, Users = v.Users.Select(u => u.Id).ToList() }).FirstOrDefaultAsync(ct);
                if (store == null) continue;
                var count = await _context.Users.CountAsync(u => !u.Deleted && u.ReferredByStoreId == group.Key && u.CreateDate >= monthStart, ct);
                foreach (var user in store.Users.Distinct())
                    Add("PushAutomationPRV13", user, $"partner-referral:store:{group.Key}:{group.Max(u => u.Id)}", "/sellerProfile", marketing: true,
                        tokens: new[] { store.Name, count.ToString() });
            }
        }

        private sealed record WeeklyVenue(string Kind, long Id, long OwnerId, double Rate, int Reservations, double Sales);
        private async Task CollectWeeklyProviderStatsAsync(DateTime now, CancellationToken ct)
        {
            var tehran = MarketingQuietHours.TehranNow();
            if (tehran.DayOfWeek != DayOfWeek.Saturday || tehran.Hour < 10 || tehran.Hour >= 12) return;
            var from = now.AddDays(-7);
            var venues = new List<WeeklyVenue>();
            venues.AddRange(await _context.Clinics.AsNoTracking().Where(v => v.Active && v.Approved && !v.Deleted)
                .Select(v => new WeeklyVenue("clinic", v.Id, v.OwnerId, v.RateAvg,
                    _context.ClinicReserves.Count(r => r.ClinicId == v.Id && r.IsReserved && !r.IsCancel && r.CreateDate >= from),
                    _context.ClinicReserves.Where(r => r.ClinicId == v.Id && r.IsReserved && !r.IsCancel && r.CreateDate >= from).Sum(r => (double?)r.Price) ?? 0)).ToListAsync(ct));
            venues.AddRange(await _context.Coaches.AsNoTracking().Where(v => v.Active && v.Approved && !v.Deleted)
                .Select(v => new WeeklyVenue("coach", v.Id, v.OwnerId, v.RateAvg,
                    _context.CoachReserves.Count(r => r.CoachId == v.Id && r.IsReserved && !r.IsCancel && r.CreateDate >= from),
                    _context.CoachReserves.Where(r => r.CoachId == v.Id && r.IsReserved && !r.IsCancel && r.CreateDate >= from).Sum(r => (double?)r.Price) ?? 0)).ToListAsync(ct));
            venues.AddRange(await _context.Groomers.AsNoTracking().Where(v => v.Active && v.Approved && !v.Deleted)
                .Select(v => new WeeklyVenue("groomer", v.Id, v.OwnerId, v.RateAvg,
                    _context.GroomerReserves.Count(r => r.GroomerId == v.Id && r.IsReserved && !r.IsCancel && r.CreateDate >= from),
                    _context.GroomerReserves.Where(r => r.GroomerId == v.Id && r.IsReserved && !r.IsCancel && r.CreateDate >= from).Sum(r => (double?)r.Price) ?? 0)).ToListAsync(ct));
            venues.AddRange(await _context.Pansions.AsNoTracking().Where(v => v.Active && v.Approve && !v.Deleted)
                .Select(v => new WeeklyVenue("pansion", v.Id, v.Provider.UserId, v.RateAvg,
                    _context.PansionReserves.Count(r => r.PansionId == v.Id && r.IsReserved && !r.IsCancel && r.CreateDate >= from),
                    _context.PansionReserves.Where(r => r.PansionId == v.Id && r.IsReserved && !r.IsCancel && r.CreateDate >= from).Sum(r => (double?)r.Price) ?? 0)).ToListAsync(ct));
            venues.AddRange(await _context.Schools.AsNoTracking().Where(v => v.Active && v.Approve && !v.Deleted)
                .Select(v => new WeeklyVenue("school", v.Id, v.Provider.UserId, v.RateAvg,
                    _context.SchoolReserves.Count(r => r.SchoolCourse.SchoolId == v.Id && r.IsReserved && !r.IsCancel && r.CreateDate >= from),
                    _context.SchoolReserves.Where(r => r.SchoolCourse.SchoolId == v.Id && r.IsReserved && !r.IsCancel && r.CreateDate >= from).Sum(r => (double?)r.Price) ?? 0)).ToListAsync(ct));
            var stores = await _context.Stores.AsNoTracking().Where(v => v.Active && v.Approved && !v.Deleted)
                .Select(v => new { v.Id, v.RateAvg, Users = v.Users.Select(u => u.Id).ToList(),
                    Orders = _context.ProductOrderStores.Count(s => s.StoreId == v.Id && !s.Deleted && s.ProductOrder.IsPaid && !s.ProductOrder.Deleted && s.ProductOrder.CreateDate >= from),
                    Sales = _context.ProductOrderStores.Where(s => s.StoreId == v.Id && !s.Deleted && s.ProductOrder.IsPaid && !s.ProductOrder.Deleted && s.ProductOrder.CreateDate >= from).Sum(s => (double?)s.Price) ?? 0 }).ToListAsync(ct);
            foreach (var store in stores)
                venues.AddRange(store.Users.Distinct().Select(u => new WeeklyVenue("store", store.Id, u, store.RateAvg, store.Orders, store.Sales)));
            foreach (var venue in venues)
            {
                var prefix = "/" + venue.Kind + "/";
                var suffix = "-" + venue.Id;
                var utcFrom = DateTime.UtcNow.AddDays(-7);
                var storePath = "/store/petshop/" + venue.Id;
                var clothingPath = "/store/clothing-store/" + venue.Id;
                var visits = await _context.UserActivityEvents.CountAsync(e => e.Type == "screen" && e.CreateDate >= utcFrom &&
                    (venue.Kind == "store" ? e.Screen == storePath || e.Screen == clothingPath : e.Screen.StartsWith(prefix) && e.Screen.EndsWith(suffix)), ct);
                Add("PushAutomationPRV8", venue.OwnerId, $"provider-week:{venue.Kind}:{venue.Id}:{MessageAutomationRules.DateKey(tehran)}", venue.Kind == "store" ? "/sellerProfile" : "/operator", marketing: true, priority: 60,
                    tokens: new[] { visits.ToString(), venue.Reservations.ToString(), venue.Rate.ToString("0.#"), MessageAutomationRules.Amount(venue.Sales) });
            }
        }

        private sealed record ProviderProfile(string Kind, long Id, long UserId, string Name);
        private async Task CollectProviderProfileRemindersAsync(DateTime now, CancellationToken ct)
        {
            var from = now.AddDays(-14);
            var until = now.AddDays(-1);
            var list = new List<ProviderProfile>();
            list.AddRange(await _context.Clinics.AsNoTracking().Where(v => !v.Deleted && v.Active && v.Approved && v.CreateDate >= from && v.CreateDate <= until &&
                (!v.ClinicServices.Any(s => s.Active && !s.Deleted) || !v.ClinicTimes.Any()))
                .Select(v => new ProviderProfile("clinic", v.Id, v.OwnerId, v.Name)).ToListAsync(ct));
            list.AddRange(await _context.Coaches.AsNoTracking().Where(v => !v.Deleted && v.Active && v.Approved && v.CreateDate >= from && v.CreateDate <= until &&
                (!v.CoachServices.Any(s => s.Active && !s.Deleted) || !v.CoachTimes.Any()))
                .Select(v => new ProviderProfile("coach", v.Id, v.OwnerId, v.Name)).ToListAsync(ct));
            list.AddRange(await _context.Groomers.AsNoTracking().Where(v => !v.Deleted && v.Active && v.Approved && v.CreateDate >= from && v.CreateDate <= until &&
                (!v.GroomerServices.Any(s => s.Active && !s.Deleted) || !v.GroomerTimes.Any()))
                .Select(v => new ProviderProfile("groomer", v.Id, v.OwnerId, v.Name)).ToListAsync(ct));
            foreach (var v in list)
                Add("PushAutomationPRV9", v.UserId, $"profile:{v.Kind}:{v.Id}", "/operator", marketing: true, tokens: new[] { v.Name });
        }

        private sealed record Review(long Id, long UserId, string Venue, int? Rate, string Text, string Kind, bool Published);
        private async Task CollectReviewNotificationsAsync(DateTime now, CancellationToken ct)
        {
            var from = now.AddDays(-1);
            var reviews = new List<Review>();
            // Provider gets a new-review alert; moderation decisions remain in the existing review workflow.
            reviews.AddRange(await _context.ClinicComments.AsNoTracking().Where(c => c.CreateDate >= from)
                .Select(c => new Review(c.Id, c.Clinic.OwnerId, c.Clinic.Name, c.Rate, c.Text, "clinic", c.Status.Label == "Comment_Accept")).ToListAsync(ct));
            reviews.AddRange(await _context.CoachComments.AsNoTracking().Where(c => c.CreateDate >= from)
                .Select(c => new Review(c.Id, c.Coach.OwnerId, c.Coach.Name, c.Rate, c.Text, "coach", c.Status.Label == "Comment_Accept")).ToListAsync(ct));
            reviews.AddRange(await _context.GroomerComments.AsNoTracking().Where(c => c.CreateDate >= from)
                .Select(c => new Review(c.Id, c.Groomer.OwnerId, c.Groomer.Name, c.Rate, c.Text, "groomer", c.Status.Label == "Comment_Accept")).ToListAsync(ct));
            reviews.AddRange(await _context.PansionComments.AsNoTracking().Where(c => c.CreateDate >= from)
                .Select(c => new Review(c.Id, c.Pansion.Provider.UserId, c.Pansion.Name,
                    c.Rate, c.Text, "pansion", c.Status.Label == "Comment_Accept")).ToListAsync(ct));
            reviews.AddRange(await _context.SchoolComments.AsNoTracking().Where(c => c.CreateDate >= from)
                .Select(c => new Review(c.Id, c.School.Provider.UserId, c.School.Name,
                    c.Rate, c.Text, "school", c.Status.Label == "Comment_Accept")).ToListAsync(ct));
            reviews.AddRange(await _context.StoreComments.AsNoTracking().Where(c => c.CreateDate >= from)
                .SelectMany(c => c.Store.Users.Select(u => new Review(c.Id, u.Id, c.Store.Name, c.Rate, c.Text, "store", c.Status.Label == "Comment_Accept"))).ToListAsync(ct));
            var productReviews = await _context.ProductComments.AsNoTracking().Where(c => c.CreateDate >= from)
                .Select(c => new { c.Id, c.ProductId, c.Rate, c.Text, Published = c.Status.Label == "Comment_Accept" }).ToListAsync(ct);
            foreach (var comment in productReviews)
                reviews.AddRange(await _context.ProductItems.AsNoTracking().Where(i => i.ProductId == comment.ProductId && !i.Deleted && i.Active && i.Store.Active && !i.Store.Deleted)
                    .SelectMany(i => i.Store.Users.Select(u => new Review(comment.Id, u.Id, i.Store.Name, comment.Rate, comment.Text, "product", comment.Published))).Distinct().ToListAsync(ct));
            foreach (var r in reviews)
            {
                if (r.Published) Add("PushAutomationPRV6", r.UserId, $"review:{r.Kind}:{r.Id}", "/operator", marketing: true,
                    tokens: new[] { r.Venue, r.Rate?.ToString() ?? "بدون امتیاز", string.IsNullOrWhiteSpace(r.Text) ? "بدون متن" : r.Text.Length > 80 ? r.Text[..80] : r.Text });
                if (r.Rate is <= 2)
                    await EscalateAsync($"bad-review:{r.Kind}:{r.Id}", r.Venue, r.Id.ToString(), $"نظر {r.Rate} ستاره نیازمند بررسی است", ct);
            }
        }
    }
}
