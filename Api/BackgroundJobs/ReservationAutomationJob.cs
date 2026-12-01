using Application.Services.ReservationAutomationSrv;
using Hangfire;
using System.Threading;
using System.Threading.Tasks;

namespace Api.BackgroundJobs
{
    public sealed class ReservationAutomationJob
    {
        private readonly ReservationAutomationService _service;
        public ReservationAutomationJob(ReservationAutomationService service) => _service = service;
        [DisableConcurrentExecution(300)]
        [AutomaticRetry(Attempts = 0)]
        public Task<int> RunAsync(CancellationToken ct) => _service.RunAsync(ct);
    }
}
