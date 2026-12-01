using Application.Services.FinanceSrvs.HesabfaSrv;
using Hangfire;
using Hangfire.Storage;
using Microsoft.EntityFrameworkCore;
using Persistence.Interface;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Api.Services.Hesabfa;

/// <summary>Reconciles journals independently of payment callbacks. State and locks use existing Hangfire SQL storage.</summary>
public sealed partial class HesabfaSyncService
{
    private readonly HesabfaOptions _options;
    private readonly HesabfaClient _client;
    private readonly HesabfaLedgerReader _reader;
    private readonly IDataBaseContext _db;
    private readonly HesabfaProviderProfileReader _profiles;
    private readonly HesabfaCatalogReader _catalog;
    private readonly JobStorage _storage;
    private readonly ILogger<HesabfaSyncService> _logger;
    private readonly Dictionary<string, string> _codes = new(StringComparer.Ordinal);
    private string AccountId => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(_options.ApiKey ?? "")))[..16];
    private string Identity => $"{_options.Instance}:{AccountId}:y{_options.YearId}";
    private string StateKey => "hesabfa:" + Identity;

    public HesabfaSyncService(HesabfaOptions options, HesabfaClient client, HesabfaLedgerReader reader,
        IDataBaseContext db, JobStorage storage, ILogger<HesabfaSyncService> logger, HesabfaProviderProfileReader profiles, HesabfaCatalogReader catalog)
    {
        _options = options; _client = client; _reader = reader; _db = db; _storage = storage; _logger = logger;
        _profiles = profiles;
        _catalog = catalog;
    }

    public object Status()
    {
        using var connection = _storage.GetConnection();
        var state = connection.GetAllEntriesFromHash(StateKey) ?? new Dictionary<string, string>();
        var providerProgress = ReadProviderProgress(state.GetValueOrDefault("providerSync"));
        if (providerProgress != null && !string.IsNullOrWhiteSpace(providerProgress.RunId))
            providerProgress.JobId = state.GetValueOrDefault("providerJob:" + providerProgress.RunId);
        var catalogProgress = ReadCatalogProgress(state.GetValueOrDefault("catalogSync"));
        if (catalogProgress != null && !string.IsNullOrWhiteSpace(catalogProgress.RunId))
            catalogProgress.JobId = state.GetValueOrDefault("catalogJob:" + catalogProgress.RunId);
        var historyProgress = ReadHistoryProgress(state.GetValueOrDefault("historySync"));
        if (historyProgress != null && !string.IsNullOrWhiteSpace(historyProgress.RunId))
            historyProgress.JobId = state.GetValueOrDefault("historyJob:" + historyProgress.RunId);
        var native = connection.GetAllEntriesFromHash(NativeStateKey) ?? new Dictionary<string, string>();
        // Only operational fields; never return mapping hashes, keys or tokens.
        return new
        {
            _options.Enabled, _options.AutoSync, _options.IncludeOpeningBalances, _options.YearId, _options.Instance,
            SourceCurrency = "IRT", LastSuccessAtUtc = Value("lastSuccessAtUtc"),
            LastDate = Value("lastDate"), LastError = Value("lastError"), LastErrorDate = Value("lastErrorDate"),
            NextHistoryDate = Value("nextHistoryDate"), LastJobAtUtc = Value("lastJobAtUtc"),
            ProviderSync = providerProgress,
            CatalogSync = catalogProgress,
            HistorySync = historyProgress,
            NativeIncome = new { Requested = _options.NativeIncomeAutoSync, _options.NativeIncomeStartDate,
                AccountsConfigured = !string.IsNullOrWhiteSpace(_options.NativeGrossIncomeAccount)
                    && !string.IsNullOrWhiteSpace(_options.NativeIncomeClearingAccount) && !string.IsNullOrWhiteSpace(_options.NativeCustomerAdvanceAccount),
                LastSuccessAtUtc = native.GetValueOrDefault("lastSuccessAtUtc"), LastError = native.GetValueOrDefault("lastError"),
                Backlog = native.GetValueOrDefault("backlog"), ActiveCount = native.GetValueOrDefault("activeCount") },
            PendingErrors = state.Where(x => x.Key.StartsWith("error:", StringComparison.Ordinal) && !string.IsNullOrEmpty(x.Value))
                .Select(x => new { Date = x.Key[6..], Message = x.Value }).OrderBy(x => x.Date).ToList()
        };
        string? Value(string key) => state.GetValueOrDefault(key);
    }

    public async Task TickAsync(CancellationToken ct)
    {
        if (!_options.Enabled || (!_options.AutoSync && !_options.NativeIncomeAutoSync)) return;
        using var connection = _storage.GetConnection();
        using var gate = connection.AcquireDistributedLock("hesabfa-lock:" + AccountId, TimeSpan.FromSeconds(10));
        try
        {
            var remote = await _client.ReadConnectionAsync(ct, nativeIncome: _options.NativeIncomeAutoSync);
            if (remote.Closed) throw new HesabfaException("سال مالی مقصد بسته است.");
            var today = TehranToday();
            if (today < remote.StartDate || today > remote.EndDate)
                throw new HesabfaException("تاریخ امروز خارج از سال مالی مقصد است؛ YearId سال جدید باید صریحاً تنظیم شود.");
            if (_options.NativeIncomeAutoSync && !await ReconcileNativeIncomeAsync(remote, connection, ct))
            {
                Set(connection, "lastJobAtUtc", DateTime.UtcNow.ToString("O"));
                return;
            }
            var state = connection.GetAllEntriesFromHash(StateKey);
            var history = state != null && DateTime.TryParseExact(state.GetValueOrDefault("nextHistoryDate"), "yyyy-MM-dd",
                CultureInfo.InvariantCulture, DateTimeStyles.None, out var cursor) ? cursor.Date : remote.StartDate;
            if (history < remote.StartDate || history > today) history = remote.StartDate;
            if (_options.IncludeOpeningBalances && (history == remote.StartDate
                || state?.ContainsKey("fingerprint:opening") != true))
                if (!await ReconcileWithStatusAsync(remote.StartDate, remote, connection, ct, opening: true))
                    throw new HesabfaException("افتتاحیه همگام نشد؛ ارسال روزهای بعد تا رفع خطای افتتاحیه انجام نمی‌شود.");
            // Today's receipts are prompt; a complete fiscal-year sweep also catches old edits/refunds.
            var days = new[] { today, today.AddDays(-1), history }.Where(x => x >= remote.StartDate).Distinct().ToList();
            foreach (var day in days)
                await ReconcileWithStatusAsync(day, remote, connection, ct);
            var next = history.AddDays(1);
            Set(connection, "nextHistoryDate", Format(next > today ? remote.StartDate : next));
            Set(connection, "lastJobAtUtc", DateTime.UtcNow.ToString("O"));
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            Set(connection, "lastError", SafeMessage(ex));
            if (_options.NativeIncomeAutoSync) NativeSet(connection, "lastError", SafeMessage(ex));
            Set(connection, "lastJobAtUtc", DateTime.UtcNow.ToString("O"));
            _logger.LogWarning("Hesabfa synchronization could not start; see the protected integration status.");
            throw new HesabfaException(SafeMessage(ex));
        }
    }

    public async Task RunRangeAsync(DateTime from, DateTime to, CancellationToken ct)
    {
        ValidateRange(from, to);
        using var connection = _storage.GetConnection();
        using var gate = connection.AcquireDistributedLock("hesabfa-lock:" + AccountId, TimeSpan.FromSeconds(10));
        var remote = await OpenConnectionAsync(ct);
        if (from.Date < remote.StartDate || to.Date > remote.EndDate || to.Date > TehranToday())
            throw new HesabfaException("بازه باید داخل سال مالی باز حسابفا و حداکثر تا امروز باشد.");
        var failed = false;
        if (_options.IncludeOpeningBalances && !await ReconcileWithStatusAsync(remote.StartDate, remote, connection, ct, opening: true))
            throw new HesabfaException("افتتاحیه همگام نشد؛ ابتدا خطای افتتاحیه را رفع کنید.");
        for (var day = from.Date; day <= to.Date; day = day.AddDays(1))
            failed |= !await ReconcileWithStatusAsync(day, remote, connection, ct);
        Set(connection, "lastJobAtUtc", DateTime.UtcNow.ToString("O"));
        if (failed) throw new HesabfaException("یک یا چند روز ارسال نشد؛ جزئیات در وضعیت اتصال ثبت شده است.");
    }

    public static void ValidateRange(DateTime from, DateTime to)
    {
        if (from == default || to == default || to.Date < from.Date || (to.Date - from.Date).TotalDays > 30)
            throw new HesabfaException("بازهٔ همگام‌سازی باید معتبر و حداکثر ۳۱ روز باشد.");
    }

    private async Task<HesabfaConnectionDto> OpenConnectionAsync(CancellationToken ct)
    {
        var remote = await _client.ReadConnectionAsync(ct);
        if (remote.Closed) throw new HesabfaException("سال مالی مقصد در حسابفا بسته است؛ هیچ سندی ارسال نشد.");
        return remote;
    }

    private async Task<bool> ReconcileWithStatusAsync(DateTime day, HesabfaConnectionDto remote,
        IStorageConnection connection, CancellationToken ct, bool opening = false)
    {
        try
        {
            await ReconcileDayAsync(day, remote, connection, ct, opening);
            Set(connection, "error:" + (opening ? "opening" : Format(day)), "");
            Set(connection, "lastDate", Format(day));
            Set(connection, "lastSuccessAtUtc", DateTime.UtcNow.ToString("O"));
            return true;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            var message = SafeMessage(ex);
            Set(connection, "error:" + (opening ? "opening" : Format(day)), message);
            Set(connection, "lastError", message);
            Set(connection, "lastErrorDate", Format(day));
            _logger.LogWarning("Hesabfa journal for {Day} was deferred; see the protected integration status.", Format(day));
            return false;
        }
    }

    private async Task ReconcileDayAsync(DateTime day, HesabfaConnectionDto remote, IStorageConnection connection, CancellationToken ct, bool opening)
    {
        ConfigureNativeLedgerProjection(connection, remote);
        var preview = opening ? await _reader.ReadOpeningAsync(day, ct) : await _reader.ReadDayAsync(day, ct);
        var suffix = opening ? "opening" : Format(day);
        var rows = new List<Row>();
        foreach (var line in preview.Lines.OrderBy(x => x.Source, StringComparer.Ordinal).ThenBy(x => x.Account, StringComparer.Ordinal))
        {
            var contact = line.ContactKey == null ? "" : await ContactAsync(line.ContactKey, connection, ct);
            var item = line.Service == null ? "" : await ServiceAsync(line.Service, connection, ct);
            var signed = decimal.Round(line.SignedAmount * remote.AmountMultiplier, 2, MidpointRounding.AwayFromZero);
            if (signed == 0) continue;
            rows.Add(new Row(line.Account, line.Source, signed, signed, contact, item, remote.Currency));
        }
        await ReconcileProjectedRowsAsync(day, remote, connection, ct, opening, suffix, rows);
    }

    public async Task<HesabfaDayPreviewDto> PreviewAccountingAsync(DateTime date, HesabfaConnectionDto remote, CancellationToken ct, bool opening = false)
    {
        using var connection = _storage.GetConnection();
        ConfigureNativeLedgerProjection(connection, remote);
        return opening ? await _reader.ReadOpeningAsync(date, ct) : await _reader.ReadDayAsync(date, ct);
    }

    private void ConfigureNativeLedgerProjection(IStorageConnection connection, HesabfaConnectionDto remote)
    {
        var nativeState = connection.GetAllEntriesFromHash(NativeStateKey) ?? new Dictionary<string, string>();
        var ownsNative = nativeState.Keys.Any(key => key.StartsWith("source:", StringComparison.Ordinal));
        if ((_options.NativeIncomeAutoSync || ownsNative) && (nativeState.GetValueOrDefault("backlog") == bool.TrueString
            || !string.IsNullOrWhiteSpace(nativeState.GetValueOrDefault("lastError"))))
            throw new HesabfaException("تطبیق رسیدهای درآمد کامل نشده است؛ سند روزانه تا رفع خطا ارسال نمی‌شود.");
        _reader.SetNativeIncomeSources(nativeState.Where(p => p.Key.StartsWith("source:", StringComparison.Ordinal))
            .Select(p => NativeRead(p.Value)).Where(e => e.Committed).Select(e => e.Key));
        var nativeScope = _options.NativeIncomeAutoSync && _options.NativeIncomeStartDate.HasValue
            && _options.NativeIncomeStartDate.Value.Date >= remote.StartDate && _options.NativeIncomeStartDate.Value.Date <= remote.EndDate;
        _reader.SetNativeIncomeScope(nativeScope ? _options.NativeIncomeStartDate : null, nativeScope ? remote.EndDate : null);
    }

    private async Task ReconcileProjectedRowsAsync(DateTime day, HesabfaConnectionDto remote, IStorageConnection connection,
        CancellationToken ct, bool opening, string suffix, List<Row> rows)
    {
        var expectedHash = Fingerprint(rows, day, remote.Currency, reference: "");
        var documentIdentity = $"Pastil/{Identity}/{suffix}/";
        var numberKey = "document:" + suffix;
        var state = connection.GetAllEntriesFromHash(StateKey);
        var pendingJson = state?.GetValueOrDefault("pending:" + suffix);
        var pending = string.IsNullOrEmpty(pendingJson) ? null : JsonSerializer.Deserialize<PendingWrite>(pendingJson);
        JsonElement? existing = null;
        var observedHash = "missing";
        if (state != null && int.TryParse(state.GetValueOrDefault(numberKey), out var knownNumber))
        {
            // If a previously linked document disappears/gets renamed, do not create a replacement silently.
            existing = await _client.PostAsync("document/get", new { number = knownNumber }, ct);
        }
        else
        {
            var found = await _client.PostAsync("document/getDocuments", Query("Description", "?*", documentIdentity), ct);
            var matches = found.GetProperty("List").EnumerateArray().ToList();
            if (found.GetProperty("FilteredCount").GetInt32() > 1 || matches.Count > 1)
                throw new HesabfaException("بیش از یک سند با شناسهٔ پاستیل پیدا شد؛ برای جلوگیری از ثبت تکراری، ارسال متوقف شد.");
            if (matches.Count == 1)
            {
                var number = matches[0].GetProperty("Number").GetInt32();
                existing = await _client.PostAsync("document/get", new { number }, ct);
                Set(connection, numberKey, number.ToString(CultureInfo.InvariantCulture));
            }
        }

        if (existing.HasValue)
        {
            var doc = existing.Value;
            var description = Text(doc, "Description");
            if (!description.StartsWith(documentIdentity, StringComparison.Ordinal))
                throw new HesabfaException("شناسهٔ سند متصل‌شده در حسابفا تغییر کرده؛ بازنویسی انجام نشد.");
            var currentRows = doc.GetProperty("Transactions").EnumerateArray().Select(Row.FromRemote).ToList();
            var actualDate = DateTime.Parse(Text(doc, "Date"), CultureInfo.InvariantCulture).Date;
            var actualHash = Fingerprint(currentRows, actualDate, remote.Currency,
                doc.GetProperty("Status").GetInt32(), reference: "");
            var oldHash = Fingerprint(currentRows, actualDate, remote.Currency,
                doc.GetProperty("Status").GetInt32(), Text(doc, "Reference"));
            var version2 = description[documentIdentity.Length..].StartsWith("v2:", StringComparison.Ordinal);
            var header = JsonSerializer.Serialize(new { Project = Text(doc, "Project"), Reference = Text(doc, "Reference") });
            var headerGuard = state?.GetValueOrDefault("header:" + suffix);
            if (headerGuard != null && headerGuard != header)
                throw new HesabfaException("پروژه یا ارجاع سند در حسابفا تغییر دستی کرده است؛ بازنویسی انجام نشد.");
            observedHash = actualHash;
            var recoverablePending = pending != null && NativeDocumentMatches(doc, pending.Document)
                && (Text(doc, "Project") == "" || Text(doc, "Project") == _options.Instance);
            var contentVerified = version2 ? description[documentIdentity.Length..] == "v2:" + actualHash
                : description[documentIdentity.Length..] == oldHash && Text(doc, "Project") == _options.Instance || recoverablePending;
            if (!contentVerified || version2 && headerGuard == null && !recoverablePending)
                throw new HesabfaException("محتوای سند پاستیل در حسابفا تغییر دستی کرده؛ برای حفظ تغییرات، ارسال متوقف شد.");
            Set(connection, "header:" + suffix, header);
            if (version2 && actualHash == expectedHash)
            {
                Set(connection, "fingerprint:" + suffix, expectedHash);
                Set(connection, "pending:" + suffix, "");
                return;
            }
            if (rows.Count == 0)
            {
                // Preserve the document identity when its last source is cancelled. Old lines
                // plus their reversals balance to zero without deleting a remote financial record.
                rows = currentRows.Concat(currentRows.Select(x => x with { Signed = -x.Signed, CurrencySigned = -x.CurrencySigned })).ToList();
            }
        }
        else if (rows.Count == 0)
        {
            if (pending != null && pending.Observed == "missing")
            {
                await SavePendingAsync(pending, day, remote.Currency, connection, suffix, ct);
                throw new HesabfaException("درخواست قبلی بازیابی شد؛ خنثی‌سازی آن در نوبت بعدی انجام می‌شود.");
            }
            Set(connection, "fingerprint:" + suffix, expectedHash);
            return;
        }

        if (rows.Count < 2 || rows.Sum(x => x.Signed) != 0)
            throw new HesabfaException("سند مقصد تراز نیست یا کمتر از دو آرتیکل دارد؛ ارسال متوقف شد.");
        var payload = new Dictionary<string, object>
        {
            ["reference"] = int.Parse(day.ToString("yyyyMMdd", CultureInfo.InvariantCulture), CultureInfo.InvariantCulture),
            ["date"] = day.ToString("yyyy-MM-ddT00:00:00", CultureInfo.InvariantCulture),
            ["description"] = documentIdentity + "v2:" + expectedHash,
            ["project"] = _options.Instance,
            ["debit"] = rows.Where(x => x.Signed > 0).Sum(x => x.Signed),
            ["credit"] = -rows.Where(x => x.Signed < 0).Sum(x => x.Signed),
            ["status"] = 1,
            ["transactions"] = rows.Select(x => x.Payload(remote.Currency)).ToArray()
        };
        if (existing.HasValue) payload["number"] = existing.Value.GetProperty("Number").GetInt32();
        if (pending != null && pending.Observed == observedHash && pending.Fingerprint != expectedHash)
        {
            // Do not supersede an uncertain create with a second create when source data changed
            // during a timeout. Recover that exact mutation, then reconcile the new source next run.
            await SavePendingAsync(pending, day, remote.Currency, connection, suffix, ct);
            throw new HesabfaException("درخواست قبلی بازیابی شد؛ تغییر جدید منبع در نوبت بعدی همگام می‌شود.");
        }
        if (pending == null || pending.Fingerprint != expectedHash || pending.Observed != observedHash)
        {
            pending = new PendingWrite(expectedHash, observedHash, Guid.NewGuid(), JsonSerializer.SerializeToElement(payload));
            Set(connection, "pending:" + suffix, JsonSerializer.Serialize(pending));
        }
        await SavePendingAsync(pending, day, remote.Currency, connection, suffix, ct);
    }

    private sealed record PendingWrite(string Fingerprint, string Observed, Guid RequestId, JsonElement Document);

    private async Task SavePendingAsync(PendingWrite pending, DateTime day, string currency,
        IStorageConnection connection, string suffix, CancellationToken ct)
    {
        JsonElement saved;
        try { saved = await _client.PostAsync("document/save", new { document = pending.Document }, ct, pending.RequestId); }
        catch (HesabfaException ex) when (!ex.OutcomeUnknown)
        {
            // A definitive rejection did not mutate the remote document. Do not trap corrected
            // source/configuration behind an old invalid payload. Ambiguous writes keep their ID.
            Set(connection, "pending:" + suffix, "");
            throw;
        }
        // Save responses and server-normalized Project/Reference are not the financial source of truth.
        saved = await _client.PostAsync("document/get", new { number = saved.GetProperty("Number").GetInt32() }, ct);
        if (!NativeDocumentMatches(saved, pending.Document))
            throw new HesabfaException("سند ذخیره‌شده با پیش‌نمایش تطبیق ندارد؛ بررسی سند حسابفا لازم است.");
        Set(connection, "document:" + suffix, saved.GetProperty("Number").GetInt32().ToString(CultureInfo.InvariantCulture));
        Set(connection, "header:" + suffix, JsonSerializer.Serialize(new { Project = Text(saved, "Project"), Reference = Text(saved, "Reference") }));
        Set(connection, "fingerprint:" + suffix, pending.Fingerprint);
        // A recovered v1 create must retain its exact payload until the next reconciliation upgrades its description.
        if (Text(pending.Document, "description").StartsWith($"Pastil/{Identity}/{suffix}/v2:", StringComparison.Ordinal))
            Set(connection, "pending:" + suffix, "");
    }

    private async Task<string> ContactAsync(string key, IStorageConnection state, CancellationToken ct, Action<bool>? onMapped = null)
    {
        var tag = $"Pastil/{_options.Instance}/{key}";
        return await MapCodeAsync("contact", tag, state, ct, async () =>
        {
            var name = await ContactNameAsync(key, ct);
            if (key.StartsWith("provider:", StringComparison.Ordinal))
            {
                var id = long.Parse(key.Split(':')[1], CultureInfo.InvariantCulture);
                return new { contact = HesabfaProviderContactRules.Create(name, tag, await _profiles.ReadAsync(id, ct)) };
            }
            return (object)new { contact = new { name, contactType = 0, tag } };
        }, onMapped);
    }

    private Task<string> ServiceAsync(string service, IStorageConnection state, CancellationToken ct)
    {
        var tag = $"Pastil/{_options.Instance}/revenue/{service}";
        return MapCodeAsync("item", tag, state, ct, () => Task.FromResult<object>(new
        {
            item = new { name = ServiceName(service), itemType = 1, unit = "خدمت", tag, active = true,
                salesTaxable = false, purchaseTaxable = false }
        }));
    }

    private async Task<string> MapCodeAsync(string kind, string tag, IStorageConnection state, CancellationToken ct,
        Func<Task<object>> create, Action<bool>? onMapped = null)
    {
        var cacheKey = kind + ":" + tag;
        if (_codes.TryGetValue(cacheKey, out var cached)) { onMapped?.Invoke(false); return cached; }
        // Query remote tags every job session. A cached deleted remote party must not silently
        // become a new party, and no generated numeric code may overwrite a manually created one.
        var list = await _client.PostAsync(kind == "contact" ? "contact/getContacts" : "item/getItems", Query("Tag", "=", tag), ct);
        var matches = list.GetProperty("List").EnumerateArray().ToList();
        if (list.GetProperty("FilteredCount").GetInt32() > 1 || matches.Count > 1)
            throw new HesabfaException("نگاشت تکراری شخص یا خدمت در حسابفا پیدا شد؛ ارسال متوقف شد.");
        string code;
        var created = false;
        if (matches.Count == 1)
        {
            if (Text(matches[0], "Tag") != tag) throw new HesabfaException("پاسخ نگاشت حسابفا با شناسهٔ درخواست سازگار نیست.");
            code = Text(matches[0], "Code");
        }
        else
        {
            var existingMappings = state.GetAllEntriesFromHash(StateKey + ":mappings");
            if (existingMappings?.ContainsKey(cacheKey) == true)
                throw new HesabfaException("شخص یا خدمت متصل‌شده از حسابفا حذف شده یا برچسب آن تغییر کرده؛ نگاشت باید اصلاح شود.");
            // Same account/tag-based identifier as the production bootstrap, independent of fiscal year.
            var saved = await _client.PostAsync(kind + "/save", await create(), ct, StableId("Pastil/" + AccountId + "/" + cacheKey));
            if (Text(saved, "Tag") != tag) throw new HesabfaException("شناسهٔ شخص یا خدمت ذخیره‌شده با منبع پاستیل سازگار نیست.");
            code = Text(saved, "Code");
            created = true;
        }
        if (string.IsNullOrWhiteSpace(code)) throw new HesabfaException("کد معتبر شخص یا خدمت از حسابفا دریافت نشد.");
        state.SetRangeInHash(StateKey + ":mappings", new[] { new KeyValuePair<string, string>(cacheKey, code) });
        _codes[cacheKey] = code;
        onMapped?.Invoke(created);
        return code;
    }

    private async Task<string> ContactNameAsync(string key, CancellationToken ct)
    {
        var parts = key.Split(':');
        if (parts.Length != 2 || !long.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var id) || id <= 0)
            throw new HesabfaException("شناسهٔ طرف حساب معتبر نیست.");
        string? name = parts[0] switch
        {
            "user" => await _db.Users.AsNoTracking().Where(x => x.Id == id).Select(x => (x.FirstName ?? "") + " " + (x.LastName ?? "")).SingleOrDefaultAsync(ct),
            "provider" => await _db.Providers.AsNoTracking().Where(x => x.Id == id).Select(x => (x.User.FirstName ?? "") + " " + (x.User.LastName ?? "")).SingleOrDefaultAsync(ct),
            "store" => await _db.Stores.AsNoTracking().Where(x => x.Id == id).Select(x => x.Name).SingleOrDefaultAsync(ct),
            "clinic" => await _db.Clinics.AsNoTracking().Where(x => x.Id == id).Select(x => x.Name).SingleOrDefaultAsync(ct),
            "groomer" => await _db.Groomers.AsNoTracking().Where(x => x.Id == id).Select(x => x.Name).SingleOrDefaultAsync(ct),
            "coach" => await _db.Coaches.AsNoTracking().Where(x => x.Id == id).Select(x => x.Name).SingleOrDefaultAsync(ct),
            "pansion" => await _db.Pansions.AsNoTracking().Where(x => x.Id == id).Select(x => x.Name).SingleOrDefaultAsync(ct),
            "school" => await _db.Schools.AsNoTracking().Where(x => x.Id == id).Select(x => x.Name).SingleOrDefaultAsync(ct),
            "driver" => await _db.Drivers.AsNoTracking().Where(x => x.Id == id).Select(x => x.Name).SingleOrDefaultAsync(ct),
            _ => throw new HesabfaException("نوع طرف حساب پشتیبانی نمی‌شود.")
        };
        // Do not transmit mobile, email, national code or other unrelated profile data.
        var title = string.IsNullOrWhiteSpace(name) ? "طرف حساب پاستیل " + key : name.Trim();
        return title.Length > 150 ? title[..150] : title;
    }

    private static string ServiceName(string source) => "درآمد پاستیل - " + (source switch
    {
        "ProductOrder" => "فروشگاه", "ClinicReserve" => "کلینیک", "GroomerReserve" => "آرایشگاه",
        "CoachReserve" => "مربی", "PansionReserve" => "پانسیون", "SchoolReserve" => "مدرسه",
        "ConsultationPurchase" => "مشاوره", "Trip" => "پت‌رسان", "PastilAI" => "هوش مصنوعی",
        "Cargo" => "حمل بار", _ => source
    });

    private static object Query(string property, string op, string value) => new
    {
        queryInfo = new { take = 2, skip = 0, filters = new[] { new { property, @operator = op, value } } }
    };
    private void Set(IStorageConnection connection, string key, string value) =>
        connection.SetRangeInHash(StateKey, new[] { new KeyValuePair<string, string>(key, value) });
    private static string SafeMessage(Exception ex) => ex is HesabfaException ? ex.Message
        : "همگام‌سازی به علت خطای داخلی متوقف شد؛ لاگ زیرساخت و داده‌های روز بررسی شود.";
    private static string Format(DateTime day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    public static DateTime TehranToday() => TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow,
        TimeZoneInfo.FindSystemTimeZoneById(OperatingSystem.IsWindows() ? "Iran Standard Time" : "Asia/Tehran")).Date;
    private static Guid StableId(string value) => new(SHA256.HashData(Encoding.UTF8.GetBytes(value)).AsSpan(0, 16));
    private static string Text(JsonElement element, string property) => element.TryGetProperty(property, out var value)
        && value.ValueKind != JsonValueKind.Null ? value.ToString() : "";

    private sealed record Row(string Account, string Source, decimal Signed, decimal CurrencySigned, string Contact, string Product,
        string Currency, string Bank = "", string Cash = "", string PettyCash = "", string Info = "Pastil")
    {
        public object Payload(string currency) => new
        {
            accountPath = Account, description = Source, info = Info, amount = Math.Abs(Signed),
            currencyAmount = Math.Abs(CurrencySigned), currency, type = Signed > 0 ? 0 : 1,
            contactCode = Contact, productCode = Product, bankCode = Bank, cashCode = Cash, pettyCashCode = PettyCash
        };
        public static Row FromRemote(JsonElement value) => new(Text(value, "AccountPath"), Text(value, "Description"),
            value.GetProperty("Amount").GetDecimal() * (value.GetProperty("Type").GetInt32() == 0 ? 1 : -1),
            value.GetProperty("CurrencyAmount").GetDecimal() * (value.GetProperty("Type").GetInt32() == 0 ? 1 : -1),
            Text(value, "ContactCode"), Text(value, "ProductCode"), Text(value, "Currency"),
            Text(value, "BankCode"), Text(value, "CashCode"), Text(value, "PettyCashCode"), Text(value, "Info"));
    }

    private static string Fingerprint(IEnumerable<Row> rows, DateTime day, string currency, int status = 1, string? reference = null)
    {
        // Net per article: a cancelled day can be neutralized with matching reversal lines.
        var articles = rows.GroupBy(x => new { x.Account, x.Source, x.Contact, x.Product, x.Currency, x.Bank, x.Cash, x.PettyCash, x.Info })
            .Select(g => new { Key = JsonSerializer.Serialize(g.Key), Amount = g.Sum(x => x.Signed), CurrencyAmount = g.Sum(x => x.CurrencySigned) })
            .Where(x => x.Amount != 0 || x.CurrencyAmount != 0).OrderBy(x => x.Key, StringComparer.Ordinal)
            .Select(x => x.Key + ":" + x.Amount.ToString("G29", CultureInfo.InvariantCulture)
                + ":" + x.CurrencyAmount.ToString("G29", CultureInfo.InvariantCulture));
        reference ??= day.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
        var value = Format(day) + "/" + currency + "/" + status.ToString(CultureInfo.InvariantCulture) + "/" + reference + "/" + string.Join("\n", articles);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
    }
}
