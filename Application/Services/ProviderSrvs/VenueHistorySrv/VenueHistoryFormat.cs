using System;
using System.Collections.Generic;
using System.Text.Json;

namespace Application.Services.ProviderSrvs.VenueHistorySrv;

public static class VenueHistoryFormat
{
    public static readonly IReadOnlySet<string> VenueKinds = new HashSet<string>(StringComparer.Ordinal)
        { "clinic", "coach", "groomer", "pansion", "school", "store" };
    public static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
}
