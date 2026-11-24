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
        private readonly SemaphoreSlim _gate = new(1, 1);
        private DateTimeOffset _nextRequest;
        private static readonly HashSet<string> Methods = new(StringComparer.Ordinal)
        {
            "setting/getFiscalYears", "setting/GetCurrency", "setting/getAccounts",
            "contact/getContacts", "contact/get", "contact/save", "item/getItems", "item/save",
            "document/getDocuments", "document/get", "document/save"
        };

        public HesabfaClient(IHttpClientFactory factory, HesabfaOptions options)
        {
            _factory = factory;
            _options = options;
        }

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

            await _gate.WaitAsync(ct);
            try
            {
                var delay = _nextRequest - DateTimeOffset.UtcNow;
                if (delay > TimeSpan.Zero) await Task.Delay(delay, ct);
                using var client = _factory.CreateClient("Hesabfa");
                using var response = await client.PostAsJsonAsync("https://api.hesabfa.com/v1/" + method, payload, ct);
                _nextRequest = DateTimeOffset.UtcNow.AddMilliseconds(650);
                if (!response.IsSuccessStatusCode)
                {
                    if ((int)response.StatusCode == 429) _nextRequest = DateTimeOffset.UtcNow.AddSeconds(11);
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
                    if (code == 101) _nextRequest = DateTimeOffset.UtcNow.AddSeconds(11);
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
                if (_nextRequest < DateTimeOffset.UtcNow.AddMilliseconds(650))
                    _nextRequest = DateTimeOffset.UtcNow.AddMilliseconds(650);
                _gate.Release();
            }
        }

        public async Task<HesabfaConnectionDto> ReadConnectionAsync(CancellationToken ct)
        {
            var years = await PostAsync("setting/getFiscalYears", ct: ct);
            var currency = await PostAsync("setting/GetCurrency", ct: ct);
            var accounts = await PostAsync("setting/getAccounts", ct: ct);
            var result = new HesabfaConnectionDto
            {
                Enabled = _options.Enabled, AutoSync = _options.AutoSync,
                YearId = _options.YearId, Currency = currency.GetProperty("Currency").GetString()
            };
            if (result.Currency != "IRR" && result.Currency != "IRT")
                throw new HesabfaException("واحد پول حسابفا باید ریال (IRR) یا تومان (IRT) باشد.");
            foreach (var year in years.EnumerateArray())
                if (year.GetProperty("Id").GetInt32() == _options.YearId)
                {
                    result.YearName = year.GetProperty("Name").GetString();
                    result.StartDate = DateTime.Parse(year.GetProperty("StartDate").GetString(), CultureInfo.InvariantCulture).Date;
                    result.EndDate = DateTime.Parse(year.GetProperty("EndDate").GetString(), CultureInfo.InvariantCulture).Date;
                    result.Closed = year.GetProperty("Closed").GetBoolean();
                }
            if (result.StartDate == default) throw new HesabfaException("سال مالی پیکربندی‌شده در حسابفا پیدا نشد.");
            foreach (var expected in _options.Accounts())
            {
                var found = false;
                foreach (var account in accounts.EnumerateArray())
                    if (account.GetProperty("FullPath").GetString() == expected.Path && account.GetProperty("DetailType").GetInt32() == expected.Detail)
                        found = true;
                if (!found) throw new HesabfaException("مسیر یا نوع تفصیل یکی از حساب‌های نگاشت‌شده با جدول حساب‌های حسابفا سازگار نیست: " + expected.Path);
            }
            return result;
        }
    }
}
