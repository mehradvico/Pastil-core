using Entities.Entities;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Application.Services.ReservationTransferSrv;

public sealed partial class ReservationTransferService
{
    private async Task<List<TransferExtra>> MapExtrasAsync(string kind, Source source, long venueId, List<long> selected, CancellationToken ct)
    {
        selected ??= new();
        if (source.Extras.Count != selected.Count || selected.Any(x => x <= 0) || selected.Distinct().Count() != selected.Count)
            throw new TransferException("برای هر خدمت تکمیلی، یک خدمت جایگزین در مقصد انتخاب کنید.");
        if (selected.Count == 0) return new();
        var catalog = await _db.ReserveExtraPackages.AsNoTracking().Where(x =>
            x.Kind == kind && x.VenueId == venueId && x.Active && selected.Contains(x.Id))
            .Select(x => new TransferExtra(x.Id, x.Name, x.Price)).ToDictionaryAsync(x => x.Id, ct);
        if (catalog.Count != selected.Count) throw new TransferException("خدمت تکمیلی انتخاب‌شده در مقصد در دسترس نیست.");
        return selected.Select(id => catalog[id]).ToList();
    }

    private async Task ReplaceExtrasAsync(string kind, long id, IReadOnlyList<TransferExtra> extras, long admin, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        await _db.ReserveExtraPackageItems.Where(x => x.Kind == kind && x.ReserveId == id && !x.Removed)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.Removed, true).SetProperty(x => x.RemovalReason, "انتقال رزرو به مرکز جدید")
                .SetProperty(x => x.ChangedByUserId, admin).SetProperty(x => x.ChangedAt, now), ct);
        _db.ReserveExtraPackageItems.AddRange(extras.Select(x => new ReserveExtraPackageItem
        {
            Kind = kind, ReserveId = id, PackageId = x.Id, Name = x.Name, Price = x.Price, ChangedByUserId = admin, ChangedAt = now
        }));
    }
}
