using Application.Common.Helpers;
using Application.Services.Setting.NoticeSrv.Iface;
using Hangfire;
using Hangfire.Server;
using Microsoft.EntityFrameworkCore;
using Persistence.Interface;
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
        if (state != null && state.TryGetValue(RetryAfterField, out var retryAfter)
            && long.Parse(retryAfter, CultureInfo.InvariantCulture) > DateTimeOffset.UtcNow.ToUnixTimeSeconds())
            return;

        var previous = state != null && state.TryGetValue(LastMilestoneField, out var lastMilestone)
            ? long.Parse(lastMilestone, CultureInfo.InvariantCulture)
            : FirstMilestone - MilestoneStep;
        var next = previous + MilestoneStep;
        var total = await db.Users.LongCountAsync(user => !user.Deleted, ct);
        if (total < next)
            return;

        var count = SearchNormalizeHelper.ToPersianDigits(next.ToString("N0", CultureInfo.InvariantCulture));
        var title = $"🎉🐾 تیم پاستیل، رسیدیم به {count} کاربر! 🥹🩷";
        var text = $"{title}\n\nدم تک‌تکتون گرم که پاستیل رو با هم تا اینجا رسوندیم. 🍬✨\n\nحالا یه لحظه کار رو بذارید کنار و به خودتون یه پنجه‌بالا بدید! 🐶🐱🙌";
        var entities = new[] { new TelegramTextEntity("bold", 0, title.Length) };

        // Record the attempt before calling Telegram. Only a definite rejection can reopen it.
        Save(next, retryAt: 0);
        var retry = await telegram.SendFeedMilestoneAsync(next, text, entities, ct);
        if (retry.HasValue)
            Save(previous, DateTimeOffset.UtcNow.Add(retry.Value).ToUnixTimeSeconds());

        void Save(long milestone, long retryAt) => context.Connection.SetRangeInHash(StateKey,
            new Dictionary<string, string>
            {
                [LastMilestoneField] = milestone.ToString(CultureInfo.InvariantCulture),
                [RetryAfterField] = retryAt.ToString(CultureInfo.InvariantCulture)
            });
    }
}
