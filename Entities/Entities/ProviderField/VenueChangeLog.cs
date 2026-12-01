using System;

namespace Entities.Entities.ProviderField
{
    /// <summary>Append-only provider-panel history. Scope is a venue or a provider; no cascading foreign keys.</summary>
    public class VenueChangeLog
    {
        public long Id { get; set; }
        public DateTime OccurredAtUtc { get; set; }
        public long ActorUserId { get; set; }
        public string ActorName { get; set; }
        public string ScopeKind { get; set; }
        public long ScopeId { get; set; }
        public string Action { get; set; }
        public string EntityType { get; set; }
        public string EntityId { get; set; }
        public string ChangesJson { get; set; }
        public string Source { get; set; }
    }
}
