using Application.Services.MarketingSrv;
using Hangfire;
using System.Threading;
using System.Threading.Tasks;

namespace Api.BackgroundJobs
{
    public class MessageAutomationJob
    {
        private readonly IMessageAutomationService _service;
        public MessageAutomationJob(IMessageAutomationService service) => _service = service;

        [DisableConcurrentExecution(300)]
        [AutomaticRetry(Attempts = 0)]
        public Task<int> RunAsync(CancellationToken cancellationToken) => _service.RunAsync(cancellationToken);
    }
}
