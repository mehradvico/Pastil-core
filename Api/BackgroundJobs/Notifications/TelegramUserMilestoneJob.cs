using Application.Common.Helpers;
using Application.Services.Setting.NoticeSrv.Iface;
using Hangfire;
using Hangfire.Server;
using Microsoft.EntityFrameworkCore;
using Application.Common.Interface;
using System.Globalization;

namespace Api.BackgroundJobs;

public sealed class TelegramUserMilestoneJob(IDataBaseContext db, ITelegramNoticeService telegram)
{
    private const long FirstMilestone = 700;
    private const long MilestoneStep = 100;
    private const string StateKey = "pastil-telegram-feed:user-milestones";
    private const string LastMilestoneField = "last-milestone";
    private const string RetryAfterField = "retry-after-utc";

    [DisableConcurrentExecution(120)]
    [AutomaticRetry(Attempts = 0)]
    public async Task RunAsync(PerformContext context, CancellationToken ct)
    {
        if (!telegram.IsConfigured)
            return;

        var state = context.Connection.GetAllEntriesFromHash(StateKey);
        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var nextAttemptAt = state != null && state.TryGetValue(RetryAfterField, out var retryAfter)
            ? long.Parse(retryAfter, CultureInfo.InvariantCulture)
            : 0;
        if (nextAttemptAt > now)
            return;

        var previous = state != null && state.TryGetValue(LastMilestoneField, out var lastMilestone)
            ? long.Parse(lastMilestone, CultureInfo.InvariantCulture)
            : FirstMilestone - MilestoneStep;
        var next = previous + MilestoneStep;
        if (nextAttemptAt == 0)
        {
            var total = await db.Users.LongCountAsync(user => !user.Deleted, ct);
            if (total < next)
                return;

            // A reached milestone stays pending if the process restarts or the user count drops.
            Save(previous, now);
        }

        var count = SearchNormalizeHelper.ToPersianDigits(next.ToString("N0", CultureInfo.InvariantCulture));
        var title = $"🎉🐾 تیم پاستیل، رسیدیم به {count} کاربر! 🥹🩷";
        var text = $"{title}\n\nدم تک‌تکتون گرم که پاستیل رو با هم تا اینجا رسوندیم. 🍬✨\n\nحالا یه لحظه کار رو بذارید کنار و به خودتون یه پنجه‌بالا بدید! 🐶🐱🙌";
        var entities = new[] { new TelegramTextEntity("bold", 0, title.Length) };

        var retry = await telegram.SendFeedMilestoneAsync(next, text, entities, ct);
        if (retry is { } delay)
            Save(previous, DateTimeOffset.UtcNow.Add(delay).ToUnixTimeSeconds());
        else
            Save(next, retryAt: 0);

        void Save(long milestone, long retryAt) => context.Connection.SetRangeInHash(StateKey,
            new Dictionary<string, string>
            {
                [LastMilestoneField] = milestone.ToString(CultureInfo.InvariantCulture),
                [RetryAfterField] = retryAt.ToString(CultureInfo.InvariantCulture)
            });
    }
}
