using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Application.Services.FinanceSrvs.HesabfaSrv
{
    // Singleton: one request at a time, below Hesabfa's 120 requests/minute limit.
    // No response bodies, request bodies, credentials or customer data are logged.
    public sealed class HesabfaClient
    {
        private readonly IHttpClientFactory _factory;
        private readonly HesabfaOptions _options;
        private sealed class RequestThrottle
        {
            public readonly SemaphoreSlim Gate = new(1, 1);
            public DateTimeOffset NextRequest;
        }
        private readonly RequestThrottle _throttle;
        private static readonly HashSet<string> Methods = new(StringComparer.Ordinal)
        {
            "setting/getFiscalYears", "setting/GetCurrency", "setting/getAccounts",
            "contact/getContacts", "contact/get", "contact/save", "item/getItems", "item/get", "item/save", "item/batchSave",
            "document/getDocuments", "document/get", "document/save",
            "receipt/getReceipts", "receipt/get", "receipt/save2", "receipt/delete"
        };

        public HesabfaClient(IHttpClientFactory factory, HesabfaOptions options)
            : this(factory, options, new RequestThrottle()) { }

        private HesabfaClient(IHttpClientFactory factory, HesabfaOptions options, RequestThrottle throttle)
        {
            _factory = factory;
            _options = options;
            _throttle = throttle;
        }

        // Isolated fiscal context; all year clients share the account's request throttle.
        public HesabfaClient ForYear(int yearId) => new(_factory, _options.ForYear(yearId), _throttle);

        public async Task<JsonElement> PostAsync(string method, object parameters = null,
            CancellationToken ct = default, Guid? requestId = null)
        {
            _options.Validate();
            if (!Methods.Contains(method)) throw new ArgumentOutOfRangeException(nameof(method));
            var payload = new Dictionary<string, object>();
            if (parameters != null)
                foreach (var property in JsonSerializer.SerializeToElement(parameters).EnumerateObject())
                    payload.Add(property.Name, property.Value.Clone());
            payload.Add("apiKey", _options.ApiKey);
            payload.Add("loginToken", _options.LoginToken);
            payload.Add("yearId", _options.YearId);
            if (requestId.HasValue) payload.Add("requestUniqueId", requestId.Value.ToString());

            await _throttle.Gate.WaitAsync(ct);
            try
            {
                var delay = _throttle.NextRequest - DateTimeOffset.UtcNow;
                if (delay > TimeSpan.Zero) await Task.Delay(delay, ct);
                using var client = _factory.CreateClient("Hesabfa");
                using var response = await client.PostAsJsonAsync("https://api.hesabfa.com/v1/" + method, payload, ct);
                _throttle.NextRequest = DateTimeOffset.UtcNow.AddMilliseconds(650);
                if (!response.IsSuccessStatusCode)
                {
                    if ((int)response.StatusCode == 429) _throttle.NextRequest = DateTimeOffset.UtcNow.AddSeconds(11);
                    throw new HesabfaException($"حسابفا پاسخ HTTP {(int)response.StatusCode} داد؛ ارسال در اجرای بعدی پیگیری می‌شود.",
                        outcomeUnknown: (int)response.StatusCode >= 500);
                }
                using var json = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
                var root = json.RootElement;
                if (!root.TryGetProperty("Success", out var success)
                    || success.ValueKind != JsonValueKind.True && success.ValueKind != JsonValueKind.False)
                    throw new HesabfaException("ساختار پاسخ حسابفا مشخص نیست؛ وضعیت ارسال باید بازیابی شود.", outcomeUnknown: true);
                if (success.ValueKind != JsonValueKind.True)
                {
                    var code = root.TryGetProperty("ErrorCode", out var error) && error.TryGetInt32(out var n) ? n : 0;
                    if (code == 101) _throttle.NextRequest = DateTimeOffset.UtcNow.AddSeconds(11);
                    // Return only the numeric code. Provider messages can echo submitted secrets or personal data.
                    throw new HesabfaException($"حسابفا درخواست را نپذیرفت (کد {code}).", code, outcomeUnknown: code == 120);
                }
                return root.GetProperty("Result").Clone();
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (HesabfaException) { throw; }
            catch (Exception ex) when (ex is HttpRequestException || ex is OperationCanceledException || ex is JsonException)
            {
                // A timeout does not mean the write failed. The reconciler looks up remote identity before retrying.
                throw new HesabfaException("پاسخ معتبر از حسابفا دریافت نشد؛ وضعیت ارسال در اجرای بعدی بازیابی می‌شود.", outcomeUnknown: true);
            }
            finally
            {
                if (_throttle.NextRequest < DateTimeOffset.UtcNow.AddMilliseconds(650))
                    _throttle.NextRequest = DateTimeOffset.UtcNow.AddMilliseconds(650);
                _throttle.Gate.Release();
            }
        }

        public async Task<List<HesabfaFiscalYearDto>> ReadFiscalYearsAsync(CancellationToken ct)
        {
            var years = await PostAsync("setting/getFiscalYears", ct: ct);
            var result = new List<HesabfaFiscalYearDto>();
            foreach (var year in years.EnumerateArray())
                result.Add(new HesabfaFiscalYearDto
                {
                    YearId = year.GetProperty("Id").GetInt32(), Name = year.GetProperty("Name").GetString(),
                    StartDate = DateTime.Parse(year.GetProperty("StartDate").GetString(), CultureInfo.InvariantCulture).Date,
                    EndDate = DateTime.Parse(year.GetProperty("EndDate").GetString(), CultureInfo.InvariantCulture).Date,
                    Closed = year.GetProperty("Closed").GetBoolean()
                });
            return result;
        }

        public async Task<HesabfaConnectionDto> ReadConnectionAsync(CancellationToken ct, bool nativeIncome = false)
        {
            if (nativeIncome) _options.ValidateNativeIncome();
            var years = await ReadFiscalYearsAsync(ct);
            var currency = await PostAsync("setting/GetCurrency", ct: ct);
            var accounts = await PostAsync("setting/getAccounts", ct: ct);
            var result = new HesabfaConnectionDto
            {
                Enabled = _options.Enabled, AutoSync = _options.AutoSync,
                YearId = _options.YearId, Currency = currency.GetProperty("Currency").GetString()
            };
            if (result.Currency != "IRR" && result.Currency != "IRT")
                throw new HesabfaException("واحد پول حسابفا باید ریال (IRR) یا تومان (IRT) باشد.");
            foreach (var year in years)
                if (year.YearId == _options.YearId)
                {
                    result.YearName = year.Name;
                    result.StartDate = year.StartDate;
                    result.EndDate = year.EndDate;
                    result.Closed = year.Closed;
                }
            if (result.StartDate == default) throw new HesabfaException("سال مالی پیکربندی‌شده در حسابفا پیدا نشد.");
            if (nativeIncome && (_options.NativeIncomeStartDate.Value.Date < result.StartDate || _options.NativeIncomeStartDate.Value.Date > result.EndDate))
                throw new HesabfaException("تاریخ شروع رسید درآمد باید داخل سال مالی مقصد باشد؛ تنظیم سال و مرز شروع را صریحاً اصلاح کنید.");
            foreach (var expected in _options.Accounts())
            {
                var found = false;
                foreach (var account in accounts.EnumerateArray())
                    if (account.GetProperty("FullPath").GetString() == expected.Path && account.GetProperty("DetailType").GetInt32() == expected.Detail)
                        found = true;
                if (!found) throw new HesabfaException("مسیر یا نوع تفصیل یکی از حساب‌های نگاشت‌شده با جدول حساب‌های حسابفا سازگار نیست: " + expected.Path);
            }
            if (nativeIncome)
                foreach (var path in new[] { _options.NativeGrossIncomeAccount, _options.NativeIncomeClearingAccount, _options.NativeCustomerAdvanceAccount })
                {
                    var found = false;
                    foreach (var account in accounts.EnumerateArray())
                    {
                        var fullPath = account.GetProperty("FullPath").GetString();
                        if (fullPath != null && fullPath.StartsWith(path + " : ", StringComparison.Ordinal))
                            throw new HesabfaException("حساب اختصاصی رسید باید حساب نهایی باشد: " + path);
                        if (fullPath == path && (account.GetProperty("DetailType").GetInt32() == 0 || account.GetProperty("DetailType").GetInt32() == 6)) found = true;
                    }
                    if (!found) throw new HesabfaException("حساب اختصاصی رسید باید بدون تفصیل کالا، شخص یا بانک باشد: " + path);
                }
            return result;
        }
    }
}
