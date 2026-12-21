using Application.Common.Enumerable.Code;
using Application.Common.Helpers;
using Application.Services.PansionSrvs.PansionReserveSrv;
using Application.Services.SchoolSrvs.SchoolCourseSrv;
using Entities.Entities.PansionField;
using Entities.Entities.SchoolField;
using Microsoft.EntityFrameworkCore;
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Application.Services.ReservationTransferSrv;

public sealed partial class ReservationTransferService
{
    private async Task<TransferPlan> PansionAsync(Source source, long venueId, DateTime? requestedStart, DateTime? requestedEnd, CancellationToken ct)
    {
        var r = (PansionReserve)source.Row;
        var p = await _db.Pansions.AsNoTracking().SingleAsync(x => x.Id == venueId, ct);
        var daycare = r.SchoolCreateDate.HasValue;
        if (!p.Active || !p.Approve || p.Deleted)
            throw new TransferException(Resource.Notification.PansionModeNotOffered);
        var start = requestedStart ?? source.Start;
        var end = requestedEnd ?? (start + (source.End - source.Start));
        if (!start.HasValue || !end.HasValue) throw new TransferException("بازهٔ اقامت را مشخص کنید.");
        if (!daycare) { start = start.Value.Date; end = end.Value.Date; }
        if (end <= start || start <= DateTime.Now || (daycare && start.Value.Date != end.Value.Date))
            throw new TransferException("بازهٔ اقامت معتبر نیست. زمان پایان باید بعد از شروع باشد و مهد ساعتی باید در یک روز ثبت شود.");
        var pet = r.UserPet;
        if (pet == null || pet.Deleted || pet.UserId != r.BookerId)
            throw new TransferException(Resource.Notification.InvalidData);
        var admissionError = PansionReserveRules.ChooseService(p, daycare, pet.SpecificDisease,
            r.PetDiseaseIsInfectious, out var service);
        if (admissionError != null) throw new TransferException(admissionError);
        var rates = await _db.PansionPets.AsNoTracking().Where(x => x.PansionId == venueId && !x.Deleted).ToListAsync(ct);
        if (PansionReserveRules.MatchPetRate(rates, pet.PetId, pet.Size, out var rate) != PansionReserveRules.PetRateMatch.Accepted)
            throw new TransferException(Resource.Notification.PansionPetTypeNotAccepted);
        var day = start.Value.Date;
        var fromTime = start.Value.ToString("HH:mm");
        var toTime = end.Value.ToString("HH:mm");
        var bookings = _db.PansionReserves.Where(x => x.Id != r.Id && x.UserPetId == r.UserPetId && x.IsReserved && !x.IsCancel);
        var overlaps = daycare
            ? await bookings.AnyAsync(x => x.SchoolCreateDate == day && string.Compare(x.StartTime, toTime) < 0 && string.Compare(x.EndTime, fromTime) > 0, ct)
            : await bookings.AnyAsync(x => x.FromDate < end && x.ToDate > start, ct);
        if (overlaps) throw new TransferException(Resource.Notification.HaveBeenReserved);
        var nights = daycare ? 0 : PansionReserveRules.NightCount(start.Value, end.Value);
        var hours = daycare ? PansionReserveRules.DaycareHourCount(start.Value.TimeOfDay, end.Value.TimeOfDay) : 0;
        var price = PansionReserveRules.UnitPrice(p, rate, service) * (daycare ? hours : nights);
        if (!double.IsFinite(price) || price <= 0) throw new TransferException(Resource.Notification.PansionModeNotOffered);
        var percent = VenueCommission.Resolve(daycare ? p.HourlyCommissionPercent : p.DailyCommissionPercent, p.CommissionPercent);

        Task Apply(TransferDiscount rebate)
        {
            r.PansionId = venueId;
            r.ServiceKind = service;
            r.SchoolCreateDate = daycare ? day : null;
            r.FromDate = daycare ? null : start;
            r.ToDate = daycare ? null : end;
            r.StartTime = daycare ? fromTime : null;
            r.EndTime = daycare ? toTime : null;
            r.DayCount = nights;
            r.HourCount = hours;
            r.OwnerDecision = (int)PansionReserveOwnerDecisionEnum.Pending;
            r.OwnerDecisionDate = null;
            r.OwnerDecisionReason = null;
            r.OwnerApprovalDeadline = PansionReserveApprovalRules.Deadline(DateTime.Now, start);
            r.Price = price;
            r.PaymentPrice = price - rebate.Amount;
            r.Discount = 0;
            r.RebatePrice = rebate.Amount;
            r.RebateId = rebate.Id;
            r.CommissionPercent = percent;
            (r.ProviderShare, r.SiteShare) = rebate.Split(price, percent);
            return Task.CompletedTask;
        }
        return new(start, end, price, price, null, null, null, new(), Apply, percent);
    }

    private async Task<TransferPlan> SchoolAsync(Source source, long venueId, long courseId, DateTime? requestedStart, CancellationToken ct)
    {
        var r = (SchoolReserve)source.Row;
        var c = await _db.SchoolCourses.AsNoTracking().Include(x => x.School).FirstOrDefaultAsync(x =>
            x.Id == courseId && x.SchoolId == venueId && x.Active && !x.Deleted, ct);
        if (c == null || c.CourseTypeId != r.SchoolCourse.CourseTypeId) throw new TransferException("شیوهٔ برگزاری دورهٔ مقصد با ثبت‌نام فعلی سازگار نیست.");
        var pet = r.UserPet;
        if (pet == null || pet.Deleted || pet.UserId != r.BookerId) throw new TransferException(Resource.Notification.InvalidData);
        var acceptedPets = await _db.SchoolCoursePets.AsNoTracking().Where(x => x.SchoolCourseId == c.Id && !x.Deleted)
            .Select(x => new { x.PetId, x.PetBreedId }).ToListAsync(ct);
        var petAllowed = acceptedPets.Count == 0
            ? (!c.PetId.HasValue || c.PetId == pet.PetId) && (!c.PetBreedId.HasValue || c.PetBreedId == pet.PetBreedId)
            : acceptedPets.Any(x => x.PetId == pet.PetId && (!x.PetBreedId.HasValue || x.PetBreedId == pet.PetBreedId));
        if (!petAllowed) throw new TransferException("دورهٔ انتخاب‌شده برای این پت قابل ثبت‌نام نیست.");
        if (c.PrerequisiteCourseId.HasValue && !await _db.SchoolReserves.AnyAsync(x =>
            x.SchoolCourseId == c.PrerequisiteCourseId && x.UserPetId == r.UserPetId && x.IsReserved && !x.IsCancel &&
            x.StatusId == (int)SchoolReserveStatusEnum.Complete, ct)) throw new TransferException(Resource.Notification.SchoolCoursePrerequisiteRequired);
        if (await _db.SchoolReserves.AnyAsync(x => x.Id != r.Id && x.SchoolCourseId == courseId && x.UserPetId == r.UserPetId && !x.IsCancel, ct))
            throw new TransferException("این پت پیش‌تر در دورهٔ مقصد ثبت‌نام کرده است.");
        var now = DateTime.Now;
        var starts = await SchoolCourseRules.SessionStartsAsync(_db, courseId);
        var enrollment = SchoolCourseRules.Enrollment(c.Price, c.LateEnrollmentMode, starts, now);
        var price = enrollment.Open ? enrollment.Price : c.Price;
        var scheduledStart = starts.Where(t => t > now).Select(t => (DateTime?)t).Min();
        var start = requestedStart ?? scheduledStart ?? source.Start;
        if (c.CourseTypeId != (int)SchoolCourseTypeEnum.Video && (!start.HasValue || start <= now))
            throw new TransferException("برای دورهٔ مقصد، زمان شروع آینده لازم است.");
        var end = start;
        if (start.HasValue && starts.Count > 0)
            end = start.Value + (starts.Max() - starts.Min()) + TimeSpan.FromMinutes(c.SessionDurationMinutes);
        int? available = null;
        if (c.Capacity.HasValue)
        {
            var taken = await SchoolCourseRules.SeatTakers(_db.SchoolReserves.Where(x => x.SchoolCourseId == courseId), now).CountAsync(ct);
            available = c.Capacity - taken;
            if (available <= 0) throw new TransferException(Resource.Notification.SchoolCourseCapacityFull);
        }
        var percent = VenueCommission.Resolve(c.CommissionPercent, c.School.CommissionPercent);
        async Task Apply(TransferDiscount rebate)
        {
            r.SchoolCourseId = courseId;
            r.OwnerDecision = Application.Services.SchoolSrvs.SchoolReserveSrv.SchoolReserveRules.PendingAcceptance;
            r.OwnerDecisionDate = null;
            r.ScheduledAt = start;
            r.Price = price;
            r.Discount = 0;
            r.RebatePrice = rebate.Amount;
            r.RebateId = rebate.Id;
            r.PaymentPrice = r.Price - rebate.Amount;
            r.CommissionPercent = percent;
            (r.ProviderShare, r.SiteShare) = rebate.Split(r.Price, percent);
            await _db.SchoolCourseWaitlists.Where(x => x.SchoolCourseId == courseId && x.UserPetId == r.UserPetId && !x.Deleted)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.Deleted, true), ct);
        }
        return new(start, end, price, price, available, null, null,
            new() { new(c.Id, c.Name, 0, price) }, Apply, percent);
    }
}
