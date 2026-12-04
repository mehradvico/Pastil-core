using Microsoft.EntityFrameworkCore;
using Persistence.Interface;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Application.Services.ReservationAutomationSrv
{
    /// <summary>Read-only adapters. All timestamps follow the native reservation clock (local time).</summary>
    public sealed class ReservationAutomationSource(IDataBaseContext context)
    {
        private static readonly string[] Kinds = { "clinic", "coach", "groomer", "pansion", "trip" };

        public async Task<List<ReservationAutomationSnapshot>> LoadAsync(DateTime activatedAt, CancellationToken ct)
        {
            var result = new List<ReservationAutomationSnapshot>();
            var activatedAtUtc = activatedAt.ToUniversalTime();
            // One DbContext cannot execute concurrent queries.
            foreach (var kind in Kinds)
            {
                var rows = await Query(kind).Where(r => r.CreatedAt >= activatedAt ||
                    r.PaidAt >= activatedAt || r.DecisionAt >= activatedAt ||
                    r.PaidAtUtc >= activatedAtUtc ||
                    r.DoneAt >= activatedAt || r.CancelledAt >= activatedAt ||
                    r.ScheduleChangedAt >= activatedAt || r.NativeStartedAt >= activatedAt ||
                    r.NativeStartedAtUtc >= activatedAtUtc ||
                    context.ReservationTimeChanges.Any(change => change.Kind == kind && change.ReserveId == r.ReserveId && change.RequestedAt >= activatedAt) ||
                    context.ReservationRefundRequests.Any(refund => refund.Kind == kind && refund.ReserveId == r.ReserveId &&
                        (refund.CreatedAt >= activatedAt || refund.DecidedAt >= activatedAt)) ||
                    context.ReservationAutomationFacts.Any(f => f.Kind == kind && f.ReserveId == r.ReserveId &&
                        f.UpdatedAt >= activatedAt)).ToListAsync(ct);
                result.AddRange(rows.Select(Map));
            }
            return result;
        }

        public async Task<ReservationAutomationSnapshot> FindAsync(string kind, long id, CancellationToken ct)
        {
            if (!Kinds.Contains(kind)) return null;
            var row = await Query(kind).FirstOrDefaultAsync(r => r.ReserveId == id, ct);
            return row == null ? null : Map(row);
        }

        private IQueryable<Row> Query(string kind)
        {
            // LoadAsync composes SQL predicates over these projection members. Bind every
            // timestamp it reads, including absent values: EF cannot translate access to
            // an unbound member of a projected Row by assuming its CLR default value.
            switch (kind)
            {
                case "clinic":
                    return context.ClinicReserves.AsNoTracking().Select(r => new Row
                    {
                        Kind = "clinic", ReserveId = r.Id, ReserveCode = r.ReserveCode, Service = r.Mode == 39 ? "homevet" : "vet",
                        CustomerId = r.BookerId, ProviderId = r.Clinic.OwnerId,
                        Name = r.Clinic.Name,
                        CustomerName = (r.Booker.FirstName ?? "") + " " + (r.Booker.LastName ?? ""),
                        ProviderName = (r.Clinic.Owner.FirstName ?? "") + " " + (r.Clinic.Owner.LastName ?? ""),
                        Pet = r.UserPet.Name, CreatedAt = r.CreateDate, PaidAt = r.PaidDate,
                        PaidAtUtc = null, NativeStartedAtUtc = null,
                        NativeStartedAt = r.CallStartDate,
                        ApprovalDeadline = r.OwnerApprovalDeadline,
                        StartAt = r.DoDate, EndAt = r.EndDate, ScheduleChangedAt = r.LastRescheduleDate,
                        DecisionAt = r.OwnerDecisionDate, DoneAt = r.DoneDate, CancelledAt = r.CancelDate,
                        Decision = r.OwnerDecision,
                        IsPaid = r.IsReserved || r.Status == 1 || r.Status == 2 ||
                            (r.PaymentPrice <= 0 && r.WalletPrice <= 0),
                        IsCancelled = r.IsCancel
                    });
                case "coach":
                    return context.CoachReserves.AsNoTracking().Select(r => new Row
                    {
                        Kind = "coach", ReserveId = r.Id, ReserveCode = r.ReserveCode, Service = "training",
                        FinalAmount = r.DoneDate.HasValue ? r.FinalAmount ?? r.Price : null,
                        CustomerId = r.BookerId, ProviderId = r.Coach.OwnerId,
                        Name = r.Coach.Name,
                        CustomerName = (r.Booker.FirstName ?? "") + " " + (r.Booker.LastName ?? ""),
                        ProviderName = (r.Coach.Owner.FirstName ?? "") + " " + (r.Coach.Owner.LastName ?? ""),
                        Pet = r.UserPet.Name, CreatedAt = r.CreateDate, PaidAt = r.PaidDate,
                        PaidAtUtc = null, NativeStartedAtUtc = null,
                        NativeStartedAt = r.CallStartDate,
                        ApprovalDeadline = r.OwnerApprovalDeadline,
                        StartAt = r.DoDate, EndAt = r.EndDate, ScheduleChangedAt = r.LastRescheduleDate,
                        DecisionAt = r.OwnerDecisionDate, DoneAt = r.DoneDate, CancelledAt = r.CancelDate,
                        Decision = r.OwnerDecision,
                        IsPaid = r.IsReserved || r.Status == 1 || r.Status == 2 ||
                            (r.PaymentPrice <= 0 && r.WalletPrice <= 0),
                        IsCancelled = r.IsCancel
                    });
                case "groomer":
                    return context.GroomerReserves.AsNoTracking().Select(r => new Row
                    {
                        Kind = "groomer", ReserveId = r.Id, ReserveCode = r.ReserveCode, Service = "grooming",
                        CustomerId = r.BookerId, ProviderId = r.Groomer.OwnerId,
                        Name = r.Groomer.Name,
                        CustomerName = (r.Booker.FirstName ?? "") + " " + (r.Booker.LastName ?? ""),
                        ProviderName = (r.Groomer.Owner.FirstName ?? "") + " " + (r.Groomer.Owner.LastName ?? ""),
                        Pet = r.UserPet.Name, CreatedAt = r.CreateDate, PaidAt = r.PaidDate,
                        PaidAtUtc = null, NativeStartedAt = null, NativeStartedAtUtc = null,
                        StartAt = r.DoDate, EndAt = r.EndDate, ScheduleChangedAt = r.LastRescheduleDate,
                        ApprovalDeadline = r.OwnerApprovalDeadline,
                        DecisionAt = r.OwnerDecisionDate, DoneAt = r.DoneDate, CancelledAt = r.CancelDate,
                        Decision = r.OwnerDecision,
                        IsPaid = r.IsReserved || r.Status == 1 || r.Status == 2 ||
                            (r.PaymentPrice <= 0 && r.WalletPrice <= 0),
                        IsCancelled = r.IsCancel
                    });
                case "pansion":
                    return context.PansionReserves.AsNoTracking().Select(r => new Row
                    {
                        Kind = "pansion", ReserveId = r.Id, ReserveCode = r.ReserveCode, Service = "boarding",
                        CustomerId = r.BookerId,
                        ProviderId = r.Pansion.Provider == null ? (long?)null : r.Pansion.Provider.UserId,
                        Name = r.Pansion.Name,
                        CustomerName = (r.Booker.FirstName ?? "") + " " + (r.Booker.LastName ?? ""),
                        ProviderName = r.Pansion.Provider == null ? "" :
                            (r.Pansion.Provider.User.FirstName ?? "") + " " + (r.Pansion.Provider.User.LastName ?? ""),
                        Pet = r.UserPet.Name, CreatedAt = r.CreateDate,
                        // Pansion has no PaidDate. A posted debit is an actual payment anchor;
                        // never substitute CreateDate for an unknown payment timestamp.
                        PaidAt = context.Wallets.Where(w => w.PansionReserveId == r.Id && !w.IsIncrease &&
                            !w.Painding && !w.Deleted).Select(w => (DateTime?)w.CreateDate).Min(),
                        PaidAtUtc = context.Payments.Where(p => p.CallBackTypeLabel == "PansionReserve" &&
                            p.CallBackId == r.Id.ToString() && p.IsSuccess == true)
                            .Select(p => p.AppliedDate).Min(),
                        StartAt = r.FromDate, EndAt = r.ToDate,
                        ScheduleChangedAt = context.ReservationTransfers.Where(t => t.Kind == "pansion" && t.ReserveId == r.Id)
                            .Max(t => (DateTime?)t.CreatedAt), NativeStartedAt = null,
                        NativeStartedAtUtc = context.PansionStayEvents.Where(e => e.PansionReserveId == r.Id &&
                            e.Kind == Entities.Entities.NotificationWorkflowField.PansionStayEventKind.Arrival)
                            .Select(e => (DateTime?)e.CreatedAtUtc).Min(),
                        DaycareDate = r.SchoolCreateDate, DaycareStart = r.StartTime, DaycareEnd = r.EndTime,
                        ApprovalDeadline = r.OwnerApprovalDeadline,
                        DecisionAt = r.OwnerDecisionDate, DoneAt = r.DoneDate, CancelledAt = r.CancelDate,
                        Decision = r.OwnerDecision,
                        IsPaid = r.IsReserved || r.StatusId == 47 || r.StatusId == 48 ||
                            (r.PaymentPrice <= 0 && r.WalletPrice <= 0),
                        IsCancelled = r.IsCancel
                    });
                case "trip":
                    return context.Trips.AsNoTracking().Select(r => new Row
                    {
                        Kind = "trip", ReserveId = r.Id, ReserveCode = r.ReserveCode, Service = "taxi", CustomerId = r.UserId,
                        ProviderId = r.Driver == null ? (long?)null : r.Driver.OwnerId,
                        Name = "پت‌تاکسی",
                        CustomerName = (r.User.FirstName ?? "") + " " + (r.User.LastName ?? ""),
                        ProviderName = r.Driver == null ? "" :
                            (r.Driver.Owner.FirstName ?? "") + " " + (r.Driver.Owner.LastName ?? ""),
                        Pet = r.UserPet == null ? "" : r.UserPet.Name, CreatedAt = r.CreateDate,
                        PaidAt = r.ManualPayDate ?? context.Wallets.Where(w => w.TripId == r.Id &&
                            !w.IsIncrease && !w.Painding && !w.Deleted)
                            .Select(w => (DateTime?)w.CreateDate).Min(),
                        PaidAtUtc = context.Payments.Where(p => p.TripId == r.Id && p.IsSuccess == true)
                            .Select(p => p.AppliedDate).Min(),
                        StartAt = r.ScheduledDepartureAt ?? r.TripStartDateTime,
                        ScheduleChangedAt = null, NativeStartedAtUtc = null,
                        // On a return leg pickup on the outbound leg has already happened.
                        // This is only used as evidence that service began, not as a historical pickup anchor.
                        NativeStartedAt = r.ProgressStageId >= 3 || r.IsReturnLeg ? r.ProgressUpdateDate : null,
                        // ProgressUpdateDate ceases to be the acceptance timestamp after another stage.
                        DecisionAt = (r.TripStatusId == 77 && r.CancelInitiatorId == 1) ||
                            (r.TripStatusId == 76 && r.ProgressStageId <= 1 && !r.IsReturnLeg) ?
                            r.ProgressUpdateDate : null,
                        DoneAt = r.TripStatusId == 78 ? r.ProgressUpdateDate : null,
                        CancelledAt = r.TripStatusId == 77 ? r.ProgressUpdateDate : null,
                        Decision = r.TripStatusId == 75 ? 1 : r.TripStatusId == 77 ?
                            (r.CancelInitiatorId == 1 ? 3 : 0) : 2,
                        IsPaid = r.IsPaid || (r.PaymentPrice <= 0 && r.WalletPrice <= 0),
                        IsCancelled = r.TripStatusId == 77
                    });
                default:
                    throw new ArgumentOutOfRangeException(nameof(kind));
            }
        }

        private static ReservationAutomationSnapshot Map(Row row)
        {
            var start = Valid(row.StartAt);
            var end = Valid(row.EndAt);
            // Daycare stores a date and a local clock string instead of full datetimes.
            if (row.DaycareDate.HasValue)
            {
                start = ParseClock(row.DaycareDate.Value, row.DaycareStart);
                end = ParseClock(row.DaycareDate.Value, row.DaycareEnd);
                if (start.HasValue && end < start) end = end.Value.AddDays(1);
            }
            var revision = string.Join("-", Stamp(start), Stamp(end), Stamp(row.ScheduleChangedAt));
            return new ReservationAutomationSnapshot(row.Kind, row.ReserveId, row.ReserveCode, row.Service,
                row.CustomerId, row.ProviderId, row.Name ?? "", row.CustomerName?.Trim() ?? "",
                row.ProviderName?.Trim() ?? "", row.Pet ?? "", row.CreatedAt,
                Valid(row.PaidAt) ?? FromUtc(row.PaidAtUtc), start, end, Valid(row.DecisionAt), Valid(row.DoneAt),
                Valid(row.CancelledAt), row.Decision, row.IsPaid, row.IsCancelled, revision)
            {
                NativeStartedAt = Valid(row.NativeStartedAt) ?? FromUtc(row.NativeStartedAtUtc),
                ScheduleChangedAt = Valid(row.ScheduleChangedAt),
                ApprovalDeadline = Valid(row.ApprovalDeadline),
                FinalAmount = row.FinalAmount
            };
        }

        private static DateTime? Valid(DateTime? value) =>
            value.HasValue && value.Value > DateTime.MinValue ? value : null;

        private static string Stamp(DateTime? value) =>
            Valid(value)?.Ticks.ToString(CultureInfo.InvariantCulture) ?? "0";

        private static DateTime? FromUtc(DateTime? value) => Valid(value).HasValue
            ? DateTime.SpecifyKind(value.Value, DateTimeKind.Utc).ToLocalTime() : null;

        private static DateTime? ParseClock(DateTime day, string clock) =>
            TimeSpan.TryParse(clock, CultureInfo.InvariantCulture, out var time) &&
            time >= TimeSpan.Zero && time < TimeSpan.FromDays(1) ? day.Date.Add(time) : null;

        private sealed class Row
        {
            public string Kind { get; set; }
            public long ReserveId { get; set; }
            public string ReserveCode { get; set; }
            public string Service { get; set; }
            public long CustomerId { get; set; }
            public long? ProviderId { get; set; }
            public string Name { get; set; }
            public string CustomerName { get; set; }
            public string ProviderName { get; set; }
            public string Pet { get; set; }
            public DateTime CreatedAt { get; set; }
            public DateTime? PaidAt { get; set; }
            public DateTime? PaidAtUtc { get; set; }
            public DateTime? StartAt { get; set; }
            public DateTime? EndAt { get; set; }
            public DateTime? DecisionAt { get; set; }
            public DateTime? DoneAt { get; set; }
            public DateTime? CancelledAt { get; set; }
            public DateTime? ScheduleChangedAt { get; set; }
            public DateTime? ApprovalDeadline { get; set; }
            public double? FinalAmount { get; set; }
            public DateTime? NativeStartedAt { get; set; }
            public DateTime? NativeStartedAtUtc { get; set; }
            public DateTime? DaycareDate { get; set; }
            public string DaycareStart { get; set; }
            public string DaycareEnd { get; set; }
            public int Decision { get; set; }
            public bool IsPaid { get; set; }
            public bool IsCancelled { get; set; }
        }
    }
}

