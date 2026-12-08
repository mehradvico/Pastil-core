using Application.Services.Setting.SmsSrv;
using Hangfire;
using System.Threading.Tasks;

namespace Api.BackgroundJobs
{
    public class AdminRegistrationSmsJob
    {
        private readonly IAdminRegistrationSmsDispatcher _dispatcher;
        public AdminRegistrationSmsJob(IAdminRegistrationSmsDispatcher dispatcher) => _dispatcher = dispatcher;

        [DisableConcurrentExecution(120)]
        [AutomaticRetry(Attempts = 0)]
        public Task RunAsync() => _dispatcher.SendAdminRegistrationGroupAsync(100);
    }
}
