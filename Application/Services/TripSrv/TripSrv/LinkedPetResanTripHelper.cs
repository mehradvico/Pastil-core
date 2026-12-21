using Application.Common.Enumerable;
using Application.Common.Enumerable.Code;
using Application.Services.TripSrv.TripSrv.Dto;
using Entities.Entities;
using Microsoft.EntityFrameworkCore;
using Application.Common.Interface;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Application.Services.TripSrv.TripSrv
{
    public static class LinkedPetResanTripHelper
    {
        private const long Canceled = (long)TripStatusEnum.TripStatus_Canceled;

        internal static void ApplyPlatformFunding(Trip trip)
        {
            trip.Discount = trip.Price;
            trip.PaymentPrice = 0;
            trip.RebateId = null;
            trip.RebatePrice = 0;
            trip.FromWallet = false;
            trip.WalletPrice = 0;
        }

        public static Task<Dictionary<long, LinkedPetResanTripVDto>> ForClinicReservesAsync(IDataBaseContext context, IEnumerable<long> reserveIds) =>
            LoadAsync(context, t => t.ClinicReserveId, reserveIds);

        public static Task<Dictionary<long, LinkedPetResanTripVDto>> ForPansionReservesAsync(IDataBaseContext context, IEnumerable<long> reserveIds) =>
            LoadAsync(context, t => t.PansionReserveId, reserveIds);

        public static Task<Dictionary<long, LinkedPetResanTripVDto>> ForSchoolReservesAsync(IDataBaseContext context, IEnumerable<long> reserveIds) =>
            LoadAsync(context, t => t.SchoolReserveId, reserveIds);

        public static Task<Dictionary<long, LinkedPetResanTripVDto>> ForGroomerReservesAsync(IDataBaseContext context, IEnumerable<long> reserveIds) =>
            LoadAsync(context, t => t.GroomerReserveId, reserveIds);

        public static Task<Dictionary<long, LinkedPetResanTripVDto>> ForCoachReservesAsync(IDataBaseContext context, IEnumerable<long> reserveIds) =>
            LoadAsync(context, t => t.CoachReserveId, reserveIds);


        /// <summary>سفرهای متصل به یک رزروِ مرکز؛ null یعنی این نوع پرداخت پت‌رسانِ همراه ندارد.</summary>
        public static System.Linq.Expressions.Expression<System.Func<Entities.Entities.Trip, bool>> ReserveMatch(PaymentCallbackTypeEnum type, long reserveId) => type switch
        {
            PaymentCallbackTypeEnum.ClinicReserve => t => t.ClinicReserveId == reserveId,
            PaymentCallbackTypeEnum.GroomerReserve => t => t.GroomerReserveId == reserveId,
            PaymentCallbackTypeEnum.CoachReserve => t => t.CoachReserveId == reserveId,
            PaymentCallbackTypeEnum.PansionReserve => t => t.PansionReserveId == reserveId,
            _ => null
        };

        /// <summary>سفرِ «منتظر پرداخت رزرو»: همراه رزرو ثبت شده، هنوز پرداخت نشده و لغو نشده.</summary>
        public static IQueryable<Entities.Entities.Trip> PendingBundled(IQueryable<Entities.Entities.Trip> trips, PaymentCallbackTypeEnum type, long reserveId)
        {
            var match = ReserveMatch(type, reserveId);
            if (match == null)
                return trips.Where(t => false);
            return trips.Where(match).Where(t => t.PaidWithReserve && !t.IsPaid && t.TripStatusId == (long)TripStatusEnum.TripStatus_Requested);
        }

        /// <summary>
        /// سفر متصل (قبل از «پت سوار شد») همراه رزرو جابه‌جا می‌شود: حرکت = زمان جدید نوبت منهای فاصله‌ی انتخابی کاربر. قیمت عوض نمی‌شود.
        /// ذخیره با فراخواننده است (داخل تراکنش خودش).
        /// </summary>
        internal static Task<Trip> FindForRescheduleAsync(IDataBaseContext context, PaymentCallbackTypeEnum type, long reserveId)
        {
            var requested = (long)TripStatusEnum.TripStatus_Requested;
            var accepted = (long)TripStatusEnum.TripStatus_Accepted;
            var petPickedUp = (int)TripProgressStageEnum.PetPickedUp;
            return context.Trips.AsTracking()
                .Where(ReserveMatch(type, reserveId))
                .Where(t => (t.TripStatusId == requested || t.TripStatusId == accepted) && t.ProgressStageId < petPickedUp &&
                    (!t.RoundTrip || !t.IsReturnLeg))
                .OrderByDescending(t => t.Id)
                .FirstOrDefaultAsync();
        }

        internal static string PlanReschedule(Trip trip, System.DateTime start, System.DateTime end, out System.DateTime departure)
        {
            departure = default;
            if (trip == null)
                return null;
            departure = start.AddMinutes(-(trip.ScheduledLeadMinutes ?? 60));
            var error = PetResanBookingHours.VenueDepartureError<TripDto>(departure, trip.RoundTrip && trip.PlatformFunded ? end : null);
            if (error != null)
                return error.Messages[0].Item1;
            var now = Application.Common.Helpers.VenueBookingDates.TehranNow();
            if (departure < now)
                departure = now;
            return PetResanBookingHours.IsAllowed(departure.TimeOfDay) ? null : Resource.Notification.PetResanDepartureOutsideHours;
        }

        internal static void ApplyReschedule(Trip trip, System.DateTime departure)
        {
            if (trip == null)
                return;
            trip.ScheduledDepartureAt = departure;
            trip.TripStartDateTime = departure;
            trip.DriverReminderSentDate = null;
            if (!trip.DriverId.HasValue)
                trip.ScheduledDispatched = false;
        }

        private static async Task<Dictionary<long, LinkedPetResanTripVDto>> LoadAsync(
            IDataBaseContext context,
            System.Linq.Expressions.Expression<System.Func<Entities.Entities.Trip, long?>> reserveIdSelector,
            IEnumerable<long> reserveIds)
        {
            var ids = reserveIds?.Distinct().ToList() ?? new List<long>();
            if (ids.Count == 0)
                return new Dictionary<long, LinkedPetResanTripVDto>();

            var reserveIdOf = reserveIdSelector.Compile();

            var rows = await context.Trips.AsNoTracking()
                .Where(t => t.TripStatusId != Canceled)
                .Include(t => t.Driver)
                .Include(t => t.TripStatus)
                .Include(t => t.DriverStatus)
                .Where(BuildContainsPredicate(reserveIdSelector, ids))
                .ToListAsync();

            return rows
                .GroupBy(t => reserveIdOf(t)!.Value)
                .ToDictionary(g => g.Key, g =>
                {
                    var t = g.OrderByDescending(x => x.Id).First();
                    return new LinkedPetResanTripVDto
                    {
                        TripId = t.Id,
                        Price = t.Price,
                        PaymentPrice = t.PaymentPrice,
                        PlatformFunded = t.PlatformFunded,
                        IsPaid = t.IsPaid,
                        PaidWithReserve = t.PaidWithReserve,
                        ScheduledDepartureAt = t.ScheduledDepartureAt,
                        ScheduledLeadMinutes = t.ScheduledLeadMinutes,
                        TripStatusLabel = t.TripStatus?.Name,
                        DriverStatusLabel = t.DriverStatus?.Name,
                        DriverId = t.DriverId,
                        DriverName = t.Driver?.Name
                    };
                });
        }

        private static System.Linq.Expressions.Expression<System.Func<Entities.Entities.Trip, bool>> BuildContainsPredicate(
            System.Linq.Expressions.Expression<System.Func<Entities.Entities.Trip, long?>> selector,
            List<long> ids)
        {
            var parameter = selector.Parameters[0];
            var body = System.Linq.Expressions.Expression.Call(
                System.Linq.Expressions.Expression.Constant(ids),
                typeof(List<long>).GetMethod("Contains", new[] { typeof(long) })!,
                System.Linq.Expressions.Expression.Property(selector.Body, "Value"));
            var notNull = System.Linq.Expressions.Expression.NotEqual(selector.Body, System.Linq.Expressions.Expression.Constant(null, typeof(long?)));
            return System.Linq.Expressions.Expression.Lambda<System.Func<Entities.Entities.Trip, bool>>(
                System.Linq.Expressions.Expression.AndAlso(notNull, body), parameter);
        }
    }
}
