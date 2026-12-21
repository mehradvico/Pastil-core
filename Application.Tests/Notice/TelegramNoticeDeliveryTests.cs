using Application.Services.Setting.NoticeSrv;
using Entities.Entities;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using System.Net;
using System.Text.Json;
using Xunit;

namespace Application.Tests.Notice;

public class TelegramNoticeDeliveryTests
{
    [Theory]
    [InlineData(NoticeTypeLabels.GroomerReserveRegistered, NoticeImportance.Normal, true)]
    [InlineData(NoticeTypeLabels.GroomerReserveRegistered, NoticeImportance.Important, false)]
    [InlineData(NoticeTypeLabels.GroomerReserveRegistered, NoticeImportance.Critical, false)]
    public async Task RetriedNoticeKeepsNotificationSettingAndPanelLink(string noticeTypeLabel, NoticeImportance importance, bool silent)
    {
        using var relay = new RecordingTelegramClient(failFirstAttempt: true);
        var settings = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["NoticeTelegram:RelayUrl"] = "https://relay.example/",
            ["NoticeTelegram:RelaySecret"] = "unit-test"
        }).Build();
        var sender = new TelegramNoticeService(relay, settings, NullLogger<TelegramNoticeService>.Instance);
        Task<TimeSpan?> Send() => sender.SendNoticeAsync(1, "رزرو جدید آرایشگاه", "ثبت شد.",
            "/admin/groomerreserve/detail-1", noticeTypeLabel, importance, CancellationToken.None);

        Assert.Equal(TimeSpan.FromMinutes(2), await Send());
        Assert.Null(await Send());
        Assert.Equal(2, relay.Payloads.Count);
        Assert.Equal(relay.Payloads[0], relay.Payloads[1]);
        using var document = JsonDocument.Parse(relay.Payloads[0]);
        Assert.Equal(silent, document.RootElement.GetProperty("disable_notification").GetBoolean());
        var text = document.RootElement.GetProperty("text").GetString()!;
        var link = Assert.Single(document.RootElement.GetProperty("entities").EnumerateArray());
        Assert.DoesNotContain("detail-1", text);
        Assert.Equal("text_link", link.GetProperty("type").GetString());
        Assert.Equal("https://panel.pastil.pet/admin/groomerreserve/detail-1", link.GetProperty("url").GetString());
        Assert.Equal("مشاهده در پنل", text.Substring(link.GetProperty("offset").GetInt32(), link.GetProperty("length").GetInt32()));
    }

    [Fact]
    public async Task AQueuedIndividualRegistrationIsSkipped()
    {
        using var relay = new RecordingTelegramClient();
        var settings = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["NoticeTelegram:RelayUrl"] = "https://relay.example/",
            ["NoticeTelegram:RelaySecret"] = "unit-test"
        }).Build();
        var sender = new TelegramNoticeService(relay, settings, NullLogger<TelegramNoticeService>.Instance);

        var retry = await sender.SendNoticeAsync(1, "ثبت‌نام کاربر", "کاربر جدید ثبت‌نام کرد.",
            "/admin/user/profile-1", NoticeTypeLabels.UserRegistered, NoticeImportance.Critical, CancellationToken.None);

        Assert.Null(retry);
        Assert.Empty(relay.Payloads);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(HttpStatusCode.RequestTimeout)]
    [InlineData(HttpStatusCode.BadGateway)]
    public async Task AFeedMilestoneRetriesUntilTelegramAcknowledgesIt(HttpStatusCode? failureStatus)
    {
        using var relay = new RecordingTelegramClient(failFirstAttempt: true, failureStatus: failureStatus);
        var settings = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["NoticeTelegram:RelayUrl"] = "https://relay.example/",
            ["NoticeTelegram:RelaySecret"] = "unit-test"
        }).Build();
        var sender = new TelegramNoticeService(relay, settings, NullLogger<TelegramNoticeService>.Instance);

        Task<TimeSpan?> Send() => sender.SendFeedMilestoneAsync(800, "۸۰۰ تا پاستیلی شدیم!", [], CancellationToken.None);

        Assert.Equal(TimeSpan.FromMinutes(2), await Send());
        Assert.Null(await Send());
        Assert.Equal(2, relay.Payloads.Count);
        Assert.Equal(relay.Payloads[0], relay.Payloads[1]);
        using var document = JsonDocument.Parse(relay.Payloads[0]);
        Assert.False(document.RootElement.GetProperty("disable_notification").GetBoolean());
    }

    [Fact]
    public async Task DirectDailyReportIsSilent()
    {
        using var client = new RecordingTelegramClient();
        var settings = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["NoticeTelegram:BotToken"] = "unit-test",
            ["NoticeTelegram:ChatId"] = "-100123",
            ["NoticeTelegram:ThreadId"] = "42"
        }).Build();
        var sender = new TelegramNoticeService(client, settings, NullLogger<TelegramNoticeService>.Instance);

        await sender.SendFeedReportAsync("گزارش شبانه", [], CancellationToken.None);

        using var document = JsonDocument.Parse(Assert.Single(client.Payloads));
        Assert.Equal(42, document.RootElement.GetProperty("message_thread_id").GetInt32());
        Assert.True(document.RootElement.GetProperty("disable_notification").GetBoolean());
    }

    private sealed class RecordingTelegramClient(bool failFirstAttempt = false, HttpStatusCode? failureStatus = null) : HttpMessageHandler, IHttpClientFactory
    {
        public List<string> Payloads { get; } = new();
        public HttpClient CreateClient(string name) => new(this, disposeHandler: false);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Payloads.Add(await request.Content!.ReadAsStringAsync(ct));
            if (failFirstAttempt && Payloads.Count == 1)
            {
                if (failureStatus is { } status)
                    return new HttpResponseMessage(status) { Content = new StringContent("""{"ok":false}""") };
                throw new TaskCanceledException();
            }
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("""{"ok":true}""") };
        }
    }
}
