using Application.Services.FinanceSrvs.HesabfaSrv;
using System.Text.Json;

namespace Api.Services.Hesabfa;

public sealed partial class HesabfaSyncService
{
    public async Task<HesabfaHistoryPreviewDto> PreviewHistoryAsync(CancellationToken ct)
    {
        _options.Validate();
        var today = TehranToday();
        var end = today.AddDays(1);
        var years = (await _client.ReadFiscalYearsAsync(ct)).OrderBy(x => x.StartDate).ToList();
        if (years.Any(x => x.YearId <= 0 || x.StartDate < new DateTime(1753, 1, 1) || x.EndDate < x.StartDate)
            || years.Select(x => x.YearId).Distinct().Count() != years.Count)
            throw new HesabfaException("فهرست سال‌های مالی حسابفا معتبر نیست؛ انتقال سوابق انجام نمی‌شود.");
        for (var index = 1; index < years.Count; index++)
            if (years[index].StartDate <= years[index - 1].EndDate)
                throw new HesabfaException("سال‌های مالی حسابفا هم‌پوشانی دارند؛ سال متناظر سوابق مشخص نیست.");

        var preview = new HesabfaHistoryPreviewDto { IncludeOpeningBalances = _options.IncludeOpeningBalances };
        var cursor = new DateTime(1753, 1, 1);
        foreach (var year in years.Where(x => x.StartDate <= today))
        {
            await CheckGapAsync(cursor, year.StartDate);
            var to = year.EndDate < today ? year.EndDate : today;
            var hasActivity = await _reader.HasActivityAsync(year.StartDate, to.AddDays(1), ct);
            if (hasActivity || (_options.IncludeOpeningBalances && year.YearId == _options.YearId))
            {
                if (year.Closed)
                    throw new HesabfaException($"سال مالی {year.YearId} ({year.Name}) دارای سوابق پاستیل و بسته است؛ ابتدا وضعیت این سال در حسابفا تعیین شود.");
                // Validate currency and account mappings for every target before any write.
                var connection = await _client.ForYear(year.YearId).ReadConnectionAsync(ct);
                if (connection.Closed || connection.StartDate != year.StartDate || connection.EndDate != year.EndDate)
                    throw new HesabfaException("سال مالی حین بررسی تغییر کرده است؛ پیش‌نمایش سوابق دوباره دریافت شود.");
                preview.Years.Add(new HesabfaHistoryYearDto
                {
                    Connection = connection, FromDate = year.StartDate, ToDate = to
                });
            }
            cursor = to.AddDays(1);
        }
        await CheckGapAsync(cursor, end);
        return preview;

        async Task CheckGapAsync(DateTime from, DateTime to)
        {
            if (await _reader.HasActivityAsync(from, to, ct))
                throw new HesabfaException($"برای سوابق بازهٔ {Format(from)} تا {Format(to.AddDays(-1))} سال مالی متناظر در حسابفا وجود ندارد؛ ابتدا سال مالی این بازه ایجاد شود.");
        }
    }

    public string QueueHistorySync(HesabfaHistoryPreviewDto preview)
    {
        _options.Validate();
        if (preview.TotalDays == 0) throw new HesabfaException("سابقهٔ قابل انتقالی برای سال‌های مالی حسابفا پیدا نشد.");
        var runId = Guid.NewGuid().ToString("N");
        using var connection = _storage.GetConnection();
        var value = JsonSerializer.Serialize(new HesabfaHistoryProgressDto
        {
            RunId = runId, Status = "queued", QueuedAtUtc = DateTime.UtcNow,
            TotalYears = preview.Years.Count, TotalDays = preview.TotalDays
        });
        Set(connection, "historySync", value);
        Set(connection, "historyRun:" + runId, value);
        return runId;
    }

    public void LinkHistoryJob(string runId, string jobId)
    {
        using var connection = _storage.GetConnection();
        Set(connection, "historyJob:" + runId, jobId);
    }

    public HesabfaHistoryProgressDto? HistoryRunStatus(string runId)
    {
        if (!Guid.TryParseExact(runId, "N", out _)) throw new HesabfaException("شناسهٔ اجرای انتقال معتبر نیست.");
        using var connection = _storage.GetConnection();
        var state = connection.GetAllEntriesFromHash(StateKey);
        var progress = ReadHistoryProgress(state?.GetValueOrDefault("historyRun:" + runId));
        if (progress != null) progress.JobId = state?.GetValueOrDefault("historyJob:" + runId);
        return progress;
    }

    public async Task SyncHistoryAsync(string runId, CancellationToken ct)
    {
        if (!Guid.TryParseExact(runId, "N", out _)) throw new HesabfaException("شناسهٔ اجرای انتقال معتبر نیست.");
        using var connection = _storage.GetConnection();
        var state = connection.GetAllEntriesFromHash(StateKey);
        var progress = ReadHistoryProgress(state?.GetValueOrDefault("historyRun:" + runId))
            ?? throw new HesabfaException("اجرای انتقال سوابق پیدا نشد.");
        progress.Status = "running";
        progress.StartedAtUtc = DateTime.UtcNow;
        progress.FinishedAtUtc = null;
        progress.LastError = null;
        progress.CompletedDays = 0;
        progress.CompletedYears = 0;
        Persist();
        try
        {
            using var gate = connection.AcquireDistributedLock("hesabfa-lock:" + AccountId, TimeSpan.FromSeconds(10));
            // Revalidate the complete coverage in the worker, including changes since queueing.
            var preview = await PreviewHistoryAsync(ct);
            progress.TotalYears = preview.Years.Count;
            progress.TotalDays = preview.TotalDays;
            Persist();
            foreach (var year in preview.Years)
            {
                var yearId = year.Connection.YearId;
                var service = new HesabfaSyncService(_options.ForYear(yearId), _client.ForYear(yearId),
                    _reader, _db, _storage, _logger, _profiles, _catalog);
                var remote = await service.OpenConnectionAsync(ct);
                if (remote.StartDate != year.Connection.StartDate || remote.EndDate != year.Connection.EndDate
                    || remote.Currency != year.Connection.Currency)
                    throw new HesabfaException("سال مالی یا واحد پول مقصد حین انتقال تغییر کرد؛ انتقال متوقف شد.");
                progress.CurrentYearId = yearId;
                progress.CurrentDate = remote.StartDate;
                Persist();
                if (_options.IncludeOpeningBalances
                    && !await service.ReconcileWithStatusAsync(remote.StartDate, remote, connection, ct, opening: true))
                    throw new HesabfaException($"افتتاحیهٔ سال مالی {yearId} همگام نشد؛ وضعیت همین سال بررسی شود.");
                for (var day = year.FromDate; day <= year.ToDate; day = day.AddDays(1))
                {
                    ct.ThrowIfCancellationRequested();
                    progress.CurrentDate = day;
                    Persist();
                    if (!await service.ReconcileWithStatusAsync(day, remote, connection, ct))
                    {
                        var yearState = connection.GetAllEntriesFromHash(service.StateKey);
                        throw new HesabfaException($"انتقال سال مالی {yearId} در تاریخ {Format(day)} متوقف شد: "
                            + yearState?.GetValueOrDefault("error:" + Format(day)));
                    }
                    progress.CompletedDays++;
                    Persist();
                }
                progress.CompletedYears++;
                Persist();
            }
            progress.Status = "completed";
            progress.FinishedAtUtc = DateTime.UtcNow;
            Persist();
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            progress.Status = "cancelled";
            progress.FinishedAtUtc = DateTime.UtcNow;
            Persist();
            throw;
        }
        catch (Exception error)
        {
            progress.Status = "failed";
            progress.LastError = SafeMessage(error);
            progress.FinishedAtUtc = DateTime.UtcNow;
            Persist();
            throw new HesabfaException(progress.LastError);
        }

        void Persist()
        {
            var value = JsonSerializer.Serialize(progress);
            Set(connection, "historySync", value);
            Set(connection, "historyRun:" + runId, value);
        }
    }

    private static HesabfaHistoryProgressDto? ReadHistoryProgress(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        try { return JsonSerializer.Deserialize<HesabfaHistoryProgressDto>(value); }
        catch (JsonException) { return null; }
    }
}
