using Application.Services.FinanceSrvs.HesabfaSrv;
using System.Globalization;
using System.Text.Json;

namespace Api.Services.Hesabfa;

public sealed partial class HesabfaSyncService
{
    public async Task<object> PreviewCatalogAsync(CancellationToken ct)
    {
        _options.Validate();
        var rows = await _catalog.ReadAsync(ct);
        return new { Total = rows.Count, Products = rows.Count(x => x.ItemType == 0), Services = rows.Count(x => x.ItemType == 1),
            Providers = rows.Select(x => x.ProviderId).Distinct().Count(), SourceCurrency = "IRT", StockWrites = 0,
            BySource = rows.GroupBy(x => x.RowKey.Split(':')[0]).ToDictionary(x => x.Key, x => x.Count()) };
    }

    public string QueueCatalogSync()
    {
        _options.Validate();
        var runId = Guid.NewGuid().ToString("N");
        using var connection = _storage.GetConnection();
        var value = JsonSerializer.Serialize(new HesabfaCatalogProgress { RunId = runId, Status = "queued", QueuedAtUtc = DateTime.UtcNow });
        Set(connection, "catalogSync", value); Set(connection, "catalogRun:" + runId, value);
        return runId;
    }

    public void LinkCatalogJob(string runId, string jobId)
    {
        using var connection = _storage.GetConnection();
        Set(connection, "catalogJob:" + runId, jobId);
    }

    public HesabfaCatalogProgress? CatalogRunStatus(string runId)
    {
        if (!Guid.TryParseExact(runId, "N", out _)) throw new HesabfaException("شناسهٔ اجرای کاتالوگ معتبر نیست.");
        using var connection = _storage.GetConnection();
        var state = connection.GetAllEntriesFromHash(StateKey);
        var progress = ReadCatalogProgress(state?.GetValueOrDefault("catalogRun:" + runId));
        if (progress != null) progress.JobId = state?.GetValueOrDefault("catalogJob:" + runId);
        return progress;
    }

    private static HesabfaCatalogProgress? ReadCatalogProgress(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        try { return JsonSerializer.Deserialize<HesabfaCatalogProgress>(value); }
        catch (JsonException) { return null; }
    }

    private string CatalogPrefix => "Pastil/" + _options.Instance + "/catalog:";

    private async Task<Dictionary<string, JsonElement>> ReadCatalogAsync(CancellationToken ct)
    {
        var result = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        var codes = new HashSet<string>(StringComparer.Ordinal);
        var skip = 0;
        while (true)
        {
            var page = await _client.PostAsync("item/getItems", new { queryInfo = new { take = 100, skip, sortBy = "Code", sortDesc = false,
                filters = new[] { new { property = "Tag", @operator = "?*", value = CatalogPrefix } } } }, ct);
            var rows = page.GetProperty("List").EnumerateArray().ToArray();
            foreach (var row in rows)
            {
                var tag = Text(row, "Tag"); var code = Text(row, "Code");
                if (!tag.StartsWith(CatalogPrefix, StringComparison.Ordinal) || string.IsNullOrWhiteSpace(code) || !codes.Add(code) || !result.TryAdd(tag, row.Clone()))
                    throw new HesabfaException("نگاشت کاتالوگ تکراری یا خارج از محدوده است.");
            }
            skip += rows.Length;
            if (skip >= page.GetProperty("FilteredCount").GetInt32()) return result;
            if (rows.Length == 0 || skip > 100000) throw new HesabfaException("صفحه‌بندی کاتالوگ کامل نشد.");
        }
    }

    private sealed record CatalogChange(string Tag, Dictionary<string, object> Desired, JsonElement? Original);

    public async Task SyncCatalogAsync(string runId, CancellationToken ct)
    {
        if (!Guid.TryParseExact(runId, "N", out _)) throw new HesabfaException("شناسهٔ اجرای کاتالوگ معتبر نیست.");
        using var connection = _storage.GetConnection();
        var state = connection.GetAllEntriesFromHash(StateKey);
        var progress = ReadCatalogProgress(state?.GetValueOrDefault("catalogRun:" + runId))
            ?? new HesabfaCatalogProgress { RunId = runId, QueuedAtUtc = DateTime.UtcNow };
        progress.Status = "running"; Persist();
        try
        {
            _options.Validate();
            using var gate = connection.AcquireDistributedLock("hesabfa-lock:" + AccountId, TimeSpan.FromSeconds(10));
            var remote = await _client.ReadConnectionAsync(ct);
            if (remote.Closed) throw new HesabfaException("سال مالی مقصد بسته است.");
            var source = await _catalog.ReadAsync(ct);
            var existing = await ReadCatalogAsync(ct);
            var originals = new Dictionary<string, JsonElement>(existing, StringComparer.Ordinal);
            var desired = new Dictionary<string, Dictionary<string, object>>(StringComparer.Ordinal);
            foreach (var row in source)
            {
                var code = await ContactAsync("provider:" + row.ProviderId.ToString(CultureInfo.InvariantCulture), connection, ct);
                var fields = HesabfaCatalogRules.Fields(row, CatalogPrefix, remote.Currency, code);
                if (!desired.TryAdd(CatalogPrefix + row.RowKey, fields)) throw new HesabfaException("شناسهٔ تکراری در منبع کاتالوگ وجود دارد.");
            }
            var changes = new List<CatalogChange>();
            foreach (var entry in desired)
            {
                if (!existing.TryGetValue(entry.Key, out var original)) changes.Add(new(entry.Key, entry.Value, null));
                else
                {
                    if (Text(original, "ItemType") != entry.Value["itemType"].ToString()) throw new HesabfaException("نوع قلم نگاشت‌شدهٔ کاتالوگ تغییر کرده است.");
                    if (HesabfaCatalogRules.Matches(original, entry.Value)) progress.Existing++;
                    else changes.Add(new(entry.Key, entry.Value, original));
                }
            }
            foreach (var entry in existing.Where(x => !desired.ContainsKey(x.Key) && x.Value.TryGetProperty("Active", out var active) && active.ValueKind == JsonValueKind.True))
                changes.Add(new(entry.Key, new Dictionary<string, object> { ["tag"] = entry.Key, ["active"] = false }, entry.Value));
            progress.Total = changes.Count; Persist();
            foreach (var batch in changes.Chunk(40))
            {
                ct.ThrowIfCancellationRequested();
                var items = batch.Select(change =>
                {
                    var fields = new Dictionary<string, object>();
                    if (change.Original.HasValue)
                        foreach (var key in HesabfaCatalogRules.Writable)
                            if (change.Original.Value.TryGetProperty(key, out var value)) fields[HesabfaProviderProfileRules.Camel(key)] = value.Clone();
                    foreach (var pair in change.Desired) fields[pair.Key] = pair.Value;
                    return fields;
                }).ToArray();
                Dictionary<string, JsonElement> saved;
                try
                {
                    var response = await _client.PostAsync("item/batchSave", new { items }, ct,
                        StableId("catalog:" + AccountId + ":" + JsonSerializer.Serialize(items)));
                    saved = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
                    foreach (var item in response.EnumerateArray())
                        if (!saved.TryAdd(Text(item, "Tag"), item.Clone())) throw new HesabfaException("برچسب کاتالوگ در پاسخ تکراری است.");
                }
                catch (HesabfaException)
                {
                    // A timed-out batch may have succeeded. Reconcile the namespace before retrying any create.
                    saved = await ReadCatalogAsync(ct);
                }
                foreach (var change in batch)
                {
                    if (!saved.TryGetValue(change.Tag, out var item)) throw new HesabfaException("ارسال گروهی کاتالوگ کامل نشده؛ اجرای بعدی ابتدا برچسب‌ها را بازیابی می‌کند.");
                    HesabfaCatalogRules.Verify(item, change.Desired, change.Original);
                    if (change.Original == null) progress.Created++;
                    else if (!desired.ContainsKey(change.Tag)) progress.Deactivated++;
                    else progress.Updated++;
                    progress.Processed++;
                }
                Persist();
            }
            var final = await ReadCatalogAsync(ct);
            foreach (var entry in desired)
            {
                if (!final.TryGetValue(entry.Key, out var item)) throw new HesabfaException("یک قلم انتخاب‌شده در بازخوانی نهایی وجود ندارد.");
                HesabfaCatalogRules.Verify(item, entry.Value, originals.TryGetValue(entry.Key, out var original) ? original : null);
            }
            foreach (var change in changes.Where(x => !desired.ContainsKey(x.Tag)))
                HesabfaCatalogRules.Verify(final[change.Tag], change.Desired, change.Original);
            progress.Status = "completed"; progress.FinishedAtUtc = DateTime.UtcNow; Persist();
        }
        catch (Exception error)
        {
            progress.Status = error is OperationCanceledException && ct.IsCancellationRequested ? "cancelled" : "failed";
            progress.LastError = SafeMessage(error); progress.FinishedAtUtc = DateTime.UtcNow; Persist();
            if (error is OperationCanceledException && ct.IsCancellationRequested) throw;
            throw new HesabfaException(progress.LastError);
        }

        void Persist()
        {
            var value = JsonSerializer.Serialize(progress);
            Set(connection, "catalogSync", value); Set(connection, "catalogRun:" + runId, value);
        }
    }
}
