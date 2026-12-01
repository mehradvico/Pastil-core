using System;
using System.Collections.Generic;

namespace Application.Services.FinanceSrvs.HesabfaSrv
{
    public sealed class HesabfaProviderPreviewDto
    {
        public int Total { get; set; }
        public int Active { get; set; }
        public int Approved { get; set; }
        public List<HesabfaProviderPreviewItem> Sample { get; set; } = new();
    }

    public sealed class HesabfaProviderPreviewItem
    {
        public long ProviderId { get; set; }
        public string Name { get; set; }
        public bool Active { get; set; }
        public bool Approved { get; set; }
    }

    public sealed class HesabfaProviderSyncProgressDto
    {
        public string RunId { get; set; }
        public string JobId { get; set; }
        public string Status { get; set; }
        public DateTime QueuedAtUtc { get; set; }
        public DateTime? StartedAtUtc { get; set; }
        public DateTime? FinishedAtUtc { get; set; }
        public long UpperProviderId { get; set; }
        public long LastProviderId { get; set; }
        public int Total { get; set; }
        public int Synced { get; set; }
        public int Created { get; set; }
        public int Existing { get; set; }
        public int Enriched { get; set; }
        public int FilledFields { get; set; }
        public int Failed { get; set; }
        public string LastError { get; set; }
        public List<long> FailedProviderIds { get; set; } = new();
    }

    public static class HesabfaProviderContactRules
    {
        public const string ContactFamily = "اشخاص:ارائه‌دهندگان پاستیل";

        public static object Create(string name, string tag, HesabfaProviderProfile profile = null)
        {
            var contact = new Dictionary<string, object>
            {
                ["name"] = name, ["contactType"] = profile?.ContactType ?? 0, ["tag"] = tag,
                ["isVendor"] = true, ["isCustomer"] = false, ["active"] = true, ["nodeFamily"] = ContactFamily
            };
            if (profile != null)
            {
                foreach (var field in profile.Fields()) contact[HesabfaProviderProfileRules.Camel(field.Key)] = field.Value;
                var note = contact.TryGetValue("note", out var value) ? value?.ToString() : "";
                var merged = HesabfaProviderMetadata.Merge(note, profile.ManagedNote);
                if (!string.IsNullOrWhiteSpace(merged)) contact["note"] = merged;
            }
            return contact;
        }
    }
}
