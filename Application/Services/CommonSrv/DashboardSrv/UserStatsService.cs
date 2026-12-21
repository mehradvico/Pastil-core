using System.Collections.Generic;
using System.Threading;
using Application.Services.CommonSrv.DashboardSrv.Dto;
using System;
using Application.Common.Interface;
using Application.Services.CommonSrv.DashboardSrv.Iface;
using Microsoft.EntityFrameworkCore;
using System.Linq;
using System.Threading.Tasks;

namespace Application.Services.CommonSrv.DashboardSrv;

public sealed class UserStatsService(IDataBaseContext _context) : IUserStatsService
{
    public async Task<UserStatsDto> GetAsync()
    {
        var now = DateTime.Now;
        var users = _context.Users.AsNoTracking().Where(u => !u.Deleted);
        var dto = new UserStatsDto
        {
            Total = await users.CountAsync(),
            UserPetCount = await _context.UserPets.AsNoTracking().CountAsync(p => !p.Deleted),
            Today = await users.CountAsync(u => u.CreateDate >= now.Date),
            Last24Hours = await users.CountAsync(u => u.CreateDate >= now.AddHours(-24)),
            Last7Days = await users.CountAsync(u => u.CreateDate >= now.AddDays(-7)),
            Last30Days = await users.CountAsync(u => u.CreateDate >= now.AddDays(-30)),
            Previous30Days = await users.CountAsync(u => u.CreateDate >= now.AddDays(-60) && u.CreateDate < now.AddDays(-30)),
            Orders = await _context.ProductOrders.AsNoTracking().CountAsync(o => !o.Deleted && o.IsPaid),
            ClinicReserves = await _context.ClinicReserves.AsNoTracking().CountAsync(r => r.Status >= 1 && r.CancelDate == null),
            GroomerReserves = await _context.GroomerReserves.AsNoTracking().CountAsync(r => r.Status >= 1 && r.CancelDate == null),
            CoachReserves = await _context.CoachReserves.AsNoTracking().CountAsync(r => r.Status >= 1 && r.CancelDate == null),
            PansionReserves = await _context.PansionReserves.AsNoTracking().CountAsync(r => r.IsReserved && !r.IsCancel),
            SchoolReserves = await _context.SchoolReserves.AsNoTracking().CountAsync(r => r.IsReserved && !r.IsCancel),
            ServerNow = now
        };
        return dto;
    }

    public Task<List<string>> GetRecentProfilePhotosAsync(CancellationToken cancellationToken)
    {
        return _context.Users.AsNoTracking().Where(u => !u.Deleted)
            .Where(u => u.PictureId != null && !string.IsNullOrWhiteSpace(u.Picture.Url))
            .Select(u => new
            {
                u.Id,
                u.Picture.Url,
                LastSignIn = u.UserTokens.Where(t => t.RotatedFromTokenId == null).Max(t => (DateTime?)t.CreateDate)
            })
            .Where(u => u.LastSignIn.HasValue)
            .OrderByDescending(u => u.LastSignIn).ThenByDescending(u => u.Id)
            .Take(4).Select(u => u.Url).ToListAsync(cancellationToken);
    }

    public Task<List<RecentPetPhotoDto>> GetRecentPetPhotosAsync(CancellationToken cancellationToken)
    {
        return _context.UserPets.AsNoTracking()
            .Where(p => p.Active && !p.Deleted && !p.User.Deleted)
            .OrderByDescending(p => p.Id)
            .Select(p => new RecentPetPhotoDto
            {
                Id = p.Id,
                Name = p.Name,
                Url = p.PictureId != null && !string.IsNullOrWhiteSpace(p.Picture.Url) && !string.IsNullOrWhiteSpace(p.Picture.Name)
                    ? p.Picture.Url + "/" + p.Picture.Name
                    : p.UserPetPictures
                        .Where(photo => !photo.Deleted && !string.IsNullOrWhiteSpace(photo.Picture.Url) && !string.IsNullOrWhiteSpace(photo.Picture.Name))
                        .OrderByDescending(photo => photo.Id)
                        .Select(photo => photo.Picture.Url + "/" + photo.Picture.Name)
                        .FirstOrDefault()
            })
            .Where(p => p.Url != null)
            .Take(8)
            .ToListAsync(cancellationToken);
    }
}
