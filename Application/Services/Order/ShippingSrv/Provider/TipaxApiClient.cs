using Microsoft.Extensions.Options;
using System;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;

namespace Application.Services.Order.ShippingSrv.Provider;

public sealed record TipaxTrackingResult(string TraceCode, string TrackingCode, int StatusId,
    string Status, string ExternalOrderId);

internal sealed class TipaxException : Exception
{
    public bool OutcomeUnknown { get; }
    public bool Unauthorized { get; }
    internal TipaxException(string message, bool outcomeUnknown = false, bool unauthorized = false) : base(message)
    {
        OutcomeUnknown = outcomeUnknown;
        Unauthorized = unauthorized;
    }
}

// Token and city catalog caches are shared by the API requests and the background reconciler.
public sealed class TipaxApiClient
{
    internal const string ClientName = "TipaxV4";
    private const string InvalidResponse = "پاسخ معتبر از تیپاکس دریافت نشد.";
    private const string ConnectionError = "ارتباط با تیپاکس برقرار نشد.";
    private const string ConfigError = "اطلاعات اتصال به تیپاکس کامل نیست.";
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };
    private readonly TipaxProviderOptions _options;
    private readonly IHttpClientFactory _factory;
    private readonly SemaphoreSlim _tokenLock = new(1, 1);
    private readonly SemaphoreSlim _citiesLock = new(1, 1);
    private sealed record Token(string Access, string Refresh, DateTimeOffset Expires);
    private sealed record Catalog(TipaxCity[] Cities, DateTimeOffset Expires);
    private volatile Token _token;
    private volatile Catalog _catalog;

    public TipaxApiClient(IHttpClientFactory factory, IOptions<ShippingOptions> options)
    {
        _factory = factory;
        _options = options.Value.Tipax;
    }

    internal void CheckQuoteConfiguration()
    {
        if (!_options.Enabled) throw new TipaxException("ارسال با تیپاکس غیرفعال است.");
        CheckCredentials();
        if (!string.Equals(_options.AmountUnit, "IRR", StringComparison.OrdinalIgnoreCase))
            throw new TipaxException("واحد مالی قرارداد تیپاکس باید ریال باشد.");
        if (!IsPublicCallback(_options.CallbackUrl) || string.IsNullOrWhiteSpace(_options.WebhookSecret) ||
            _options.PackType <= 0 || _options.PackageContentId <= 0 || _options.PackingId <= 0 ||
            _options.IntercityServiceId <= 0 || _options.IntracityServiceId <= 0 || _options.RouteServiceId <= 0)
            throw new TipaxException("تنظیمات ارسال یا وب‌هوک تیپاکس کامل نیست.");
    }

    private static bool IsPublicCallback(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps &&
        !uri.IsLoopback && uri.HostNameType == UriHostNameType.Dns && uri.Host.Contains('.') &&
        uri.UserInfo.Length == 0 && uri.Fragment.Length == 0 && uri.Query.Length == 0;

    private void CheckCredentials()
    {
        // Never transmit carrier passwords to another host, including an accidentally mismatched environment.
        bool isLive = SameEndpoint(_options.BaseUrl, "https://omapi.tipax.ir/") &&
                      SameEndpoint(_options.TokenUrl, "https://igtgatewayapi.tipax.ir/Token");
        bool isSandbox = SameEndpoint(_options.BaseUrl, "https://omtestapi.tipax.ir/") &&
                         SameEndpoint(_options.TokenUrl, "https://igtgatewayapitest.tipax.ir/Token");
        if ((!isLive && !isSandbox) || string.IsNullOrWhiteSpace(_options.Username) || string.IsNullOrWhiteSpace(_options.Password))
            throw new TipaxException(ConfigError);
    }

    private static bool SameEndpoint(string value, string expected) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.UserInfo.Length == 0 &&
        string.Equals(uri.AbsoluteUri.TrimEnd('/'), expected.TrimEnd('/'), StringComparison.OrdinalIgnoreCase);

    internal async Task<JsonElement> CallAsync(HttpMethod method, string path, object payload, CancellationToken ct,
        bool mutation = false)
    {
        CheckCredentials();
        var token = await BearerAsync(null, ct);
        var uri = new Uri(new Uri(_options.BaseUrl), "/api/OM/v4/" + path);
        try
        {
            return await SendAsync(method, uri, payload, token.Access, ct, mutation);
        }
        catch (TipaxException ex) when (ex.Unauthorized)
        {
            // An explicit 401 is a rejected authentication, so a renewed bearer can be sent once.
            // A timeout, an ambiguous response or a server error never replays a mutation.
            token = await BearerAsync(token, ct);
            return await SendAsync(method, uri, payload, token.Access, ct, mutation);
        }
    }

    private async Task<Token> BearerAsync(Token rejected, CancellationToken ct)
    {
        var current = _token;
        if (current != null && current != rejected && current.Expires > DateTimeOffset.UtcNow) return current;
        await _tokenLock.WaitAsync(ct);
        try
        {
            current = _token;
            if (current != null && current != rejected && current.Expires > DateTimeOffset.UtcNow) return current;
            if (!string.IsNullOrWhiteSpace(current?.Refresh))
            {
                try
                {
                    var refreshed = await SendAsync(HttpMethod.Post, new Uri(new Uri(_options.BaseUrl), "/api/OM/v4/Account/RefreshToken"),
                        new { token = current.Access, refreshToken = current.Refresh }, null, ct, false);
                    return _token = ParseToken(refreshed);
                }
                catch (TipaxException) { /* An expired refresh token requires a fresh gateway login. */ }
            }
            var login = await SendAsync(HttpMethod.Post, new Uri(_options.TokenUrl),
                new { username = _options.Username, password = _options.Password, grant_type = "password" }, null, ct, false);
            return _token = ParseToken(login);
        }
        finally { _tokenLock.Release(); }
    }

    private static Token ParseToken(JsonElement data)
    {
        var access = GetString(data, "access_token");
        var type = GetString(data, "token_type");
        if (string.IsNullOrWhiteSpace(access) || access.Any(char.IsWhiteSpace) ||
            (type != null && !string.Equals(type, "bearer", StringComparison.OrdinalIgnoreCase)))
            throw new TipaxException(InvalidResponse);
        int seconds = GetInt(data, "expires_in");
        // Without a published expiry use this token for the current call only.
        var expires = DateTimeOffset.UtcNow.AddSeconds(Math.Clamp(seconds - (long)Math.Min(60, seconds / 5), 0, 86400));
        return new Token(access, GetString(data, "refresh_token"), expires);
    }

    private async Task<JsonElement> SendAsync(HttpMethod method, Uri uri, object payload, string bearer,
        CancellationToken ct, bool mutation)
    {
        ct.ThrowIfCancellationRequested();
        using var client = _factory.CreateClient(ClientName);
        using var request = new HttpRequestMessage(method, uri);
        if (payload != null) request.Content = JsonContent.Create(payload, options: JsonOptions);
        if (bearer != null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        try
        {
            using var response = await client.SendAsync(request, ct);
            if (!response.IsSuccessStatusCode)
            {
                var status = (int)response.StatusCode;
                // A duplicate trace error can be returned as 400/409 after a prior acceptance.
                // A lookup by our stored trace must precede any new registration attempt.
                bool duplicate = status == 400 && (await response.Content.ReadAsStringAsync(ct))
                    .Contains("DuplicateTraceCode", StringComparison.OrdinalIgnoreCase);
                throw new TipaxException($"تیپاکس درخواست را نپذیرفت (HTTP {status}).",
                    mutation && (status is 408 or 409 or 429 || status >= 500 || duplicate),
                    response.StatusCode == HttpStatusCode.Unauthorized);
            }
            var raw = await response.Content.ReadAsStringAsync(ct);
            if (method == HttpMethod.Put && response.StatusCode == HttpStatusCode.Accepted)
                throw new TipaxException("درخواست لغو به تیپاکس رسید و نتیجه نهایی هنوز مشخص نیست.", true);
            if (string.IsNullOrWhiteSpace(raw))
            {
                if (method == HttpMethod.Put && response.StatusCode == HttpStatusCode.NoContent)
                    return JsonSerializer.SerializeToElement(true);
                return default;
            }
            JsonElement root;
            try
            {
                using var doc = JsonDocument.Parse(raw);
                root = doc.RootElement.Clone();
            }
            catch (JsonException) when (method == HttpMethod.Put && response.Content.Headers.ContentType?.MediaType == "text/plain")
            {
                return JsonSerializer.SerializeToElement(raw);
            }
            if (TryProperty(root, "isSuccess", out var success))
            {
                if (success.ValueKind != JsonValueKind.True)
                    throw new TipaxException("تیپاکس درخواست را تأیید نکرد.",
                        mutation && (success.ValueKind != JsonValueKind.False ||
                            string.Equals(GetString(root, "statusCode"), "DuplicateTraceCode", StringComparison.OrdinalIgnoreCase)));
                if (TryProperty(root, "data", out var data) && data.ValueKind != JsonValueKind.Null) return data;
                return root;
            }
            return root;
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested || mutation)
        {
            throw new TipaxException(ConnectionError, mutation);
        }
        catch (HttpRequestException) { throw new TipaxException(ConnectionError, mutation); }
        catch (JsonException) { throw new TipaxException(InvalidResponse, mutation); }
    }

    internal async Task<(int Origin, int Destination)> CitiesAsync(ShippingProviderQuoteRequest request, CancellationToken ct)
    {
        var catalog = _catalog;
        if (catalog == null || catalog.Expires <= DateTimeOffset.UtcNow)
        {
            await _citiesLock.WaitAsync(ct);
            try
            {
                catalog = _catalog;
                if (catalog == null || catalog.Expires <= DateTimeOffset.UtcNow)
                {
                    var rows = await CallAsync(HttpMethod.Get, "Cities/plusstate", null, ct);
                    if (rows.ValueKind != JsonValueKind.Array) throw new TipaxException(InvalidResponse);
                    var cities = rows.EnumerateArray()
                        .Select(row => new TipaxCity(GetInt(row, "id"), NormalizePlace(GetString(row, "title")),
                            NormalizePlace(GetString(row, "stateTitle"))))
                        .Where(city => city.Id > 0 && city.Title.Length > 0 && city.State.Length > 0).ToArray();
                    if (cities.Length == 0) throw new TipaxException(InvalidResponse);
                    catalog = _catalog = new Catalog(cities, DateTimeOffset.UtcNow.AddHours(6));
                }
            }
            finally { _citiesLock.Release(); }
        }
        return (Resolve(catalog.Cities, request.OriginCityName, request.OriginStateName),
            Resolve(catalog.Cities, request.DestinationCityName, request.DestinationStateName));
    }

    private sealed record TipaxCity(int Id, string Title, string State);
    private static int Resolve(TipaxCity[] cities, string title, string state)
    {
        var cityTitle = NormalizePlace(title);
        var stateTitle = NormalizePlace(state);
        var matches = cities.Where(c => c.Title == cityTitle && c.State == stateTitle).Select(c => c.Id).Distinct().Take(2).ToArray();
        if (matches.Length != 1) throw new TipaxException("شهر و استان آدرس در فهرست تیپاکس به‌طور یکتا پیدا نشد.");
        return matches[0];
    }

    private static string NormalizePlace(string name) => new string((name ?? "").Normalize(NormalizationForm.FormKC)
        .Replace('ي', 'ی').Replace('ى', 'ی').Replace('ك', 'ک')
        .Where(c => !char.IsWhiteSpace(c) && c != '\u0640' &&
                    char.GetUnicodeCategory(c) is not (UnicodeCategory.Format or UnicodeCategory.NonSpacingMark))
        .ToArray());

    public async Task<TipaxTrackingResult> TrackAsync(string traceCode, string trackingCode, CancellationToken cancellationToken = default)
    {
        bool byBarcode = !string.IsNullOrWhiteSpace(trackingCode);
        if ((byBarcode && !ValidReference(trackingCode)) || (!byBarcode && !ValidReference(traceCode))) return null;
        var rows = byBarcode
            ? await CallAsync(HttpMethod.Post, "Tracking/ByTrackingCode", new[] { trackingCode }, cancellationToken)
            : await CallAsync(HttpMethod.Post, "Tracking/BySecondaryTraceCode/" + Uri.EscapeDataString(traceCode), null, cancellationToken);
        if (rows.ValueKind != JsonValueKind.Array || rows.GetArrayLength() != 1) return null;
        var parcel = rows[0];
        var code = GetString(parcel, "trackingCode");
        if (!ValidReference(code) || (byBarcode && code != trackingCode)) return null;
        var primaryTrace = GetString(parcel, "traceCode");
        var secondaryTrace = GetString(parcel, "secondaryTraceCode");
        // Both tracking routes return OmTrackingListDto whose two trace fields are nullable.
        // The second route is already keyed by our unique trace. A single result may omit its echo,
        // but a contradictory echo, a different requested barcode or multiple packages is ambiguous.
        if (!string.IsNullOrEmpty(traceCode) &&
            ((!string.IsNullOrEmpty(primaryTrace) && primaryTrace != traceCode) ||
             (!string.IsNullOrEmpty(secondaryTrace) && secondaryTrace != traceCode))) return null;
        return new TipaxTrackingResult(traceCode ?? secondaryTrace ?? primaryTrace,
            code, GetInt(parcel, "statusId"), GetString(parcel, "status"), GetString(parcel, "orderId"));
    }

    internal static bool ValidReference(string value) => !string.IsNullOrWhiteSpace(value) && value.Length <= 120 &&
        value.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');

    internal static bool TryProperty(JsonElement el, string key, out JsonElement value)
    {
        if (el.ValueKind == JsonValueKind.Object)
            foreach (var p in el.EnumerateObject())
                if (p.Name.Equals(key, StringComparison.OrdinalIgnoreCase)) { value = p.Value; return true; }
        value = default;
        return false;
    }
    internal static string GetString(JsonElement el, string key) =>
        TryProperty(el, key, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
    internal static int GetInt(JsonElement el, string key) =>
        TryProperty(el, key, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out int i) ? i : 0;
}
