using Entities.Entities.PastilClubField;
using Application.Services.PansionSrvs.PansionOwnershipSrv;
using Application.Services.SchoolSrvs.SchoolOwnershipSrv;
using Application.Common.Interface;
using Application.Services.Order.RebateSrv.Iface;
using Microsoft.EntityFrameworkCore;
using System.Linq;
using System.Threading.Tasks;

namespace Application.Services.Order.RebateSrv;

public sealed class ProviderRebateAccessService(IDataBaseContext _context, IPansionOwnershipService _pansions, ISchoolOwnershipService _schools) : IProviderRebateAccessService
{
    public async Task<bool> OwnsAsync(ClubRewardTargetTypeEnum type, long targetId, long userId, bool approvedOnly = false)
    {
        if (targetId <= 0) return false;
        return type switch
        {
            ClubRewardTargetTypeEnum.Coach => await _context.Coaches.AsNoTracking()
                .AnyAsync(coach => coach.Id == targetId && coach.OwnerId == userId && !coach.Deleted && (!approvedOnly || (coach.Active && coach.Approved))),
            ClubRewardTargetTypeEnum.Clinic => await _context.Clinics.AsNoTracking()
                .AnyAsync(clinic => clinic.Id == targetId && clinic.OwnerId == userId && !clinic.Deleted && (!approvedOnly || (clinic.Active && clinic.Approved))),
            ClubRewardTargetTypeEnum.Groomer => await _context.Groomers.AsNoTracking()
                .AnyAsync(groomer => groomer.Id == targetId && groomer.OwnerId == userId && !groomer.Deleted && (!approvedOnly || (groomer.Active && groomer.Approved))),
            ClubRewardTargetTypeEnum.Pansion => await _pansions.PansionOfPansionAsync(targetId, userId, approvedOnly) != null
                && await _context.Pansions.AsNoTracking().AnyAsync(pansion => pansion.Id == targetId && !pansion.Deleted),
            ClubRewardTargetTypeEnum.School => await _schools.SchoolOfSchoolAsync(targetId, userId, approvedOnly) != null
                && await _context.Schools.AsNoTracking().AnyAsync(school => school.Id == targetId && !school.Deleted),
            _ => false
        };
    }

    public Task<bool> CouponBelongsAsync(long id, ClubRewardTargetTypeEnum type, long targetId) =>
        _context.Rebate.AsNoTracking().AnyAsync(rebate => rebate.Id == id && !rebate.Deleted &&
            rebate.TargetType == type && rebate.TargetId == targetId &&
            (rebate.SiteFundedPercent == null || rebate.SiteFundedPercent == 0));
}
