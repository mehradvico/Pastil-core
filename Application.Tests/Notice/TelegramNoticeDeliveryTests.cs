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
    [Fact]
    public async Task TimeoutLeavesNoticeDueForRetryUntilTelegramAcknowledgesIt()
    {
        using var relay = new TimeoutThenSuccessRelay();
        var settings = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["NoticeTelegram:RelayUrl"] = "https://relay.example/",
            ["NoticeTelegram:RelaySecret"] = "unit-test"
        }).Build();
        var sender = new TelegramNoticeService(relay, settings, NullLogger<TelegramNoticeService>.Instance);
        Task<TimeSpan?> Send() => sender.SendNoticeAsync(1, "رزرو جدید آرایشگاه", "ثبت شد.",
            "/admin/groomerreserve/detail-1", NoticeImportance.Important, CancellationToken.None);

        Assert.Equal(TimeSpan.FromMinutes(2), await Send());
        Assert.Null(await Send());
        Assert.Equal(2, relay.Payloads.Count);
        Assert.Equal(relay.Payloads[0], relay.Payloads[1]);
        using var document = JsonDocument.Parse(relay.Payloads[0]);
        var text = document.RootElement.GetProperty("text").GetString()!;
        var link = Assert.Single(document.RootElement.GetProperty("entities").EnumerateArray());
        Assert.DoesNotContain("detail-1", text);
        Assert.Equal("text_link", link.GetProperty("type").GetString());
        Assert.Equal("https://panel.pastil.pet/admin/groomerreserve/detail-1", link.GetProperty("url").GetString());
        Assert.Equal("مشاهده در پنل", text.Substring(link.GetProperty("offset").GetInt32(), link.GetProperty("length").GetInt32()));
    }

    [Fact]
    public async Task AFeedMilestoneDoesNotRetryWhenTelegramMayHaveReceivedIt()
    {
        using var relay = new TimeoutThenSuccessRelay();
        var settings = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["NoticeTelegram:RelayUrl"] = "https://relay.example/",
            ["NoticeTelegram:RelaySecret"] = "unit-test"
        }).Build();
        var sender = new TelegramNoticeService(relay, settings, NullLogger<TelegramNoticeService>.Instance);

        var retry = await sender.SendFeedMilestoneAsync(700, "۷۰۰ تا پاستیلی شدیم!", [], CancellationToken.None);

        Assert.Null(retry);
        Assert.Single(relay.Payloads);
    }

    private sealed class TimeoutThenSuccessRelay : HttpMessageHandler, IHttpClientFactory
    {
        public List<string> Payloads { get; } = new();
        public HttpClient CreateClient(string name) => new(this, disposeHandler: false);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Payloads.Add(await request.Content!.ReadAsStringAsync(ct));
            if (Payloads.Count == 1)
                throw new TaskCanceledException();
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("""{"ok":true}""") };
        }
    }
}
