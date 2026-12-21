using Application.Services.Setting.NoticeSrv;
using Application.Services.Setting.NoticeSrv.Iface;
using Microsoft.EntityFrameworkCore;
using Application.Common.Interface;

namespace Api.BackgroundJobs;

public sealed class TelegramNoticeWorker(
    IServiceScopeFactory scopes,
    ITelegramNoticeService telegram,
    ILogger<TelegramNoticeWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (telegram.IsConfigured && await DeliverNextAsync(stoppingToken))
                    continue;
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                logger.LogWarning("Processing queued Telegram notices failed ({ExceptionType}).", ex.GetType().Name);
            }
            await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
        }
    }

    private async Task<bool> DeliverNextAsync(CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IDataBaseContext>();
        var now = DateTime.UtcNow;
        var notice = await db.Notices.Where(n => n.TelegramNextAttemptUtc <= now)
            .OrderBy(n => n.TelegramNextAttemptUtc).ThenBy(n => n.Id)
            .Select(n => new { n.Id, n.Title, n.Message, n.NavigationUrl, n.NoticeType.Label, n.NoticeType.Importance, n.ReferenceId, n.TelegramNextAttemptUtc })
            .FirstOrDefaultAsync(ct);
        if (notice == null)
            return false;

        var row = db.Notices.Where(n => n.Id == notice.Id);
        var leaseUntil = now.AddMinutes(2);
        var claimed = await row.Where(n => n.TelegramNextAttemptUtc == notice.TelegramNextAttemptUtc)
            .ExecuteUpdateAsync(set => set.SetProperty(n => n.TelegramNextAttemptUtc, (DateTime?)leaseUntil), ct);
        if (claimed == 0)
            return true;

        using var attempt = CancellationTokenSource.CreateLinkedTokenSource(ct);
        attempt.CancelAfter(TimeSpan.FromMinutes(1));
        var retry = notice.Label == NoticeTypeLabels.UserMilestoneReached && notice.ReferenceId is long milestone
            ? await telegram.SendFeedMilestoneAsync(milestone, $"{notice.Title}\n\n{notice.Message}",
                new[] { new TelegramTextEntity("bold", 0, notice.Title.Length) }, attempt.Token)
            : await telegram.SendNoticeAsync(notice.Id, notice.Title, notice.Message, notice.NavigationUrl,
                notice.Label, notice.Importance, attempt.Token);
        DateTime? nextAttempt = retry.HasValue ? DateTime.UtcNow.Add(retry.Value) : null;
        await row.Where(n => n.TelegramNextAttemptUtc == leaseUntil)
            .ExecuteUpdateAsync(set => set.SetProperty(n => n.TelegramNextAttemptUtc, nextAttempt), CancellationToken.None);
        return true;
    }
}
