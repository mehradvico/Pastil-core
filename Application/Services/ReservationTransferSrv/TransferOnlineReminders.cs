using Application.Common.Enumerable.Code;
using Entities.Entities;
using Microsoft.EntityFrameworkCore;
using Persistence.Interface;
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Application.Services.ReservationTransferSrv;

internal static class TransferOnlineReminders
{
    private static (string Before, string AtTime) Labels(string kind) => kind == "clinic"
        ? (nameof(PushTypeEnum.PushClinicOnlineReserveReminderBefore), nameof(PushTypeEnum.PushClinicOnlineReserveReminderAtTime))
        : (nameof(PushTypeEnum.PushCoachOnlineReserveReminderBefore), nameof(PushTypeEnum.PushCoachOnlineReserveReminderAtTime));

    internal static Task RemoveAsync(IDataBaseContext db, string kind, long id, CancellationToken ct)
    {
        var (before, atTime) = Labels(kind);
        var key = id.ToString();
        return db.PushNotifications.Where(n => n.Token4 == key && !n.IsSend && n.Status == null && n.SendDate.HasValue &&
            (n.PushPattern.PushType.Label == before || n.PushPattern.PushType.Label == atTime)).ExecuteDeleteAsync(ct);
    }

    // A previous appointment may already have sent both reminders. Recreate them from the
    // destination reservation within its approval transaction, even when no old rows survived.
    internal static async Task QueueOnApprovalAsync(IDataBaseContext db, string kind, long id, DateTime now, CancellationToken ct)
    {
        if (!await db.ReservationTransfers.AnyAsync(t => t.Kind == kind && t.ReserveId == id, ct)) return;
        var target = kind == "clinic"
            ? await db.ClinicReserves.Where(r => r.Id == id).Select(r => new { r.DoDate,
                OwnerId = r.AssigneeUserId ?? r.Clinic.OwnerId, Center = r.Clinic.Name, Service = r.ClinicService.Assistance.Name,
                Booker = ((r.Booker.FirstName ?? "") + " " + (r.Booker.LastName ?? "")).Trim() }).SingleAsync(ct)
            : await db.CoachReserves.Where(r => r.Id == id).Select(r => new { r.DoDate,
                OwnerId = r.AssigneeUserId ?? r.Coach.OwnerId, Center = r.Coach.Name, Service = r.CoachService.Assistance.Name,
                Booker = ((r.Booker.FirstName ?? "") + " " + (r.Booker.LastName ?? "")).Trim() }).SingleAsync(ct);
        var (before, atTime) = Labels(kind);
        var patterns = await db.PushPatterns.AsNoTracking().Where(p => p.IsActive &&
                (p.PushType.Label == before || p.PushType.Label == atTime) &&
                !db.PushSettings.Any(s => s.PushPatternId == p.Id && !s.IsEnabled))
            .Select(p => new { p.Id, p.PushType.Label }).OrderBy(p => p.Id).ToListAsync(ct);
        foreach (var pattern in patterns.DistinctBy(p => p.Label))
        {
            var due = pattern.Label == before ? target.DoDate.AddMinutes(-10) : target.DoDate;
            if (due <= now) continue;
            db.PushNotifications.Add(new PushNotification { UserId = target.OwnerId, PushPatternId = pattern.Id,
                CreateDate = now, SendDate = due, Token1 = target.Booker, Token2 = target.Service,
                Token3 = target.Center, Token4 = id.ToString() });
        }
    }
}
