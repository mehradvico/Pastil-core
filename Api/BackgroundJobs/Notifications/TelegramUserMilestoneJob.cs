using Application.Common.Helpers;
using Application.Services.Setting.NoticeSrv;
using Application.Services.Setting.NoticeSrv.Dto;
using Application.Services.Setting.NoticeSrv.Iface;
using Hangfire;
using Hangfire.Server;
using Microsoft.EntityFrameworkCore;
using Application.Common.Interface;
using System.Globalization;

namespace Api.BackgroundJobs;

public sealed class TelegramUserMilestoneJob(IDataBaseContext db, INoticeEventService notices)
{
    private const long MilestoneStep = 100;
    private const string StateKey = "pastil-telegram-feed:user-milestones";
    private const string LastMilestoneField = "last-milestone";
    private const string RetryAfterField = "retry-after-utc";

    [DisableConcurrentExecution(120)]
    [AutomaticRetry(Attempts = 0)]
    public async Task RunAsync(PerformContext context, CancellationToken ct)
    {
        var state = context.Connection.GetAllEntriesFromHash(StateKey);
        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var nextAttemptAt = state != null && state.TryGetValue(RetryAfterField, out var retryAfter)
            ? long.Parse(retryAfter, CultureInfo.InvariantCulture)
            : 0;
        if (nextAttemptAt > now)
            return;

        var lastMilestone = state?.GetValueOrDefault(LastMilestoneField);
        var previous = lastMilestone == null ? 0 : long.Parse(lastMilestone, CultureInfo.InvariantCulture);
        if (nextAttemptAt == 0 || lastMilestone == null)
        {
            var total = await db.Users.LongCountAsync(user => !user.Deleted, ct);
            // Start at the current count without replaying earlier milestones when no checkpoint exists.
            if (lastMilestone == null)
                previous = Math.Max(0, total - 1) / MilestoneStep * MilestoneStep;
            if (total < previous + MilestoneStep)
            {
                if (lastMilestone == null)
                    Save(previous, retryAt: 0);
                return;
            }

            // A reached milestone stays pending if the process restarts or the user count drops.
            Save(previous, now);
        }

        var next = previous + MilestoneStep;
        var milestoneKey = next.ToString(CultureInfo.InvariantCulture);
        var count = SearchNormalizeHelper.ToPersianDigits(next.ToString("N0", CultureInfo.InvariantCulture));
        var result = await notices.CreateAsync(new NoticeCreateDto
        {
            Label = NoticeTypeLabels.UserMilestoneReached,
            ReferenceId = next,
            DeduplicationKey = $"{NoticeTypeLabels.UserMilestoneReached}:{milestoneKey}",
            Metadata = new Dictionary<string, string> { ["userCount"] = count }
        });
        if (!result.IsSuccess || result.Data == null)
            throw new InvalidOperationException($"Could not create the {next}-user milestone notice.");

        Save(next, retryAt: 0);

        void Save(long milestone, long retryAt) => context.Connection.SetRangeInHash(StateKey,
            new Dictionary<string, string>
            {
                [LastMilestoneField] = milestone.ToString(CultureInfo.InvariantCulture),
                [RetryAfterField] = retryAt.ToString(CultureInfo.InvariantCulture)
            });
    }
}
