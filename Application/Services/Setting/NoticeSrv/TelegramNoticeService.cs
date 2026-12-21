using Application.Services.Setting.NoticeSrv.Iface;
using Entities.Entities;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;

namespace Application.Services.Setting.NoticeSrv
{
    public sealed class TelegramNoticeService : ITelegramNoticeService
    {
        public const string HttpClientName = "TelegramNotices";
        private readonly IHttpClientFactory _clients;
        private readonly IConfiguration _configuration;
        private readonly ILogger<TelegramNoticeService> _logger;
        private readonly SemaphoreSlim _gate = new(1, 1);
        private DateTime _nextSendUtc;
        private sealed record Destination(Uri Endpoint, string RelaySecret, long ChatId, int? ThreadId);
        private static readonly JsonSerializerOptions PayloadOptions = new()
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
        };

        public TelegramNoticeService(IHttpClientFactory clients, IConfiguration configuration, ILogger<TelegramNoticeService> logger)
        {
            _clients = clients;
            _configuration = configuration;
            _logger = logger;
        }

        private Destination GetDestination()
        {
            var token = _configuration["NoticeTelegram:BotToken"];
            var relayUrl = _configuration["NoticeTelegram:RelayUrl"];
            string relaySecret = null;
            Uri endpoint;
            long chatId = 0;
            int threadId = 0;
            if (!string.IsNullOrWhiteSpace(relayUrl))
            {
                relaySecret = _configuration["NoticeTelegram:RelaySecret"];
                if (string.IsNullOrWhiteSpace(relaySecret)
                    || !Uri.TryCreate(relayUrl.Trim(), UriKind.Absolute, out endpoint)
                    || endpoint.Scheme != Uri.UriSchemeHttps || !string.IsNullOrEmpty(endpoint.UserInfo)
                    || !string.IsNullOrEmpty(endpoint.Query) || !string.IsNullOrEmpty(endpoint.Fragment))
                {
                    _logger.LogWarning("Telegram relay settings are incomplete or invalid");
                    return null;
                }
                relaySecret = relaySecret.Trim();
            }
            else
            {
                if (string.IsNullOrWhiteSpace(token)
                    || !long.TryParse(_configuration["NoticeTelegram:ChatId"], NumberStyles.Integer, CultureInfo.InvariantCulture, out chatId)
                    || !int.TryParse(_configuration["NoticeTelegram:ThreadId"], out threadId) || threadId <= 0)
                    return null;
                if (!Uri.TryCreate($"https://api.telegram.org/bot{token.Trim()}/sendMessage", UriKind.Absolute, out endpoint))
                    return null;
            }
            return new Destination(endpoint, relaySecret, chatId, threadId);
        }

        public bool IsConfigured => GetDestination() != null;

        public async Task<TimeSpan?> SendNoticeAsync(long noticeId, string title, string message, string navigationUrl,
            string noticeTypeLabel, NoticeImportance importance, CancellationToken ct)
        {
            if (noticeTypeLabel == NoticeTypeLabels.UserRegistered)
                return null;
            var destination = GetDestination();
            if (destination == null)
                return TimeSpan.FromMinutes(5);
            var text = string.IsNullOrEmpty(title) ? message : string.IsNullOrEmpty(message) ? title : title + "\n\n" + message;
            var importanceText = importance switch
            {
                NoticeImportance.Critical => "🔴 بحرانی\n\n",
                NoticeImportance.Important => "🟠 مهم\n\n",
                _ => "🟢 عادی\n\n"
            };
            const string linkText = "مشاهده در پنل";
            var prefix = importanceText + text + "\n\n";
            var links = new[] { new TelegramTextEntity("text_link", prefix.Length, linkText.Length, BuildPanelUrl(navigationUrl)) };
            var silent = importance is not (NoticeImportance.Important or NoticeImportance.Critical);

            await _gate.WaitAsync(ct);
            try
            {
                using var client = _clients.CreateClient(HttpClientName);
                return await SendToFeedAsync(client, destination, prefix + linkText,
                    noticeId.ToString(CultureInfo.InvariantCulture), links, TimeSpan.FromMinutes(2), ct, silent);
            }
            finally
            {
                _gate.Release();
            }
        }

        public async Task SendFeedReportAsync(string text, IReadOnlyList<TelegramTextEntity> entities, CancellationToken ct)
        {
            var destination = GetDestination() ?? throw new InvalidOperationException("Telegram feed destination is not configured.");
            await _gate.WaitAsync(ct);
            try
            {
                using var client = _clients.CreateClient(HttpClientName);
                for (var attempt = 1; attempt <= 3; attempt++)
                {
                    var delay = await SendToFeedAsync(client, destination, text, "daily-feed", entities, TimeSpan.FromSeconds(2 * attempt), ct);
                    if (delay == null)
                        return;
                    if (attempt == 3 || delay > TimeSpan.FromMinutes(5))
                        break;
                    await Task.Delay(delay.Value, ct);
                }
                throw new InvalidOperationException("Telegram did not confirm delivery of the daily feed report.");
            }
            finally
            {
                _gate.Release();
            }
        }

        public async Task<TimeSpan?> SendFeedMilestoneAsync(long milestone, string text, IReadOnlyList<TelegramTextEntity> entities, CancellationToken ct)
        {
            var destination = GetDestination();
            if (destination == null)
                return TimeSpan.FromMinutes(5);

            await _gate.WaitAsync(ct);
            try
            {
                using var client = _clients.CreateClient(HttpClientName);
                var messageKey = "user-milestone-" + milestone.ToString(CultureInfo.InvariantCulture);
                return await SendToFeedAsync(client, destination, text, messageKey, entities, TimeSpan.FromMinutes(2), ct, silent: false);
            }
            finally
            {
                _gate.Release();
            }
        }

        private static string BuildPanelUrl(string navigationUrl)
        {
            var panel = new Uri("https://panel.pastil.pet");
            const string fallback = "https://panel.pastil.pet/admin/notice";
            if (string.IsNullOrWhiteSpace(navigationUrl)
                || navigationUrl.Contains('\\')
                || !Uri.TryCreate(panel, navigationUrl.Trim(), out var url)
                || url.Scheme != panel.Scheme || url.Authority != panel.Authority
                || !string.IsNullOrEmpty(url.UserInfo)
                || !(url.AbsolutePath == "/admin" || url.AbsolutePath.StartsWith("/admin/", StringComparison.Ordinal))
                || url.AbsoluteUri.Length > 2000)
                return fallback;
            return url.AbsoluteUri;
        }

        private async Task<TimeSpan?> SendToFeedAsync(HttpClient client, Destination destination, string text, string messageKey,
            IReadOnlyList<TelegramTextEntity> entities, TimeSpan retryDelay, CancellationToken ct, bool silent = true)
        {
            var groupRetry = await SendOnceAsync(client, destination, text, messageKey, entities, retryDelay, ct, silent);
            if (groupRetry.HasValue || destination.RelaySecret != null)
                return groupRetry;

            var privateChat = _configuration["NoticeTelegram:PrivateChatId"];
            if (string.IsNullOrWhiteSpace(privateChat))
                return null;
            if (!long.TryParse(privateChat.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var chatId)
                || chatId <= 0 || chatId == destination.ChatId)
            {
                _logger.LogWarning("NoticeTelegram:PrivateChatId must be a positive numeric chat ID distinct from the group");
                return null;
            }

            var privateDestination = destination with { ChatId = chatId, ThreadId = null };
            var privateMessageKey = messageKey + "-private";
            var privateRetryDelay = TimeSpan.FromSeconds(2);
            using var copyTimeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            copyTimeout.CancelAfter(TimeSpan.FromSeconds(24));
            try
            {
                var retry = await SendOnceAsync(client, privateDestination, text, privateMessageKey,
                    entities, privateRetryDelay, copyTimeout.Token, silent);
                if (retry is { } delay && delay <= TimeSpan.FromSeconds(5))
                {
                    await Task.Delay(delay, copyTimeout.Token);
                    await SendOnceAsync(client, privateDestination, text, privateMessageKey,
                        entities, privateRetryDelay, copyTimeout.Token, silent);
                }
            }
            catch (OperationCanceledException) when (copyTimeout.IsCancellationRequested)
            {
                _logger.LogWarning("Telegram private copy {MessageKey} did not finish in time", messageKey);
            }
            return null;
        }

        private async Task<TimeSpan?> SendOnceAsync(HttpClient client, Destination destination, string text, string messageKey,
            IReadOnlyList<TelegramTextEntity> entities, TimeSpan retryDelay, CancellationToken ct, bool silent = true)
        {
            var direct = destination.RelaySecret == null;
            var payload = JsonSerializer.Serialize(new
            {
                chat_id = direct ? (long?)destination.ChatId : null,
                message_thread_id = direct ? destination.ThreadId : null,
                disable_notification = silent,
                text,
                entities
            }, PayloadOptions);
            try
            {
                var wait = _nextSendUtc - DateTime.UtcNow;
                if (wait > TimeSpan.Zero)
                    await Task.Delay(wait, ct);
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
                timeout.CancelAfter(TimeSpan.FromSeconds(15));
                using var request = new HttpRequestMessage(HttpMethod.Post, destination.Endpoint)
                {
                    Content = new StringContent(payload, Encoding.UTF8, "application/json")
                };
                if (!direct)
                    request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", destination.RelaySecret);
                using var response = await client.SendAsync(request, timeout.Token);
                using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(timeout.Token));
                var result = body.RootElement;
                if (response.IsSuccessStatusCode && result.ValueKind == JsonValueKind.Object
                    && result.TryGetProperty("ok", out var ok) && ok.ValueKind == JsonValueKind.True)
                {
                    _nextSendUtc = DateTime.UtcNow.AddSeconds(3.1);
                    return null;
                }
                _logger.LogWarning("Telegram rejected message {MessageKey} (HTTP {StatusCode})", messageKey, (int)response.StatusCode);
                if ((int)response.StatusCode == 429)
                {
                    if (result.ValueKind == JsonValueKind.Object
                        && result.TryGetProperty("parameters", out var parameters) && parameters.ValueKind == JsonValueKind.Object
                        && parameters.TryGetProperty("retry_after", out var retryAfter)
                        && retryAfter.ValueKind == JsonValueKind.Number
                        && retryAfter.TryGetInt32(out var seconds))
                        return TimeSpan.FromSeconds(Math.Max(1, seconds));
                    return retryDelay;
                }
                var status = (int)response.StatusCode;
                return status == 408 || status >= 500 ? retryDelay : TimeSpan.FromHours(1);
            }
            catch (Exception ex) when (ex is HttpRequestException || ex is OperationCanceledException || ex is JsonException)
            {
                ct.ThrowIfCancellationRequested();
                _logger.LogWarning("Telegram message {MessageKey} failed ({ExceptionType})", messageKey, ex.GetType().Name);
                return retryDelay;
            }
        }
    }
}
