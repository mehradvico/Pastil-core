using Application.Services.FinanceSrvs.HesabfaSrv;
using Microsoft.EntityFrameworkCore;
using System.Text.Json;

namespace Api.Services.Hesabfa;

public sealed partial class HesabfaSyncService
{
    public async Task<HesabfaProviderPreviewDto> PreviewProvidersAsync(CancellationToken ct)
    {
        _options.Validate();
        var query = _db.Providers.AsNoTracking().Where(x => !x.Deleted);
        return new HesabfaProviderPreviewDto
        {
            Total = await query.CountAsync(ct),
            Active = await query.CountAsync(x => x.Active, ct),
            Approved = await query.CountAsync(x => x.Approved, ct),
            Sample = await query.OrderBy(x => x.Id).Take(20).Select(x => new HesabfaProviderPreviewItem
            {
                ProviderId = x.Id, Name = (x.User.FirstName ?? "") + " " + (x.User.LastName ?? ""),
                Active = x.Active, Approved = x.Approved
            }).ToListAsync(ct)
        };
    }

    public string QueueProviderSync()
    {
        _options.Validate();
        var runId = Guid.NewGuid().ToString("N");
        using var connection = _storage.GetConnection();
        var queued = JsonSerializer.Serialize(new HesabfaProviderSyncProgressDto
        {
            RunId = runId, Status = "queued", QueuedAtUtc = DateTime.UtcNow
        });
        Set(connection, "providerSync", queued);
        Set(connection, "providerRun:" + runId, queued);
        return runId;
    }

    public void LinkProviderJob(string runId, string jobId)
    {
        using var connection = _storage.GetConnection();
        Set(connection, "providerJob:" + runId, jobId);
    }

    public HesabfaProviderSyncProgressDto? ProviderRunStatus(string runId)
    {
        if (!Guid.TryParseExact(runId, "N", out _)) throw new HesabfaException("شناسهٔ اجرای انتقال معتبر نیست.");
        using var connection = _storage.GetConnection();
        var state = connection.GetAllEntriesFromHash(StateKey);
        var progress = ReadProviderProgress(state?.GetValueOrDefault("providerRun:" + runId));
        if (progress != null) progress.JobId = state?.GetValueOrDefault("providerJob:" + runId);
        return progress;
    }

    public async Task SyncProvidersAsync(string runId, CancellationToken ct)
    {
        if (!Guid.TryParseExact(runId, "N", out _)) throw new HesabfaException("شناسهٔ اجرای انتقال معتبر نیست.");
        using var connection = _storage.GetConnection();
        var state = connection.GetAllEntriesFromHash(StateKey);
        var progress = ReadProviderProgress(state?.GetValueOrDefault("providerRun:" + runId))
            ?? new HesabfaProviderSyncProgressDto { RunId = runId, QueuedAtUtc = DateTime.UtcNow };
        progress.Status = "running"; progress.StartedAtUtc = DateTime.UtcNow;
        Persist();
        try
        {
            _options.Validate();
            using var gate = connection.AcquireDistributedLock("hesabfa-lock:" + AccountId, TimeSpan.FromSeconds(10));
            // Contact synchronization does not write journals or depend on their AutoSync switch.
            await _client.ReadConnectionAsync(ct);
            var upperId = await _db.Providers.AsNoTracking().Where(x => !x.Deleted).MaxAsync(x => (long?)x.Id, ct) ?? 0;
            progress.UpperProviderId = upperId;
            progress.Total = await _db.Providers.AsNoTracking().CountAsync(x => !x.Deleted && x.Id <= upperId, ct);
            Persist();
            while (true)
            {
                ct.ThrowIfCancellationRequested();
                var ids = await _db.Providers.AsNoTracking()
                    .Where(x => !x.Deleted && x.Id > progress.LastProviderId && x.Id <= upperId)
                    .OrderBy(x => x.Id).Select(x => x.Id).Take(100).ToListAsync(ct);
                if (ids.Count == 0) break;
                foreach (var id in ids)
                {
                    ct.ThrowIfCancellationRequested();
                    try
                    {
                        var code = await ContactAsync("provider:" + id.ToString(System.Globalization.CultureInfo.InvariantCulture), connection, ct,
                            created => { if (created) progress.Created++; else progress.Existing++; });
                        var filled = await EnrichProviderAsync(id, code, ct);
                        if (filled > 0) { progress.Enriched++; progress.FilledFields += filled; }
                        progress.Synced++;
                    }
                    catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
                    catch (Exception error)
                    {
                        progress.Failed++;
                        if (progress.FailedProviderIds.Count < 100) progress.FailedProviderIds.Add(id);
                        progress.LastError = SafeMessage(error);
                        // Stop on transport/auth/rate-limit failures. The next run safely finds
                        // contacts already created by tag; it never repeats anonymous creates.
                        if (error is not HesabfaException || error is HesabfaException { OutcomeUnknown: true }
                            || error is HesabfaException { ErrorCode: 101 })
                            throw;
                    }
                    finally
                    {
                        progress.LastProviderId = id;
                        Persist();
                    }
                }
            }
            progress.Status = progress.Failed == 0 ? "completed" : "completedWithErrors";
            progress.FinishedAtUtc = DateTime.UtcNow;
            Persist();
            if (progress.Failed > 0) throw new HesabfaException("برخی ارائه‌دهندگان منتقل نشدند؛ شناسه‌ها در وضعیت اتصال ثبت شده‌اند.");
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            progress.Status = "cancelled"; progress.FinishedAtUtc = DateTime.UtcNow; Persist(); throw;
        }
        catch (Exception error)
        {
            progress.Status = "failed"; progress.FinishedAtUtc = DateTime.UtcNow;
            progress.LastError = SafeMessage(error); Persist();
            throw new HesabfaException(progress.LastError);
        }

        void Persist()
        {
            var value = JsonSerializer.Serialize(progress);
            Set(connection, "providerSync", value);
            Set(connection, "providerRun:" + runId, value);
        }
    }

    private static HesabfaProviderSyncProgressDto? ReadProviderProgress(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        try { return JsonSerializer.Deserialize<HesabfaProviderSyncProgressDto>(value); }
        catch (JsonException) { return null; }
    }

    private async Task<int> EnrichProviderAsync(long id, string code, CancellationToken ct)
    {
        var original = await _client.PostAsync("contact/get", new { code }, ct);
        var tag = "Pastil/" + _options.Instance + "/provider:" + id.ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (HesabfaProviderProfileRules.Value(original, "Code") != code || HesabfaProviderProfileRules.Value(original, "Tag") != tag)
            throw new HesabfaException("نگاشت شخص ارائه‌دهنده پیش از تکمیل تغییر کرده است.");
        var source = await _profiles.ReadAsync(id, ct);
        var update = HesabfaProviderProfileRules.FillMissing(original, source);
        if (update.ChangedFields.Count == 0) return 0;
        // Updating the same Code is naturally idempotent; uncertain outcomes are read back on
        // the next run, and only fields still empty are candidates for another update.
        var saved = await _client.PostAsync("contact/save", new { contact = update.Contact }, ct, Guid.NewGuid());
        HesabfaProviderProfileRules.Verify(saved, original, update);
        return update.ChangedFields.Count;
    }
}
