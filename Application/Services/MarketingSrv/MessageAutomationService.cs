using Application.Services.CommonSrv.PushNotificationSrv.Iface;
using Application.Services.Accounting.UserPetSrv;
using Entities.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Persistence.Interface;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Application.Services.MarketingSrv
{
    public interface IMessageAutomationService
    {
        Task<int> RunAsync(CancellationToken cancellationToken = default);
    }

    // Only current, due events are dispatched. No future notification is queued, so cancellation,
    // rescheduling and completed actions are evaluated again on every run.
    public partial class MessageAutomationService : IMessageAutomationService
    {
        private readonly IDataBaseContext _context;
        private readonly IPushNotificationService _push;
        private readonly ILogger<MessageAutomationService> _logger;
        private readonly IPetProfileClubGift _gift;
        private readonly Workflows.IUpcomingCapacityProbe _capacity;
        private readonly TimeProvider _clock;
        private readonly List<Candidate> _candidates = new();
        private List<long> _admins;
        private sealed record Candidate(string Label, long UserId, string Key, string Path, bool Marketing,
            int Priority, string[] Tokens, Func<Task<bool>> StillValid);

        public MessageAutomationService(IDataBaseContext context, IPushNotificationService push, ILogger<MessageAutomationService> logger, IPetProfileClubGift gift,
            Workflows.IUpcomingCapacityProbe capacity = null, TimeProvider clock = null)
        { _context = context; _push = push; _logger = logger; _gift = gift; _capacity = capacity; _clock = clock ?? TimeProvider.System; }

        public async Task<int> RunAsync(CancellationToken cancellationToken = default)
        {
            _candidates.Clear();
            _admins = null;
            var now = _clock.GetLocalNow().DateTime;
            await CollectSafelyAsync("reservations", () => CollectReservationsAsync(now, cancellationToken), cancellationToken);
            await CollectSafelyAsync("orders", () => CollectOrdersAsync(now, cancellationToken), cancellationToken);
            await CollectSafelyAsync("accounts", () => CollectAccountsAsync(now, cancellationToken), cancellationToken);
            await CollectSafelyAsync("providers", () => CollectProvidersAsync(now, cancellationToken), cancellationToken);
            await CollectSafelyAsync("activity", () => CollectActivityAsync(now, cancellationToken), cancellationToken);
            await CollectSafelyAsync("repeat", () => CollectRepeatPurchasesAsync(now, cancellationToken), cancellationToken);
            await CollectSafelyAsync("growth", () => CollectGrowthAsync(now, cancellationToken), cancellationToken);
            await CollectSafelyAsync("six-scenarios", () => CollectSixScenariosAsync(now, cancellationToken), cancellationToken);
            var count = 0;
            var dispatchBudget = System.Diagnostics.Stopwatch.StartNew();
            foreach (var candidate in _candidates.OrderBy(x => x.Priority).ThenBy(x => x.Key, StringComparer.Ordinal))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (count >= 20 || dispatchBudget.Elapsed > TimeSpan.FromMinutes(2)) break;
                try
                {
                    if (await DispatchAsync(candidate, cancellationToken)) count++;
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
                catch (Exception exception) { _logger.LogError(exception, "Message automation {Label} failed for {Key}.", candidate.Label, candidate.Key); }
            }
            return count;
        }

        private async Task CollectSafelyAsync(string section, Func<Task> collect, CancellationToken ct)
        {
            try { await collect(); }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception ex) { _logger.LogError(ex, "Message automation collection failed in {Section}.", section); }
        }

        private void Add(string label, long userId, string key, string path, bool marketing = false,
            int priority = 20, Func<Task<bool>> valid = null, params string[] tokens)
        {
            if (userId > 0) _candidates.Add(new(label, userId, key, path, marketing, priority, tokens, valid));
        }

        private async Task EscalateAsync(string key, string kind, string reference, string reason, CancellationToken ct)
        {
            _admins ??= await _context.Users.AsNoTracking().Where(u => !u.Deleted && !u.Locked && u.RoleId == (long)Application.Common.Enumerable.RoleEnum.Admin)
                .Select(u => u.Id).ToListAsync(ct);
            foreach (var admin in _admins)
                Add("PushAutomationAdminEscalation", admin, key, "/", priority: 0, tokens: new[] { kind, reference, reason });
        }

        private async Task<bool> DispatchAsync(Candidate c, CancellationToken ct)
        {
            if (c.Marketing && !MarketingQuietHours.IsPushAllowed(MarketingQuietHours.TehranNow())) return false;
            if (!await _context.Users.AsNoTracking().AnyAsync(u => u.Id == c.UserId && !u.Deleted && !u.Locked, ct)) return false;
            var pattern = await _context.PushPatterns.AsNoTracking()
                .Where(p => p.PushType.Label == c.Label && p.IsActive)
                .Select(p => new { p.Id }).SingleOrDefaultAsync(ct);
            if (pattern == null) return false;
            if (await _context.PushSettings.AsNoTracking().AnyAsync(s => s.PushPatternId == pattern.Id && !s.IsEnabled, ct)) return false;
            var target = MessageAutomationRules.EventPath(c.Path, c.Key);
            var eventSuffix = "notification_event=" + Uri.EscapeDataString(c.Key);
            if (await _context.PushNotifications.AsNoTracking().AnyAsync(n => n.UserId == c.UserId && n.PushPatternId == pattern.Id && n.Token5.EndsWith(eventSuffix), ct)) return false;
            if (c.Marketing)
            {
                if (!await MarketingPushPolicy.CanSendAsync(_context, c.UserId)) return false;
            }
            if (c.StillValid != null && !await c.StillValid()) return false;
            string Token(int index) => c.Tokens.Length > index ? c.Tokens[index] : null;
            await _push.SendPushAsync(c.Label, c.UserId, Token(0), Token(1), Token(2), Token(3), target);
            return true;
        }
    }
}
