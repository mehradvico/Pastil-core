using Application.Services.CommonSrv.SearchSrv.Iface;

namespace Api.BackgroundJobs;

// Use the same singleton and refresh gates as incoming searches.
internal sealed class SearchCatalogWarmup(ISearchVocabularyService vocabulary) : BackgroundService
{
    protected override Task ExecuteAsync(CancellationToken stoppingToken)
    {
        stoppingToken.ThrowIfCancellationRequested();
        _ = vocabulary.Catalog;
        stoppingToken.ThrowIfCancellationRequested();
        _ = vocabulary.Global;
        return Task.CompletedTask;
    }
}
