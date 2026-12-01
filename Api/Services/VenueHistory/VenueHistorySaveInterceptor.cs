using System.Data.Common;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Storage;

namespace Api.Services.VenueHistory;

/// <summary>Captures real database before-values, then inserts audit rows in the domain save's transaction.</summary>
public sealed class VenueHistorySaveInterceptor(IHttpContextAccessor accessor) : SaveChangesInterceptor
{
    private sealed record PendingEntry(EntityEntry Entry, string Action, string Changes, List<AuditScope> Scopes);
    private sealed record PendingSave(VenueHistoryRequest Request, DateTime At, List<PendingEntry> Entries, IDbContextTransaction? OwnedTransaction);
    private readonly Dictionary<DbContext, PendingSave> _pending = new();

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        Prepare(eventData.Context, false, default).GetAwaiter().GetResult();
        return result;
    }

    public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData,
        InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        await Prepare(eventData.Context, true, cancellationToken);
        return result;
    }

    private async ValueTask Prepare(DbContext? db, bool async, CancellationToken ct)
    {
        var request = VenueHistoryRequest.Get(accessor);
        if (db == null || request == null || _pending.ContainsKey(db)) return;
        db.ChangeTracker.DetectChanges();
        var entries = db.ChangeTracker.Entries()
            .Where(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted)
            .Where(e => e.Metadata.ClrType.Name != "VenueChangeLog").ToList();
        if (entries.Count == 0) return;

        IDbContextTransaction? owned = null;
        try
        {
            if (db.Database.CurrentTransaction == null && System.Transactions.Transaction.Current == null)
                owned = async ? await db.Database.BeginTransactionAsync(ct) : db.Database.BeginTransaction();
            var pending = new List<PendingEntry>();
            foreach (var entry in entries)
            {
                var state = entry.State;
                var before = state == EntityState.Added ? null : await VenueHistorySupport.DatabaseValues(entry, async, ct);
                // A detached Update() snapshot is not a trustworthy original. Never fabricate before-values.
                if (state != EntityState.Added && before == null) continue;
                var scopes = new List<AuditScope>();
                if (before != null) scopes.AddRange(await VenueHistorySupport.ResolveScopes(db, entry, before, async, ct));
                if (state != EntityState.Deleted)
                    scopes.AddRange(await VenueHistorySupport.ResolveScopes(db, entry, entry.CurrentValues, async, ct));
                if (scopes.Count == 0 && entry.Metadata.ClrType.Name == "User" && request.ProviderId > 0 &&
                    Convert.ToInt64(entry.Property("Id").CurrentValue) == request.OwnerUserId)
                    scopes.Add(new("provider", request.ProviderId.Value));
                if (scopes.Count == 0) continue;

                var changes = new List<VenueHistoryChange>();
                foreach (var property in entry.Properties)
                {
                    if (property.Metadata.IsPrimaryKey() || property.IsTemporary) continue;
                    var oldValue = before?[property.Metadata.Name];
                    var newValue = state == EntityState.Deleted ? null : property.CurrentValue;
                    if (state == EntityState.Modified && !property.IsModified) continue;
                    if (Equals(oldValue, newValue)) continue;
                    var redacted = VenueHistorySupport.IsRedacted(entry.Metadata, property.Metadata, oldValue, newValue);
                    changes.Add(new(property.Metadata.Name,
                        redacted ? null : VenueHistorySupport.SafeValue(entry.Metadata, property.Metadata, oldValue),
                        redacted ? null : VenueHistorySupport.SafeValue(entry.Metadata, property.Metadata, newValue), redacted));
                }
                if (state == EntityState.Modified && changes.Count == 0) continue;
                pending.Add(new(entry, state == EntityState.Added ? "Create" : state == EntityState.Deleted ? "Delete" : "Update",
                    JsonSerializer.Serialize(changes, VenueHistorySupport.JsonOptions), scopes.Distinct().ToList()));
            }
            _pending.Add(db, new(request, DateTime.UtcNow, pending, owned));
        }
        catch
        {
            if (owned != null)
            {
                if (async) { await owned.RollbackAsync(CancellationToken.None); await owned.DisposeAsync(); }
                else { owned.Rollback(); owned.Dispose(); }
            }
            throw;
        }
    }

    public override int SavedChanges(SaveChangesCompletedEventData eventData, int result)
    {
        Finish(eventData.Context, false, default).GetAwaiter().GetResult();
        return result;
    }

    public override async ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData eventData, int result,
        CancellationToken cancellationToken = default)
    {
        await Finish(eventData.Context, true, cancellationToken);
        return result;
    }

    private async ValueTask Finish(DbContext? db, bool async, CancellationToken ct)
    {
        if (db == null || !_pending.Remove(db, out var pending)) return;
        var count = 0;
        try
        {
            foreach (var change in pending.Entries)
                foreach (var scope in change.Scopes.DistinctBy(s => (s.Kind, s.ResolvedId)))
                {
                    await VenueHistorySupport.Insert(db, pending.Request, scope, pending.At, change.Action,
                        VenueHistorySupport.Limit(change.Entry.Metadata.ClrType.Name, 160),
                        VenueHistorySupport.EntityId(change.Entry), change.Changes, "SaveChanges", async, ct);
                    count++;
                }
            if (pending.OwnedTransaction != null)
            {
                if (async) await pending.OwnedTransaction.CommitAsync(ct);
                else pending.OwnedTransaction.Commit();
            }
            pending.Request.SavedEvents += count;
        }
        catch
        {
            // Never allow an outer caller to commit a domain write whose audit insert failed.
            var transaction = pending.OwnedTransaction ?? db.Database.CurrentTransaction;
            if (transaction != null)
            {
                if (async) await transaction.RollbackAsync(CancellationToken.None);
                else transaction.Rollback();
            }
            else System.Transactions.Transaction.Current?.Rollback();
            throw;
        }
        finally
        {
            if (pending.OwnedTransaction != null)
            {
                if (async) await pending.OwnedTransaction.DisposeAsync();
                else pending.OwnedTransaction.Dispose();
            }
        }
    }

    public override void SaveChangesFailed(DbContextErrorEventData eventData) =>
        Abort(eventData.Context, false).GetAwaiter().GetResult();

    public override Task SaveChangesFailedAsync(DbContextErrorEventData eventData, CancellationToken cancellationToken = default) =>
        Abort(eventData.Context, true).AsTask();

    public override void SaveChangesCanceled(DbContextEventData eventData) => Abort(eventData.Context, false).GetAwaiter().GetResult();

    public override Task SaveChangesCanceledAsync(DbContextEventData eventData, CancellationToken cancellationToken = default) =>
        Abort(eventData.Context, true).AsTask();

    private async ValueTask Abort(DbContext? db, bool async)
    {
        if (db == null || !_pending.Remove(db, out var pending) || pending.OwnedTransaction == null) return;
        if (async) { await pending.OwnedTransaction.RollbackAsync(CancellationToken.None); await pending.OwnedTransaction.DisposeAsync(); }
        else { pending.OwnedTransaction.Rollback(); pending.OwnedTransaction.Dispose(); }
    }
}

/// <summary>Only observes bulk-command metadata and affected rows; SQL and parameters are never retained.</summary>
public sealed class VenueHistoryBulkInterceptor(IHttpContextAccessor accessor) : DbCommandInterceptor
{
    public override int NonQueryExecuted(DbCommand command, CommandExecutedEventData eventData, int result)
    {
        Observe(eventData, result);
        return result;
    }

    public override ValueTask<int> NonQueryExecutedAsync(DbCommand command, CommandExecutedEventData eventData, int result,
        CancellationToken cancellationToken = default)
    {
        Observe(eventData, result);
        return ValueTask.FromResult(result);
    }

    private void Observe(CommandExecutedEventData data, int affected)
    {
        if (affected <= 0) return;
        var source = data.CommandSource.ToString();
        var request = VenueHistoryRequest.Get(accessor);
        if (request != null && !request.InsertingAudit && source is "ExecuteUpdate" or "ExecuteDelete" or "ExecuteSqlRaw") request.BulkMutation = true;
    }
}
