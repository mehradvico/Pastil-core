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
    // Singleton: serialize delivery to the group. Like panel push, this queue is best-effort/in-memory.
    public sealed class TelegramNoticeService : ITelegramNoticeService
    {
        public const string HttpClientName = "TelegramNotices";
        private readonly IHttpClientFactory _clients;
        private readonly IConfiguration _configuration;
        private readonly ILogger<TelegramNoticeService> _logger;
        private readonly SemaphoreSlim _gate = new(1, 1);
        private sealed record Destination(Uri Endpoint, string RelaySecret, long ChatId, int ThreadId);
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
                endpoint = new Uri($"https://api.telegram.org/bot{token.Trim()}/sendMessage");
            }
            return new Destination(endpoint, relaySecret, chatId, threadId);
        }

        public void QueueNotice(long noticeId, string title, string message, string navigationUrl = null, NoticeImportance importance = NoticeImportance.Normal)
        {
            var destination = GetDestination();
            if (destination == null)
                return;
            var text = string.IsNullOrEmpty(title) ? message : string.IsNullOrEmpty(message) ? title : title + "\n\n" + message;
            if (string.IsNullOrEmpty(text))
                return;
            var linkText = "\n\nمشاهده در پنل:\n" + BuildPanelUrl(navigationUrl);
            var importanceText = importance switch
            {
                NoticeImportance.Critical => "🔴 بحرانی\n\n",
                NoticeImportance.Important => "🟠 مهم\n\n",
                _ => "🟢 عادی\n\n"
            };

            _ = Task.Run(async () =>
            {
                await _gate.WaitAsync();
                try
                {
                    using var client = _clients.CreateClient(HttpClientName);
                    for (var start = 0; start < text.Length;)
                    {
                        // Keep the importance on every part and the complete link on the final part.
                        var length = Math.Min(4096 - linkText.Length - importanceText.Length, text.Length - start);
                        if (start + length < text.Length && char.IsHighSurrogate(text[start + length - 1]))
                            length--;
                        var part = importanceText + text.Substring(start, length);
                        if (start + length == text.Length)
                            part += linkText;
                        if (!await SendAsync(client, destination, part, noticeId.ToString(CultureInfo.InvariantCulture)))
                            break;
                        start += length;
                    }
                }
                catch (Exception ex)
                {
                    // Never log exceptions or request URLs: the Telegram URL contains the token.
                    _logger.LogWarning("Telegram notice {NoticeId} failed ({ExceptionType})", noticeId, ex.GetType().Name);
                }
                finally
                {
                    _gate.Release();
                }
            });
        }

        public async Task SendFeedReportAsync(string text, IReadOnlyList<TelegramTextEntity> entities, CancellationToken ct)
        {
            var destination = GetDestination() ?? throw new InvalidOperationException("Telegram feed destination is not configured.");
            await _gate.WaitAsync(ct);
            try
            {
                using var client = _clients.CreateClient(HttpClientName);
                if (!await SendAsync(client, destination, text, "daily-feed", entities, ct))
                    throw new InvalidOperationException("Telegram did not confirm delivery of the daily feed report.");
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

        private async Task<bool> SendAsync(HttpClient client, Destination destination, string text, string messageKey,
            IReadOnlyList<TelegramTextEntity> entities = null, CancellationToken ct = default)
        {
            var direct = destination.RelaySecret == null;
            var payload = JsonSerializer.Serialize(new
            {
                chat_id = direct ? (long?)destination.ChatId : null,
                message_thread_id = direct ? (int?)destination.ThreadId : null,
                text,
                entities
            }, PayloadOptions);
            for (var attempt = 0; attempt < 3; attempt++)
            {
                var delay = TimeSpan.FromSeconds(2 * (attempt + 1));
                try
                {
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
                    if (response.IsSuccessStatusCode && body.RootElement.TryGetProperty("ok", out var ok) && ok.ValueKind == JsonValueKind.True)
                    {
                        // Stay below Telegram's group rate limit (20 messages/minute).
                        await Task.Delay(TimeSpan.FromSeconds(3.1));
                        return true;
                    }
                    if ((int)response.StatusCode == 429
                        && body.RootElement.TryGetProperty("parameters", out var parameters)
                        && parameters.TryGetProperty("retry_after", out var retryAfter)
                        && retryAfter.TryGetInt32(out var seconds))
                    {
                        if (seconds > 300)
                            break;
                        delay = TimeSpan.FromSeconds(Math.Max(1, seconds));
                    }
                    else if ((int)response.StatusCode != 429 && (int)response.StatusCode < 500)
                    {
                        _logger.LogWarning("Telegram rejected message {MessageKey} (HTTP {StatusCode})", messageKey, (int)response.StatusCode);
                        return false;
                    }
                }
                catch (Exception ex) when (ex is HttpRequestException || ex is OperationCanceledException || ex is JsonException)
                {
                    ct.ThrowIfCancellationRequested();
                    _logger.LogWarning("Telegram message {MessageKey} attempt {Attempt} failed ({ExceptionType})", messageKey, attempt + 1, ex.GetType().Name);
                }
                if (attempt < 2)
                    await Task.Delay(delay, ct);
            }
            _logger.LogWarning("Telegram delivery exhausted retries for message {MessageKey}", messageKey);
            return false;
        }
    }
}
