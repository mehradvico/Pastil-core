using Application.Common.Enumerable;
using Application.Common.Enumerable.Code;
using Application.Common.Interface;
using Entities.Entities;
using Microsoft.EntityFrameworkCore;
using System;
using System.Data;
using System.Linq;
using System.Threading.Tasks;

namespace Application.Services.TripSrv.TripSrv;

public sealed class TripCustomerContact(IDataBaseContext db)
{
    public sealed record Access(long CustomerId, long DriverUserId, string Phone, DateTime? Until, string DriverName, string PicturePath);

    public async Task<Access> FindAsync(long tripId, long participantId, bool driver = false)
    {
        var cutoff = DateTime.Now.AddHours(-12);
        var trip = await db.Trips.AsNoTracking().Where(t => t.Id == tripId && (driver ? t.Driver.OwnerId == participantId : t.UserId == participantId) &&
            t.DriverId != null && t.Driver.OwnerId != t.UserId &&
            (t.TripStatusId == (long)TripStatusEnum.TripStatus_Accepted ||
             t.TripStatusId == (long)TripStatusEnum.TripStatus_Compeleted && t.ProgressUpdateDate > cutoff))
            .Select(t => new { t.UserId, t.Driver.OwnerId, t.Driver.Phone, t.Driver.Owner.Mobile, t.TripStatusId, t.ProgressUpdateDate,
                t.Driver.Owner.FirstName, t.Driver.Owner.LastName, t.Driver.Name,
                Photo = t.Driver.ProfilePicture, OwnerPhoto = t.Driver.Owner.Picture })
            .SingleOrDefaultAsync();
        if (trip == null) return null;
        var name = $"{trip.FirstName} {trip.LastName}".Trim();
        var picture = trip.Photo ?? trip.OwnerPhoto;
        var path = picture == null ? null : $"{picture.Url?.TrimEnd('/')}/{picture.GuidName + picture.Extension}";
        if (picture != null && string.IsNullOrEmpty(picture.GuidName))
            path = string.IsNullOrEmpty(picture.Name) ? picture.Url : $"{picture.Url?.TrimEnd('/')}/{picture.Name}";
        return new Access(trip.UserId, trip.OwnerId,
            string.IsNullOrWhiteSpace(trip.Phone) ? trip.Mobile : trip.Phone,
            trip.TripStatusId == (long)TripStatusEnum.TripStatus_Compeleted ? trip.ProgressUpdateDate?.AddHours(12) : null,
            string.IsNullOrWhiteSpace(name) ? trip.Name : name, path);
    }

    public async Task<long?> StartAsync(long tripId, long callerId, bool driver = false)
    {
        await using var tx = await db.BeginTransactionAsync(IsolationLevel.Serializable);
        await db.AcquireTransactionLockAsync($"trip-call:{tripId}");
        var access = await FindAsync(tripId, callerId, driver);
        if (access == null) return null;
        var now = DateTime.Now;
        var target = driver ? access.CustomerId : access.DriverUserId;
        var recent = now.AddMinutes(-1);
        var session = await db.OnlineSessions.Where(s => s.TripId == tripId &&
            ((s.InitiatorUserId == callerId && s.TargetUserId == target) || (s.InitiatorUserId == target && s.TargetUserId == callerId)) &&
            (s.CreateDate > recent || s.CallStartDate != null && s.CallEndDate == null) && s.ChannelId == (int)OnlineSessionChannelEnum.InAppCall &&
            s.EndDate == null && (s.ExpireDate == null || s.ExpireDate > now))
            .OrderByDescending(s => s.Id).AsTracking().FirstOrDefaultAsync();
        if (session != null && session.InitiatorUserId != callerId) return null;
        if (session == null)
        {
            session = new OnlineSession { TripId = tripId, InitiatorUserId = callerId, TargetUserId = target,
                ChannelId = (int)OnlineSessionChannelEnum.InAppCall, CreateDate = now };
            db.OnlineSessions.Add(session);
        }
        session.ExpireDate = access.Until ?? now.AddHours(12);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return session.Id;
    }
}
