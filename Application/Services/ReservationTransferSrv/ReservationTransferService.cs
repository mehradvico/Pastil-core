using Application.Common.Dto.Result;
using Application.Services.ClinicSrvs.ClinicReserveSrv;
using Application.Services.CoachSrvs.CoachReserveSrv;
using Application.Services.GroomerSrvs.GroomerReserveSrv;
using Application.Services.ReserveRescheduleSrv;
using Application.Services.TripSrv.PriceCalculationSrv.Iface;
using Entities.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Application.Common.Interface;
using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Application.Services.ReservationTransferSrv;

public sealed partial class ReservationTransferService
{
    private readonly IDataBaseContext _db;
    private readonly ClinicReserveService _clinic;
    private readonly CoachReserveService _coach;
    private readonly GroomerReserveService _groomer;
    private readonly IPriceCalculationService _tripPricing;
    private readonly TransferSettlementService _finance;
    private readonly ILogger<ReservationTransferService> _logger;
    private readonly IVenueCallActivity _calls;

    public ReservationTransferService(IDataBaseContext db, ClinicReserveService clinic, CoachReserveService coach,
        GroomerReserveService groomer, IPriceCalculationService tripPricing, ILogger<ReservationTransferService> logger,
        IVenueCallActivity calls = null)
    {
        _db = db;
        _clinic = clinic;
        _coach = coach;
        _groomer = groomer;
        _tripPricing = tripPricing;
        _finance = new TransferSettlementService(db);
        _logger = logger;
        _calls = calls;
    }

    public async Task<object> HistoryAsync(string kind, long id, CancellationToken ct)
    {
        return await _db.ReservationTransfers.AsNoTracking().Where(x => x.Kind == kind && x.ReserveId == id)
            .OrderByDescending(x => x.Id)
            .Select(x => new { x.Id, x.AdminId, x.CreatedAt, x.Reason, x.FromVenueId, x.ToVenueId,
                x.SourceJson, x.DestinationJson, x.PreviewJson }).ToListAsync(ct);
    }

    private async Task<BaseResultDto<T>> RunAsync<T>(Func<Task<T>> work)
    {
        try { return new(true, await work()); }
        catch (TransferException e) { return new(false, e.Message, default); }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            _logger.LogError(e, "Reservation transfer failed.");
            return new(false, "بررسی یا ثبت انتقال انجام نشد. اطلاعات رزرو را دوباره دریافت کنید.", default);
        }
    }

    private Task<TransferPlan> PlanAsync(string kind, Source source, ReservationTransferInput input, bool candidate, CancellationToken ct)
    {
        var ids = input.PackageIds ?? new();
        if ((!candidate && ids.Count != source.Packages.Count) || ids.Any(x => x <= 0) || ids.Distinct().Count() != ids.Count)
            throw new TransferException("برای هر خدمت، یک بستهٔ مجزا در مقصد انتخاب کنید.");
        var start = input.Start ?? source.Start;
        if (start.HasValue)
            start = start.Value.Date.AddHours(start.Value.Hour).AddMinutes(start.Value.Minute);
        return kind switch
        {
            "clinic" when start.HasValue => _clinic.PlanTransferAsync(source, input.VenueId, start.Value, ids, candidate, ct),
            "coach" when start.HasValue => _coach.PlanTransferAsync(source, input.VenueId, start.Value, ids, candidate, ct),
            "groomer" when start.HasValue => _groomer.PlanTransferAsync(source, input.VenueId, start.Value, ids, candidate, ct),
            "school" when ids.Count == 1 => SchoolAsync(source, input.VenueId, ids[0], input.Start.HasValue ? start : null, ct),
            "pansion" when ids.Count == 0 => PansionAsync(source, input.VenueId, start, input.End, ct),
            _ => throw new TransferException(Resource.Notification.InvalidData)
        };
    }

    private record Review(Source Source, TransferPlan Plan, TripChange Trip, TransferFinanceQuote Finance, TransferPreview Preview,
        Destination Venue, List<TransferExtra> Extras, TransferDiscount Rebate);

    public Task<BaseResultDto<TransferPreview>> PreviewAsync(string kind, long id, ReservationTransferInput input, CancellationToken ct) =>
        RunAsync(async () => (await ReviewAsync(kind, id, input, ct)).Preview);

    private static string Fingerprint(object value) => Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(value)));
    private static string InputKey(ReservationTransferInput input) =>
        Fingerprint(new { input.VenueId, input.Start, input.End, input.PackageIds, input.ExtraPackageIds });

    private async Task<Review> ReviewAsync(string kind, long id, ReservationTransferInput input, CancellationToken ct)
    {
        if (input == null || input.VenueId <= 0) throw new TransferException(Resource.Notification.InvalidData);
        var source = await SourceAsync(kind, id, ct);
        var venue = await VenueQuery(kind, input.VenueId).SingleOrDefaultAsync(ct);
        if (venue == null || !venue.Active || venue.OwnerId is not > 0 || venue.Id == source.VenueId)
            throw new TransferException("مرکز مقصد فعال و متفاوت از مرکز فعلی باید انتخاب شود.");
        var plan = await PlanAsync(kind, source, input, false, ct);
        var extras = await MapExtrasAsync(kind, source, venue.Id, input.ExtraPackageIds, ct);
        var total = plan.Price + extras.Sum(e => e.Price);
        var rebate = await DiscountAsync(kind, source, venue, plan, ct);
        var discount = rebate.Amount;
        var required = plan.Online - discount;
        var quote = await _finance.QuoteAsync(kind, id, source.OriginalPaid, required, ct);
        var trip = await TripAsync(kind, id, venue, plan.Start, plan.End, ct);
        var conflict = quote.PaymentPending ? TransferSettlementService.BankCheck : trip.Conflict;
        var revision = await _db.ReservationTransfers.Where(x => x.Kind == kind && x.ReserveId == id).MaxAsync(x => (long?)x.Id, ct);
        var token = conflict != null ? null : Fingerprint(new
        {
            kind, id, revision, input = InputKey(input), source.VenueId, source.Start, source.End, source.Price,
            source.Packages, source.Extras, source.Discount, destination = new { venue.Id, venue.Name, venue.Address, venue.OwnerId, extras,
                x = venue.Location?.X, y = venue.Location?.Y, plan.Start, plan.End, plan.Price, plan.Online, plan.Packages, plan.GrossSitePercent, plan.Sessions, plan.ServiceLines },
            rebate, required, quote, trip = new { trip.Id, trip.Departure, trip.Price, trip.Description }
        });
        var preview = new TransferPreview(venue.Id, venue.Name, plan.Start, plan.End, total - discount, discount,
            required, quote.NetPaid, quote.OutstandingAmount, quote.RefundAmount, total - plan.Online, trip.Description, conflict, token)
            { Sessions = plan.Sessions };
        return new(source, plan, trip, quote, preview, venue, extras, rebate);
    }

    public Task<BaseResultDto<TransferPreview>> CommitAsync(string kind, long id, ReservationTransferInput input, long admin, CancellationToken ct) =>
        RunAsync(async () =>
        {
            var reason = input?.Reason?.Trim();
            if (admin <= 0 || string.IsNullOrWhiteSpace(reason) || reason.Length > 2000 || input?.PreviewToken?.Length != 64)
                throw new TransferException("پیش‌نمایش معتبر و دلیل انتقال (حداکثر ۲۰۰۰ نویسه) لازم است.");
            await using var tx = await _db.BeginTransactionAsync(IsolationLevel.Serializable, ct);
            await _db.AcquireTransactionLockAsync($"reserve-edit:{kind}:{id}", cancellationToken: ct);
            var prior = await _db.ReservationTransfers.AsNoTracking().SingleOrDefaultAsync(x =>
                x.Kind == kind && x.ReserveId == id && x.PreviewToken == input.PreviewToken, ct);
            if (prior != null)
            {
                using var json = JsonDocument.Parse(prior.DestinationJson);
                if (prior.AdminId != admin || prior.Reason != reason || json.RootElement.GetProperty("InputKey").GetString() != InputKey(input))
                    throw new TransferException("این پیش‌نمایش قبلاً برای انتقال دیگری استفاده شده است.");
                return JsonSerializer.Deserialize<TransferPreview>(prior.PreviewJson);
            }
            await _db.AcquireTransactionLockAsync($"{kind}-slot:{input.VenueId}", cancellationToken: ct);
            await _db.AcquireTransactionLockAsync($"reservation-automation:{kind}:{id}", cancellationToken: ct);
            var (source, plan, trip, quote, preview, venue, extras, rebate) = await ReviewAsync(kind, id, input, ct);
            if (preview.Conflict != null) throw new TransferException(preview.Conflict);
            if (preview.PreviewToken != input.PreviewToken)
                throw new TransferException("قیمت، برنامه یا وضعیت رزرو تغییر کرده است. پیش‌نمایش تازه را بررسی و تأیید کنید.");
            var now = DateTime.Now;
            var audit = new ReservationTransfer
            {
                Kind = kind, ReserveId = id, FromVenueId = source.VenueId, ToVenueId = venue.Id, AdminId = admin,
                CreatedAt = now, Reason = reason, PreviewToken = preview.PreviewToken, SourceRebateId = source.RebateId,
                SourceJson = JsonSerializer.Serialize(new { source.VenueId, source.VenueName, source.Start, source.End, source.Packages, source.Extras,
                    source.Price, PaymentPrice = source.OriginalPaid, quote.NetPaid, source.Online, source.RebateId, source.Discount,
                    source.Row.SiteShare, source.Row.ProviderShare, source.Row.OwnerDecision }),
                DestinationJson = JsonSerializer.Serialize(new { InputKey = InputKey(input), venue.Id, venue.Name, plan.Packages, Extras = extras,
                    plan.Start, plan.End, plan.Price, plan.Online, plan.Sessions, preview.Discount, TripId = trip.Id, trip.Departure, TripPrice = trip.Price,
                    OwnerDecision = 1, ProviderRequestNotification = new { UserId = venue.OwnerId, PushQueued = true, SmsQueued = true } }),
                PreviewJson = JsonSerializer.Serialize(preview)
            };
            _db.ReservationTransfers.Add(audit);
            await _db.SaveChangesAsync(ct);
            if (!await _finance.RecordAsync(kind, id, source.Row.BookerId, audit.Id, source.OriginalPaid, preview.Price,
                preview.RequiredDeposit, quote, ct)) throw new TransferException("اطلاعات پرداخت تغییر کرده است. پیش‌نمایش را دوباره بررسی کنید.");
            await plan.Apply(rebate);
            if (extras.Count > 0) await ReplaceExtrasAsync(kind, id, extras, admin, ct);
            trip.Apply();
            await _db.ReservationCancellationRequests.Where(x => x.Kind == kind && x.ReserveId == id && x.Status == "pending")
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, "transferred").SetProperty(x => x.DecidedAt, now)
                    .SetProperty(x => x.DecidedByUserId, admin).SetProperty(x => x.DecisionReason, reason), ct);
            var proposal = await _db.ReservationTimeChanges.AsTracking().SingleOrDefaultAsync(x =>
                x.Kind == kind && x.ReserveId == id && x.Status == ReservationTimeChanges.Pending, ct);
            if (proposal != null)
                await new ReservationTimeChanges(_db).InvalidateAsync(proposal, ReservationTimeChanges.Superseded, now, ct);
            var destinationService = plan.Packages.FirstOrDefault()?.Name ?? "رزرو پانسیون و مهد پت";
            await NotifyAsync(kind, id, source, venue, preview, destinationService, now, ct);
            await _db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return preview;
        });
}
