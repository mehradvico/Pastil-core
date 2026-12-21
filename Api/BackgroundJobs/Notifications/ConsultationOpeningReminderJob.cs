using Application.Services.ConsultationSrvs.ConsultationNotificationSrv;
using Hangfire;

namespace Api.BackgroundJobs;

public sealed class ConsultationOpeningReminderJob(ConsultationOpeningReminderService reminders)
{
    [DisableConcurrentExecution(120)]
    [AutomaticRetry(Attempts = 0)]
    public Task RunAsync(CancellationToken cancellationToken) => reminders.QueueDueAsync(cancellationToken);
}
