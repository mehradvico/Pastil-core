using Api.Services.Hesabfa;
using Hangfire;

namespace Api.BackgroundJobs;

public sealed class HesabfaSyncJob
{
    private readonly HesabfaSyncService _service;
    public HesabfaSyncJob(HesabfaSyncService service) => _service = service;

    [DisableConcurrentExecution(600)]
    [AutomaticRetry(Attempts = 0)]
    public Task RunAsync(CancellationToken ct) => _service.TickAsync(ct);

    [DisableConcurrentExecution(600)]
    [AutomaticRetry(Attempts = 0)]
    public Task RunRangeAsync(DateTime from, DateTime to, CancellationToken ct) => _service.RunRangeAsync(from, to, ct);

    [DisableConcurrentExecution(600)]
    [AutomaticRetry(Attempts = 0)]
    public Task RunHistoryAsync(string runId, CancellationToken ct) => _service.SyncHistoryAsync(runId, ct);

    [DisableConcurrentExecution(600)]
    [AutomaticRetry(Attempts = 0)]
    public Task RunProvidersAsync(string runId, CancellationToken ct) => _service.SyncProvidersAsync(runId, ct);

    [DisableConcurrentExecution(600)]
    [AutomaticRetry(Attempts = 0)]
    public Task RunCatalogAsync(string runId, CancellationToken ct) => _service.SyncCatalogAsync(runId, ct);
}
