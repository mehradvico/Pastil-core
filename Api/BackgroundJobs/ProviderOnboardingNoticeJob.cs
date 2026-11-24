using Application.Services.Setting.NoticeSrv;
using Hangfire;
using System.Threading;
using System.Threading.Tasks;

namespace Api.BackgroundJobs
{
    public class ProviderOnboardingNoticeJob
    {
        private readonly ProviderOnboardingAdminNotice _notices;
        public ProviderOnboardingNoticeJob(ProviderOnboardingAdminNotice notices) => _notices = notices;

        [DisableConcurrentExecution(120)]
        [AutomaticRetry(Attempts = 0)]
        public Task RunAsync() => _notices.RunAsync(CancellationToken.None);
    }
}
