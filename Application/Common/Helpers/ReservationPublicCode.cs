using Microsoft.EntityFrameworkCore;
using Application.Common.Interface;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Application.Common.Helpers;

public sealed class ReservationPublicCode
{
    internal const string Missing = "کد ثبت نشده";
    public long Id { get; init; }
    public string Kind { get; init; }
    public string Code { get; init; }

    public static IQueryable<ReservationPublicCode> Query(IDataBaseContext db) =>
        db.ClinicReserves.Select(r => new ReservationPublicCode { Kind = "clinic", Id = r.Id, Code = r.ReserveCode })
        .Concat(db.CoachReserves.Select(r => new ReservationPublicCode { Kind = "coach", Id = r.Id, Code = r.ReserveCode }))
        .Concat(db.GroomerReserves.Select(r => new ReservationPublicCode { Kind = "groomer", Id = r.Id, Code = r.ReserveCode }))
        .Concat(db.PansionReserves.Select(r => new ReservationPublicCode { Kind = "pansion", Id = r.Id, Code = r.ReserveCode }))
        .Concat(db.SchoolReserves.Select(r => new ReservationPublicCode { Kind = "school", Id = r.Id, Code = r.ReserveCode }))
        .Concat(db.ConsultationPurchases.Select(r => new ReservationPublicCode { Kind = "consultationpurchase", Id = r.Id, Code = r.PurchaseCode }))
        .Concat(db.Trips.Select(r => new ReservationPublicCode { Kind = "trip", Id = r.Id, Code = r.ReserveCode }));

    internal static async Task<string> ForDisplayAsync(IDataBaseContext db, string kind, long id, CancellationToken ct = default)
    {
        kind = kind?.Trim().ToLowerInvariant();
        if (kind?.EndsWith("reserve", System.StringComparison.Ordinal) == true) kind = kind[..^6];
        if (kind is not ("clinic" or "coach" or "groomer" or "pansion" or "school" or "consultationpurchase" or "trip"))
            return null;
        var code = await Query(db).Where(r => r.Kind == kind && r.Id == id).Select(r => r.Code).FirstOrDefaultAsync(ct);
        return string.IsNullOrWhiteSpace(code) ? Missing : code;
    }
}
