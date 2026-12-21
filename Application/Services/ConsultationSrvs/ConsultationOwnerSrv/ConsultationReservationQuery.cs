using Entities.Entities;
using Entities.Entities.ProviderField;
using System.Linq;

namespace Application.Services.ConsultationSrvs.ConsultationOwnerSrv
{
    public sealed class ConsultationReservation
    {
        public ConsultationPurchase Purchase { get; init; }
        public SettlementKindEnum Kind { get; init; }
        public long? VenueId { get; init; }
        public string VenueName { get; init; }
    }

    public static class ConsultationReservationQuery
    {
        public static IQueryable<ConsultationReservation> Classify(IQueryable<ConsultationPurchase> source)
        {
            // A purchase's venue is authoritative. A legacy provider-only purchase can
            // be classified by an unambiguous activity, but must not acquire a guessed venue.
            return source.Select(p => new
                {
                    Purchase = p,
                    IsClinicProvider = p.ProviderId != null && p.Provider != null &&
                        (p.Provider.Clinics.Any(v => !v.Deleted) || p.Provider.RoleAssignments.Any(r =>
                            r.Approved && !r.Deleted && r.ProviderRole.Label == ProviderRoleLabels.Clinic)),
                    IsCoachProvider = p.ProviderId != null && p.Provider != null &&
                        (p.Provider.Coaches.Any(v => !v.Deleted) || p.Provider.RoleAssignments.Any(r =>
                            r.Approved && !r.Deleted && r.ProviderRole.Label == ProviderRoleLabels.Coach)),
                })
                .Select(row => new ConsultationReservation
                {
                    Purchase = row.Purchase,
                    Kind = row.Purchase.ClinicId != null ? SettlementKindEnum.Clinic
                        : row.Purchase.CoachId != null ? SettlementKindEnum.Coach
                        : row.IsClinicProvider && !row.IsCoachProvider ? SettlementKindEnum.Clinic
                        : row.IsCoachProvider && !row.IsClinicProvider ? SettlementKindEnum.Coach
                        : SettlementKindEnum.Consultation,
                    VenueId = row.Purchase.ClinicId ?? row.Purchase.CoachId,
                    VenueName = row.Purchase.ClinicId != null ? row.Purchase.Clinic.Name
                        : row.Purchase.CoachId != null ? row.Purchase.Coach.Name
                        : ((row.Purchase.Provider.User.FirstName ?? "") + " " + (row.Purchase.Provider.User.LastName ?? "")).Trim(),
                });
        }
    }
}
