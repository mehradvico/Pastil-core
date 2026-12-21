using Application.Common.Enumerable.Code;
using Application.Common.Helpers;
using Microsoft.EntityFrameworkCore;
using Application.Common.Interface;
using Entities.Entities.PansionField;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;

namespace Application.Services.PansionSrvs.PansionReserveSrv
{
    public static class PansionReserveRules
    {
        public static string ChooseService(Pansion pansion, bool daycare, string specificDisease,
            bool? declaredInfectious, out PansionServiceKind service)
        {
            var sick = !string.IsNullOrWhiteSpace(specificDisease);
            if (daycare)
            {
                service = PansionServiceKind.Daycare;
                if (pansion.IsDaycare == false) return Resource.Notification.PansionModeNotOffered;
                if (!pansion.DaycareInfectiousOnly)
                    return !sick && declaredInfectious != true ? null : Resource.Notification.PansionRequiresInfectiousForSickPet;
                if (!sick) return Resource.Notification.InfectiousPansionOnlyAcceptsSickPets;
                return declaredInfectious != false ? null : Resource.Notification.PansionNonInfectiousDiseaseRequiresMatchingCare;
            }

            service = PansionServiceKind.Normal;
            if (pansion.IsDaycare == true) return Resource.Notification.PansionModeNotOffered;
            if (!sick)
            {
                if (declaredInfectious == true)
                    return Resource.Notification.PansionRequiresInfectiousForSickPet;
                if (pansion.OffersNormalBoarding)
                    return null;
                if (pansion.IsInfectious && pansion.IsNonInfectiousCare)
                    return Resource.Notification.PansionNormalCareUnavailable;
                return pansion.IsNonInfectiousCare
                    ? Resource.Notification.PansionRequiresDeclaredNonInfectiousDisease
                    : Resource.Notification.InfectiousPansionOnlyAcceptsSickPets;
            }

            if (declaredInfectious == false)
            {
                service = PansionServiceKind.Therapeutic;
                return pansion.IsNonInfectiousCare ? null : Resource.Notification.PansionNonInfectiousDiseaseRequiresMatchingCare;
            }
            service = PansionServiceKind.Infectious;
            if (declaredInfectious == true)
                return pansion.IsInfectious ? null : Resource.Notification.PansionRequiresInfectiousForSickPet;

            if (pansion.IsNonInfectiousCare)
                return pansion.IsInfectious
                    ? Resource.Notification.PansionDiseaseDeclarationRequired
                    : Resource.Notification.PansionRequiresDeclaredNonInfectiousDisease;
            // Older clients could book infectious care for a pet with a recorded condition before declaring its type.
            return pansion.IsInfectious ? null : Resource.Notification.PansionRequiresInfectiousForSickPet;
        }

        public static string AdminCancellationError(Entities.Entities.PansionField.PansionReserve reserve, bool? expectedReserved, string reason)
        {
            if (reserve.DoneDate.HasValue || reserve.StatusId == (long)PansionReserveStatusEnum.PansionReserveState_Complete)
                return Resource.Notification.ThisReserveIsCompleted;
            if (expectedReserved.HasValue && reserve.IsReserved != expectedReserved.Value)
                return reserve.IsReserved ? Resource.Notification.PaymentReserveAlreadyPaid : Resource.Notification.PansionReserveStatusInvalid;
            if (string.IsNullOrWhiteSpace(reason))
                return Resource.Notification.PansionReserveCancelReasonRequired;
            return null;
        }

        public static int NightCount(DateTime fromDate, DateTime toDate) => (toDate.Date - fromDate.Date).Days;

        public static int DaycareHourCount(TimeSpan start, TimeSpan end) => (int)Math.Ceiling((end - start).TotalHours);

        public static bool StaysOverlap(DateTime firstFrom, DateTime firstTo, DateTime secondFrom, DateTime secondTo) =>
            firstFrom.Date < secondTo.Date && secondFrom.Date < firstTo.Date;

        public static bool TryParseHour(string value, out TimeSpan hour)
        {
            hour = default;
            if (string.IsNullOrWhiteSpace(value))
                return false;

            var text = value.Trim();
            if (text == "24" || text == "24:00")
            {
                hour = TimeSpan.FromHours(24);
                return true;
            }

            if (int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var wholeHour) && wholeHour >= 0 && wholeHour < 24)
            {
                hour = TimeSpan.FromHours(wholeHour);
                return true;
            }

            return TimeSpan.TryParseExact(text, new[] { "hh\\:mm", "h\\:mm" }, CultureInfo.InvariantCulture, out hour) &&
                   hour >= TimeSpan.Zero && hour < TimeSpan.FromHours(24);
        }

        public enum PetRateMatch { Accepted, PetNotAccepted, SizeNotAccepted }

        public static PetRateMatch MatchPetRate(IReadOnlyCollection<Entities.Entities.PansionField.PansionPet> pansionPets, long petId, string petSize, out Entities.Entities.PansionField.PansionPet rate)
        {
            rate = null;
            if (pansionPets == null || pansionPets.Count == 0)
                return PetRateMatch.Accepted;

            var ofPet = pansionPets.Where(s => s.PetId == petId).ToList();
            if (ofPet.Count == 0)
                return PetRateMatch.PetNotAccepted;

            var size = VenuePetSizes.One(petSize);
            rate = (size == null ? null : ofPet.FirstOrDefault(s => VenuePetSizes.One(s.PetSize) == size))
                   ?? ofPet.FirstOrDefault(s => string.IsNullOrWhiteSpace(s.PetSize));
            return rate == null ? PetRateMatch.SizeNotAccepted : PetRateMatch.Accepted;
        }

        public static double UnitPrice(Pansion pansion, PansionPet rate, PansionServiceKind service)
        {
            var (overridePrice, basePrice) = service switch
            {
                PansionServiceKind.Daycare => (rate?.SchoolPrice, pansion.SchoolPrice),
                PansionServiceKind.Infectious => (rate?.InfectiousPrice, pansion.InfectiousPrice),
                PansionServiceKind.Therapeutic => (rate?.TherapeuticPrice, pansion.TherapeuticPrice),
                _ => (rate?.PansionPrice, pansion.PansionPrice)
            };
            return overridePrice > 0 ? overridePrice.Value : basePrice;
        }

        public static async Task<Entities.Entities.PansionField.PansionPet> FindRateAsync(IDataBaseContext context, long pansionId, long userPetId)
        {
            var pet = await context.UserPets.AsNoTracking()
                .Where(s => s.Id == userPetId)
                .Select(s => new { s.PetId, s.Size })
                .FirstOrDefaultAsync();
            if (pet == null)
                return null;
            var pansionPets = await context.PansionPets.AsNoTracking()
                .Where(s => s.PansionId == pansionId && !s.Deleted)
                .ToListAsync();
            MatchPetRate(pansionPets, pet.PetId, pet.Size, out var rate);
            return rate;
        }

        public enum RepriceResult { Unchanged, Changed, Invalid }

        public static RepriceResult Reprice(Entities.Entities.PansionField.PansionReserve reserve, Entities.Entities.PansionField.Pansion pansion, Entities.Entities.PansionField.PansionPet rate = null)
        {
            if (reserve == null || pansion == null)
                return RepriceResult.Invalid;

            int dayCount = 0, hourCount = 0;
            double basePrice;
            if (reserve.FromDate.HasValue && reserve.ToDate.HasValue)
            {
                dayCount = NightCount(reserve.FromDate.Value, reserve.ToDate.Value);
                if (dayCount <= 0)
                    return RepriceResult.Invalid;
                if (reserve.ServiceKind == PansionServiceKind.Daycare)
                    return RepriceResult.Invalid;
                // Older overnight reservations were priced with the single nightly rate.
                basePrice = UnitPrice(pansion, rate, reserve.ServiceKind ?? PansionServiceKind.Normal) * dayCount;
            }
            else if (TimeSpan.TryParseExact(reserve.StartTime, "hh\\:mm", CultureInfo.InvariantCulture, out var start) &&
                     TimeSpan.TryParseExact(reserve.EndTime, "hh\\:mm", CultureInfo.InvariantCulture, out var end) && end > start)
            {
                hourCount = DaycareHourCount(start, end);
                if (reserve.ServiceKind.HasValue && reserve.ServiceKind != PansionServiceKind.Daycare)
                    return RepriceResult.Invalid;
                basePrice = UnitPrice(pansion, rate, PansionServiceKind.Daycare) * hourCount;
            }
            else
            {
                return RepriceResult.Invalid;
            }

            if (!double.IsFinite(basePrice) || basePrice <= 0)
                return RepriceResult.Invalid;
            if (Math.Abs(basePrice - reserve.Price) < 0.01 && reserve.DayCount == dayCount && reserve.HourCount == hourCount)
                return RepriceResult.Unchanged;

            reserve.Price = basePrice;
            reserve.DayCount = dayCount;
            reserve.HourCount = hourCount;
            reserve.PaymentPrice = Math.Max(0, basePrice - reserve.RebatePrice);
            return RepriceResult.Changed;
        }

        public static bool IsWithinWorkingHours(string openHour, string closeHour, TimeSpan start, TimeSpan end)
        {
            if (!TryParseHour(openHour, out var open) || !TryParseHour(closeHour, out var close) || close <= open)
                return true;
            return start >= open && end <= close;
        }
    }
}
