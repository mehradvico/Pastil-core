using Application.Services.PastilClubSrvs.PointEventSrv.Dto;
using Application.Services.PastilClubSrvs.PointEventSrv.Iface;
using Entities.Entities.PastilClubField;
using Microsoft.EntityFrameworkCore;
using Application.Common.Interface;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace Application.Services.PastilClubSrvs.LoyaltySrv
{
    public class ClubPendingPointJob
    {
        private readonly IDataBaseContext _context;
        private readonly IClubPointEventService _events;
        public ClubPendingPointJob(IDataBaseContext context, IClubPointEventService events)
        { _context = context; _events = events; }

        public async Task RunAsync()
        {
            var now = DateTime.UtcNow;
            var pending = await _context.ClubOrderPointSnapshots.AsNoTracking()
                .Where(s => !s.Awarded && !s.Reversed && s.CompletedAtUtc != null && s.AvailableAtUtc <= now && s.PointsToEarn > 0)
                .OrderBy(s => s.AvailableAtUtc).Take(500).ToListAsync();
            foreach (var snapshot in pending)
            {
                var result = await _events.AwardAsync(new ClubPointEventDto
                {
                    UserId = snapshot.UserId, SourceType = snapshot.SourceType, SourceKey = snapshot.SourceKey,
                    SourceId = long.TryParse(snapshot.SourceKey, out var id) ? id : null,
                    EventType = EventType(snapshot.SourceType), Description = "امتیاز درصدی سفارش تکمیل‌شده"
                });
                if (!result.IsSuccess) throw new InvalidOperationException("CLUB_PENDING_POINT_AWARD_FAILED");
            }
        }

        public static ClubPointEventTypeEnum EventType(ClubPointSourceTypeEnum source) => source switch
        {
            ClubPointSourceTypeEnum.ProductOrder => ClubPointEventTypeEnum.ProductOrderCompleted,
            ClubPointSourceTypeEnum.PansionReservation => ClubPointEventTypeEnum.PansionReservationCompleted,
            ClubPointSourceTypeEnum.GroomerReservation => ClubPointEventTypeEnum.GroomerReservationCompleted,
            ClubPointSourceTypeEnum.ClinicReservation => ClubPointEventTypeEnum.ClinicReservationCompleted,
            ClubPointSourceTypeEnum.CoachReservation => ClubPointEventTypeEnum.CoachReservationCompleted,
            ClubPointSourceTypeEnum.SchoolReservation => ClubPointEventTypeEnum.SchoolReservationCompleted,
            _ => throw new ArgumentOutOfRangeException(nameof(source))
        };
    }
}
