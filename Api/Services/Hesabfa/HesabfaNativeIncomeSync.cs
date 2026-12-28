using Application.Services.FinanceSrvs.HesabfaSrv;
using Hangfire.Storage;
using System.Globalization;
using System.Text.Json;

namespace Api.Services.Hesabfa;

public sealed partial class HesabfaSyncService
{
    private string NativeStateKey => StateKey + ":native-income:v1";
    private string NativeOwnerKey => $"hesabfa-native-owner:{_options.Instance}:{AccountId}";

    private sealed class NativeEntry
    {
        public string Key { get; set; } = "";
        public int? ReceiptNumber { get; set; }
        public string? ReceiptHash { get; set; }
        public bool ReceiptRetired { get; set; }
        public int? AllocationNumber { get; set; }
        public string? AllocationHash { get; set; }
        public bool Committed { get; set; }
        public bool Active { get; set; }
        public bool AllocationChangePending { get; set; }
        public JsonElement? AllocationBeforeChange { get; set; }
        public NativeMutation? Pending { get; set; }
    }

    private sealed class NativeMutation
    {
        public string Kind { get; set; } = "";
        public Guid RequestId { get; set; }
        public string? BeforeHash { get; set; }
        public JsonElement Payload { get; set; }
    }

    private void NativeSet(IStorageConnection storage, string key, string value) =>
        storage.SetRangeInHash(NativeStateKey, new[] { new KeyValuePair<string, string>(key, value) });
    private void NativeSave(IStorageConnection storage, NativeEntry entry) => NativeSet(storage, "source:" + entry.Key, JsonSerializer.Serialize(entry));
    private static NativeEntry NativeRead(string json) => JsonSerializer.Deserialize<NativeEntry>(json)
        ?? throw new HesabfaException("وضعیت پایدار رسید درآمد قابل خواندن نیست؛ ارسال متوقف شد.");
    private string NativeReceiptPrefix(string key) => $"PastilIncome/{Identity}/{key}/";
    private string NativeAllocationPrefix(string key) => $"PastilIncomeAllocation/{Identity}/{key}/";

    public async Task<object> PreviewNativeIncomeAsync(CancellationToken ct)
    {
        var remote = await _client.ReadConnectionAsync(ct, nativeIncome: true);
        if (remote.Closed) throw new HesabfaException("سال مالی رسیدهای درآمد بسته است.");
        var sources = await new HesabfaNativeIncomeSourceReader(_db, _options).ReadAsync(ct);
        return new
        {
            _options.NativeIncomeAutoSync, _options.NativeIncomeStartDate,
            remote.YearId, remote.Currency,
            Sources = sources.Where(s => s.PaidAt.Date >= remote.StartDate && s.PaidAt.Date <= remote.EndDate && s.PaidAt.Date <= TehranToday())
                .GroupBy(s => s.Key.Split(':')[0]).Select(g => new { Kind = g.Key, Count = g.Count() }).ToList(),
            DisplayBasis = "GrossRealPayment", Scope = new[] { "ProductOrder", "ClinicReserve", "CoachReserve", "GroomerReserve" }
        };
    }

    private async Task<bool> ReconcileNativeIncomeAsync(HesabfaConnectionDto remote, IStorageConnection storage, CancellationToken ct)
    {
        _options.ValidateNativeIncome();
        var sourceReader = new HesabfaNativeIncomeSourceReader(_db, _options);
        var allSources = await sourceReader.ReadAsync(ct);
        var sources = allSources.Where(s => s.PaidAt.Date >= remote.StartDate && s.PaidAt.Date <= remote.EndDate
            && s.PaidAt.Date <= TehranToday()).ToDictionary(s => s.Key, StringComparer.Ordinal);
        var state = storage.GetAllEntriesFromHash(NativeStateKey) ?? new Dictionary<string, string>();
        var config = NativeHash(JsonSerializer.SerializeToElement(new
        {
            _options.NativeIncomeStartDate, _options.NativeGrossIncomeAccount, _options.NativeIncomeClearingAccount,
            _options.NativeCustomerAdvanceAccount, _options.CustomerAccount, _options.ProviderAccount, _options.DeliveryAccount, remote.Currency
        }));
        if (state.TryGetValue("config", out var previousConfig) && previousConfig != config)
            throw new HesabfaException("تنظیمات حساب یا تاریخ شروع رسیدهای موجود تغییر کرده است؛ مهاجرت صریح لازم است.");
        NativeSet(storage, "config", config);
        var entries = state.Where(p => p.Key.StartsWith("source:", StringComparison.Ordinal))
            .Select(p => NativeRead(p.Value)).ToDictionary(e => e.Key, StringComparer.Ordinal);
        var keys = entries.Keys.Union(sources.Keys, StringComparer.Ordinal).OrderBy(k => k, StringComparer.Ordinal).ToList();
        var cursor = state.GetValueOrDefault("cursor") ?? "";
        var remaining = keys.Where(k => string.CompareOrdinal(k, cursor) > 0).ToList();
        if (remaining.Count == 0) { cursor = ""; remaining = keys; }
        var batch = remaining.Take(_options.NativeIncomeBatchSize).ToList();
        var descriptions = await HesabfaIncomeDescriptions.ReadAsync(_db, batch.Where(sources.ContainsKey).ToArray(), ct);
        HashSet<string>? postedLegacySources = null;
        foreach (var key in batch)
        {
            ct.ThrowIfCancellationRequested();
            var entry = entries.GetValueOrDefault(key) ?? new NativeEntry { Key = key };
            sources.TryGetValue(key, out var source);
            if (source == null && await sourceReader.IsStillPaidAsync(key, ct))
                throw new HesabfaException("منبع هنوز پرداخت‌شده و غیرلغوشده است اما تاریخ یا شواهد پرداختش تغییر کرده؛ رسید به‌جای لغو خودکار نیاز به بررسی دارد: " + key);
            if (source != null)
            {
                var owners = storage.GetAllEntriesFromHash(NativeOwnerKey);
                if (owners?.TryGetValue(key, out var owner) == true && owner != _options.YearId.ToString(CultureInfo.InvariantCulture))
                    throw new HesabfaException("سال مالی منبع درآمد قبلاً نگاشت شده و قابل تغییر خودکار نیست: " + key);
                if (!entry.Committed && entry.Pending == null && entry.AllocationNumber == null && entry.ReceiptNumber == null)
                {
                    postedLegacySources ??= await ReadPostedLegacySourcesAsync(storage, ct);
                    if (postedLegacySources.Contains(key))
                        throw new HesabfaException("منبع قبلاً در سند روزانه درآمد دارد؛ پیش از رسید جدید باید مهاجرت شود: " + key);
                }
                storage.SetRangeInHash(NativeOwnerKey, new[] { new KeyValuePair<string, string>(key, _options.YearId.ToString(CultureInfo.InvariantCulture)) });
            }
            NativeSave(storage, entry);
            await ReconcileNativeSourceAsync(entry, source, descriptions.GetValueOrDefault(key), remote, storage, ct);
            entries[key] = entry;
            NativeSet(storage, "cursor", key);
        }
        var complete = remaining.Count <= batch.Count && sources.Keys.All(key => entries.TryGetValue(key, out var entry)
            && entry.Committed && entry.Pending == null);
        if (remaining.Count <= batch.Count && !complete) NativeSet(storage, "cursor", "");
        if (complete) NativeSet(storage, "cursor", "");
        NativeSet(storage, "lastSuccessAtUtc", DateTime.UtcNow.ToString("O"));
        NativeSet(storage, "lastError", "");
        NativeSet(storage, "activeCount", entries.Values.Count(e => e.Active && e.Committed).ToString(CultureInfo.InvariantCulture));
        NativeSet(storage, "backlog", (!complete).ToString());
        _reader.SetNativeIncomeSources(entries.Values.Where(e => e.Committed).Select(e => e.Key));
        return complete;
    }

    private async Task<HashSet<string>> ReadPostedLegacySourcesAsync(IStorageConnection storage, CancellationToken ct)
    {
        var result = new HashSet<string>(StringComparer.Ordinal);
        var state = storage.GetAllEntriesFromHash(StateKey) ?? new Dictionary<string, string>();
        var numbers = state.Where(p => p.Key.StartsWith("document:", StringComparison.Ordinal))
            .Select(p => int.Parse(p.Value, CultureInfo.InvariantCulture)).ToHashSet();
        for (var skip = 0; ; skip += 100)
        {
            var page = await _client.PostAsync("document/getDocuments", new { queryInfo = new
            { take = 100, skip, filters = new[] { new { property = "Description", @operator = "?*", value = $"Pastil/{Identity}/" } } } }, ct);
            var rows = page.GetProperty("List").EnumerateArray().ToList();
            foreach (var doc in rows) numbers.Add(doc.GetProperty("Number").GetInt32());
            if (skip + rows.Count >= page.GetProperty("FilteredCount").GetInt32()) break;
            if (rows.Count == 0 || skip >= 100000) throw new HesabfaException("صفحه‌بندی اسناد قبلی کامل نشد.");
        }
        foreach (var number in numbers)
        {
            var doc = await _client.PostAsync("document/get", new { number }, ct);
            if (!Text(doc, "Description").StartsWith($"Pastil/{Identity}/", StringComparison.Ordinal))
                throw new HesabfaException("شناسهٔ یکی از اسناد قبلی تغییر کرده است.");
            foreach (var row in doc.GetProperty("Transactions").EnumerateArray())
                result.Add(Text(row, "Description"));
        }
        return result;
    }

    private async Task ReconcileNativeSourceAsync(NativeEntry entry, HesabfaNativeIncomeSource? source, HesabfaIncomeDescription? description,
        HesabfaConnectionDto remote, IStorageConnection storage, CancellationToken ct)
    {
        if (entry.Pending != null)
        {
            try { await ApplyNativeMutationAsync(entry, storage, ct); }
            catch (HesabfaException ex) when (!ex.OutcomeUnknown && ex.ErrorCode != 120 && entry.Pending == null && entry.AllocationChangePending)
            {
                await RestoreNativeAllocationAsync(entry, remote.Currency, storage, ct);
                throw;
            }
        }
        var receipt = await FindNativeAsync(entry, receipt: true, ct);
        var allocation = await FindNativeAsync(entry, receipt: false, ct);
        if (source == null)
        {
            if (receipt.HasValue)
            {
                await MutateNativeAsync(entry, "delete", JsonSerializer.SerializeToElement(new { type = 3, number = entry.ReceiptNumber }), storage, ct);
            }
            if (allocation.HasValue)
            {
                var rows = allocation.Value.GetProperty("Transactions").EnumerateArray().Select(Row.FromRemote).ToList();
                if (rows.GroupBy(r => new { r.Account, r.Source, r.Contact, r.Product }).Any(g => g.Sum(r => r.Signed) != 0))
                {
                    var zero = rows.Concat(rows.Select(r => r with { Signed = -r.Signed, CurrencySigned = -r.CurrencySigned })).ToList();
                    await MutateNativeAsync(entry, "allocation", NativeAllocationPayload(entry, zero,
                        DateTime.ParseExact(Text(allocation.Value, "Date")[..10], "yyyy-MM-dd", CultureInfo.InvariantCulture), remote.Currency), storage, ct);
                }
            }
            entry.Active = false; entry.Committed = true; entry.AllocationChangePending = false; entry.AllocationBeforeChange = null;
            NativeSave(storage, entry); return;
        }
        var amount = decimal.Round(source.Gross * remote.AmountMultiplier, 2, MidpointRounding.AwayFromZero);
        var customer = await ContactAsync("user:" + source.UserId.ToString(CultureInfo.InvariantCulture), storage, ct);
        var rowsForSource = new List<Row>();
        void AddNative(string account, decimal signed, string contact = "")
        {
            signed = decimal.Round(signed * remote.AmountMultiplier, 2, MidpointRounding.AwayFromZero);
            if (signed != 0) rowsForSource.Add(new Row(account, source.Key, signed, signed, contact, "", remote.Currency));
        }
        AddNative(_options.CustomerAccount, source.Gross, customer);
        AddNative(_options.NativeIncomeClearingAccount, -source.Gross);
        if (!source.Completed)
        {
            AddNative(_options.NativeGrossIncomeAccount, source.Gross);
            AddNative(_options.NativeCustomerAdvanceAccount, -source.Gross);
        }
        else
        {
            var partner = source.Partner == 0 ? "" : await ContactAsync(source.PartnerKey
                ?? throw new HesabfaException("ارائه‌دهندهٔ منبع تکمیل‌شده مشخص نیست."), storage, ct);
            AddNative(_options.NativeGrossIncomeAccount, source.Partner + source.Delivery - source.DeliveryDiscount);
            AddNative(_options.PromotionAccount, source.DeliveryDiscount + source.DeliveryCostAdjustment);
            AddNative(_options.ProviderAccount, -source.Partner, partner);
            AddNative(_options.DeliveryAccount, -source.Delivery - source.DeliveryCostAdjustment);
        }
        if (rowsForSource.Sum(r => r.Signed) != 0) throw new HesabfaException("سند تخصیص رسید درآمد تراز نیست.");
        var document = NativeAllocationPayload(entry, rowsForSource, source.PaidAt.Date, remote.Currency);
        if ((!allocation.HasValue || !NativeDocumentMatches(allocation.Value, document)) && !entry.AllocationChangePending)
        {
            entry.AllocationBeforeChange = allocation;
            entry.AllocationChangePending = true;
            NativeSave(storage, entry);
        }
        if (!allocation.HasValue || !NativeDocumentMatches(allocation.Value, document))
            await MutateNativeAsync(entry, "allocation", document, storage, ct);
        var receiptPayload = JsonSerializer.SerializeToElement(new
        {
            type = 3, description = description!.Summary,
            dateTime = source.PaidAt.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture),
            currency = remote.Currency, currencyRate = 1m,
            items = new[] { new { account = _options.NativeGrossIncomeAccount, amount, description = description.Detail } },
            transactions = new[] { new { account = _options.NativeIncomeClearingAccount, amount,
                reference = AllocationReference(entry.AllocationNumber!.Value), transactionFee = 0m } }
        });
        if (!receipt.HasValue || !NativeReceiptMatches(receipt.Value, receiptPayload))
        {
            var payload = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(receiptPayload.GetRawText())!;
            if (entry.ReceiptNumber.HasValue) payload["number"] = JsonSerializer.SerializeToElement(entry.ReceiptNumber.Value);
            try { await MutateNativeAsync(entry, "receipt", JsonSerializer.SerializeToElement(payload), storage, ct); }
            catch (HesabfaException ex) when (!ex.OutcomeUnknown && ex.ErrorCode != 120 && entry.Pending == null && entry.AllocationChangePending)
            {
                await RestoreNativeAllocationAsync(entry, remote.Currency, storage, ct);
                throw;
            }
        }
        entry.Active = true; entry.Committed = true; entry.AllocationChangePending = false; entry.AllocationBeforeChange = null;
        NativeSave(storage, entry);
    }

    private async Task RestoreNativeAllocationAsync(NativeEntry entry, string currency, IStorageConnection storage, CancellationToken ct)
    {
        var current = await FindNativeAsync(entry, false, ct);
        if (current.HasValue)
        {
            var original = entry.AllocationBeforeChange;
            var rows = (original ?? current.Value).GetProperty("Transactions").EnumerateArray().Select(Row.FromRemote).ToList();
            if (!original.HasValue) rows = rows.Concat(rows.Select(r => r with { Signed = -r.Signed, CurrencySigned = -r.CurrencySigned })).ToList();
            var date = DateTime.ParseExact(Text(original ?? current.Value, "Date")[..10], "yyyy-MM-dd", CultureInfo.InvariantCulture);
            await MutateNativeAsync(entry, "allocation", NativeAllocationPayload(entry, rows, date, currency), storage, ct);
        }
        entry.AllocationChangePending = false; entry.AllocationBeforeChange = null; NativeSave(storage, entry);
    }

    private JsonElement NativeAllocationPayload(NativeEntry entry, List<Row> rows, DateTime day, string currency)
    {
        var payload = new Dictionary<string, object>
        {
            ["date"] = day.ToString("yyyy-MM-ddT00:00:00", CultureInfo.InvariantCulture),
            ["description"] = NativeAllocationPrefix(entry.Key) + Fingerprint(rows, day, currency, reference: ""),
            ["status"] = 1, ["debit"] = rows.Where(r => r.Signed > 0).Sum(r => r.Signed),
            ["credit"] = -rows.Where(r => r.Signed < 0).Sum(r => r.Signed),
            ["transactions"] = rows.Select(r => r.Payload(currency)).ToArray()
        };
        if (entry.AllocationNumber.HasValue) payload["number"] = entry.AllocationNumber.Value;
        return JsonSerializer.SerializeToElement(payload);
    }

    private static string AllocationReference(int number) => "سند تخصیص پاستیل " + number.ToString(CultureInfo.InvariantCulture);

    private bool OwnsReceipt(NativeEntry entry, JsonElement receipt)
    {
        // Existing receipts and in-flight writes from earlier versions used the description as their marker.
        if (Text(receipt, "Description").StartsWith(NativeReceiptPrefix(entry.Key), StringComparison.Ordinal)) return true;
        if (!entry.AllocationNumber.HasValue) return false;
        var transactions = receipt.GetProperty("Transactions");
        return transactions.GetArrayLength() == 1
            && Text(transactions[0], "Reference") == AllocationReference(entry.AllocationNumber.Value);
    }

    private async Task<int?> FindReceiptByAllocationAsync(NativeEntry entry, CancellationToken ct)
    {
        // Read the transaction reference when a receipt has no local number yet (including recovery after a lost response).
        int? match = null;
        for (var skip = 0; ; )
        {
            var page = await _client.PostAsync("receipt/getReceipts", new { type = 3, queryInfo = new { take = 100, skip } }, ct);
            var rows = page.GetProperty("List");
            foreach (var row in rows.EnumerateArray())
            {
                if (!OwnsReceipt(entry, row)) continue;
                if (match.HasValue) throw new HesabfaException("بیش از یک رسید برای این منبع پیدا شد؛ ارسال متوقف شد.");
                match = row.GetProperty("Number").GetInt32();
            }
            skip += rows.GetArrayLength();
            if (skip >= page.GetProperty("FilteredCount").GetInt32()) return match;
            if (rows.GetArrayLength() == 0) throw new HesabfaException("صفحه‌بندی رسیدهای حسابفا کامل نشد.");
        }
    }

    private async Task<JsonElement?> FindNativeAsync(NativeEntry entry, bool receipt, CancellationToken ct, bool pendingRead = false)
    {
        var number = receipt ? entry.ReceiptNumber : entry.AllocationNumber;
        JsonElement? found = null;
        if (number.HasValue)
        {
            try { found = await _client.PostAsync(receipt ? "receipt/get" : "document/get", receipt
                ? (object)new { type = 3, number = number.Value } : new { number = number.Value }, ct); }
            catch (HesabfaException ex) when (receipt && ex.ErrorCode == 112 && entry.Pending?.Kind == "delete") { return null; }
        }
        else if (receipt && entry.AllocationNumber.HasValue)
        {
            var receiptNumber = await FindReceiptByAllocationAsync(entry, ct);
            if (receiptNumber.HasValue)
            {
                if (!pendingRead) throw new HesabfaException("رسید بدون نگاشت پایدار پیدا شد؛ بازیابی صریح لازم است.");
                found = await _client.PostAsync("receipt/get", new { type = 3, number = receiptNumber.Value }, ct);
            }
        }
        else
        {
            var prefix = receipt ? NativeReceiptPrefix(entry.Key) : NativeAllocationPrefix(entry.Key);
            var query = new { take = 2, skip = 0, filters = new[] { new { property = "Description", @operator = "?*", value = prefix } } };
            var page = await _client.PostAsync(receipt ? "receipt/getReceipts" : "document/getDocuments",
                receipt ? (object)new { type = 3, queryInfo = query } : new { queryInfo = query }, ct);
            var rows = page.GetProperty("List").EnumerateArray().ToList();
            if (rows.Count > 1 || page.GetProperty("FilteredCount").GetInt32() > 1)
                throw new HesabfaException("شناسهٔ رسید یا سند تخصیص تکراری است؛ ارسال متوقف شد.");
            if (rows.Count == 1)
            {
                var n = rows[0].GetProperty("Number").GetInt32();
                found = await _client.PostAsync(receipt ? "receipt/get" : "document/get",
                    receipt ? (object)new { type = 3, number = n } : new { number = n }, ct);
                if (!pendingRead) throw new HesabfaException("رکورد دوردست بدون نگاشت پایدار پیدا شد؛ بازیابی صریح لازم است.");
            }
        }
        if (found.HasValue)
        {
            var owned = receipt ? OwnsReceipt(entry, found.Value)
                : Text(found.Value, "Description").StartsWith(NativeAllocationPrefix(entry.Key), StringComparison.Ordinal);
            if (!owned)
                throw new HesabfaException("مالکیت رسید یا سند تخصیص تغییر کرده است.");
            var hash = receipt ? entry.ReceiptHash : entry.AllocationHash;
            if (!pendingRead && hash != NativeHash(found.Value))
                throw new HesabfaException("رسید یا سند تخصیص در حسابفا تغییر دستی کرده است؛ بازنویسی انجام نشد.");
        }
        return found;
    }

    private async Task MutateNativeAsync(NativeEntry entry, string kind, JsonElement payload, IStorageConnection storage, CancellationToken ct)
    {
        entry.Pending = new NativeMutation { Kind = kind, Payload = payload, RequestId = Guid.NewGuid(),
            BeforeHash = kind == "allocation" ? entry.AllocationHash : entry.ReceiptHash };
        NativeSave(storage, entry);
        await ApplyNativeMutationAsync(entry, storage, ct);
    }

    private async Task ApplyNativeMutationAsync(NativeEntry entry, IStorageConnection storage, CancellationToken ct)
    {
        var mutation = entry.Pending ?? throw new InvalidOperationException();
        var isReceipt = mutation.Kind != "allocation";
        var current = await FindNativeAsync(entry, isReceipt, ct, pendingRead: true);
        bool Matches(JsonElement value) => mutation.Kind == "receipt" ? NativeReceiptMatches(value, mutation.Payload)
            : mutation.Kind == "allocation" && NativeDocumentMatches(value, mutation.Payload);
        if (mutation.Kind == "delete" && !current.HasValue) { Finish(null); return; }
        if (current.HasValue && mutation.Kind != "delete" && Matches(current.Value)) { Finish(current); return; }
        if (current.HasValue && NativeHash(current.Value) != mutation.BeforeHash)
            throw new HesabfaException("رکورد در حال بازیابی با نسخهٔ پیش از درخواست برابر نیست؛ مداخلهٔ دستی لازم است.");
        if (!current.HasValue && mutation.BeforeHash != null)
            throw new HesabfaException("رکورد قبلاً نگاشت‌شده حذف شده است؛ جایگزین خودکار ساخته نمی‌شود.");
        var writeCompleted = false;
        try
        {
            var method = mutation.Kind == "allocation" ? "document/save" : mutation.Kind == "receipt" ? "receipt/save2" : "receipt/delete";
            var result = await _client.PostAsync(method, mutation.Kind == "allocation" ? (object)new { document = mutation.Payload } : mutation.Payload, ct, mutation.RequestId);
            writeCompleted = true;
            if (mutation.Kind == "delete")
            {
                var afterDelete = await FindNativeAsync(entry, true, ct, pendingRead: true);
                if (afterDelete.HasValue) throw new HesabfaException("حذف رسید لغوشده بازخوانی و تأیید نشد.");
                Finish(null); return;
            }
            var number = result.GetProperty("Number").GetInt32();
            if (isReceipt) entry.ReceiptNumber = number; else entry.AllocationNumber = number;
            NativeSave(storage, entry);
            var saved = await FindNativeAsync(entry, isReceipt, ct, pendingRead: true);
            if (!saved.HasValue || !Matches(saved.Value))
                throw new HesabfaException("محتوای مالی رسید یا سند تخصیص ذخیره‌شده با منبع برابر نیست؛ بازیابی لازم است.", outcomeUnknown: true);
            Finish(saved);
        }
        catch (HesabfaException ex) when (!writeCompleted && !ex.OutcomeUnknown && ex.ErrorCode != 120)
        {
            entry.Pending = null; NativeSave(storage, entry); throw;
        }
        void Finish(JsonElement? saved)
        {
            if (mutation.Kind == "delete") { entry.ReceiptNumber = null; entry.ReceiptHash = null; entry.ReceiptRetired = true; }
            else if (isReceipt) { entry.ReceiptNumber = saved!.Value.GetProperty("Number").GetInt32(); entry.ReceiptHash = NativeHash(saved.Value); entry.ReceiptRetired = false; }
            else { entry.AllocationNumber = saved!.Value.GetProperty("Number").GetInt32(); entry.AllocationHash = NativeHash(saved.Value); }
            entry.Pending = null; NativeSave(storage, entry);
        }
    }

    private static bool NativeDocumentMatches(JsonElement actual, JsonElement expected)
    {
        var expectedRows = expected.GetProperty("transactions").EnumerateArray().Select(r => new Row(Text(r,"accountPath"), Text(r,"description"),
            r.GetProperty("amount").GetDecimal() * (r.GetProperty("type").GetInt32() == 0 ? 1 : -1),
            r.GetProperty("currencyAmount").GetDecimal() * (r.GetProperty("type").GetInt32() == 0 ? 1 : -1),
            Text(r,"contactCode"),Text(r,"productCode"),Text(r,"currency"),Text(r,"bankCode"),Text(r,"cashCode"),Text(r,"pettyCashCode"),Text(r,"info"))).ToList();
        var actualRows = actual.GetProperty("Transactions").EnumerateArray().Select(Row.FromRemote).ToList();
        var date = DateTime.ParseExact(Text(expected,"date")[..10], "yyyy-MM-dd", CultureInfo.InvariantCulture);
        var actualDate = DateTime.ParseExact(Text(actual,"Date")[..10], "yyyy-MM-dd", CultureInfo.InvariantCulture);
        var currency = expectedRows.First().Currency;
        return Text(actual,"Description") == Text(expected,"description") && actual.GetProperty("Status").GetInt32() == 1
            && actual.GetProperty("Debit").GetDecimal() == expected.GetProperty("debit").GetDecimal()
            && actual.GetProperty("Credit").GetDecimal() == expected.GetProperty("credit").GetDecimal()
            && Fingerprint(actualRows,actualDate,currency,reference:"") == Fingerprint(expectedRows,date,currency,reference:"");
    }

    private static string NativeAccount(JsonElement item)
    {
        if (!item.TryGetProperty("Account", out var account) || account.ValueKind == JsonValueKind.Null) return "";
        return account.ValueKind == JsonValueKind.String ? account.GetString()! : Text(account,"FullPath");
    }
    private static bool NativeReceiptMatches(JsonElement actual, JsonElement expected)
    {
        var items = actual.GetProperty("Items").EnumerateArray().ToList();
        var transactions = actual.GetProperty("Transactions").EnumerateArray().ToList();
        var item = expected.GetProperty("items")[0];
        var tender = expected.GetProperty("transactions")[0];
        var amount = item.GetProperty("amount").GetDecimal();
        bool Empty(JsonElement value, string key) => !value.TryGetProperty(key, out var p) || p.ValueKind == JsonValueKind.Null;
        return Text(actual,"Description") == Text(expected,"description") && Text(actual,"Currency") == Text(expected,"currency")
            && Text(actual,"DateTime").Length >= 10 && Text(actual,"DateTime")[..10] == Text(expected,"dateTime")[..10]
            && actual.GetProperty("Amount").GetDecimal() == amount && actual.GetProperty("CurrencyRate").GetDecimal() == 1m
            && items.Count == 1 && transactions.Count == 1 && NativeAccount(items[0]) == Text(item,"account")
            && items[0].GetProperty("Amount").GetDecimal() == amount && Empty(items[0],"Contact")
            && Text(items[0],"Description") == Text(item,"description")
            && NativeAccount(transactions[0]) == Text(tender,"account") && transactions[0].GetProperty("Amount").GetDecimal() == amount
            && Text(transactions[0],"Reference") == Text(tender,"reference")
            && transactions[0].GetProperty("Type").GetInt32() == 7 && transactions[0].GetProperty("TransactionFee").GetDecimal() == 0m
            && Empty(transactions[0],"Bank") && Empty(transactions[0],"Cash") && Empty(transactions[0],"PettyCash")
            && Empty(transactions[0],"Contact") && Empty(transactions[0],"Check") && Empty(actual,"Invoice");
    }

    private static string NativeHash(JsonElement value)
    {
        object? Canonical(JsonElement element) => element.ValueKind switch
        {
            JsonValueKind.Object => element.EnumerateObject().OrderBy(p => p.Name, StringComparer.Ordinal)
                .ToDictionary(p => p.Name, p => Canonical(p.Value), StringComparer.Ordinal),
            JsonValueKind.Array => element.EnumerateArray().Select(Canonical).ToArray(),
            JsonValueKind.String => element.GetString(), JsonValueKind.Number => element.GetDecimal(),
            JsonValueKind.True => true, JsonValueKind.False => false, _ => null
        };
        return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(JsonSerializer.Serialize(Canonical(value)))));
    }
}
