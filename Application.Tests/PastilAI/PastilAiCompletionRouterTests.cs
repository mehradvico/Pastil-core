using Application.Services.PastilAISrv.Provider;
using Entities.Entities.PastilAIField;
using Microsoft.Extensions.Options;
using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Xunit;

namespace Application.Tests.PastilAI;

public class PastilAiCompletionRouterTests
{
    // هر تست با حالت تازه‌ی cooldown شروع می‌شود (cooldown استاتیک است)
    public PastilAiCompletionRouterTests() => Application.Services.PastilAISrv.Provider.PastilAiProviderCooldown.Clear();

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Chat_fallback_preserves_instructions_history_and_response_format(bool withImage)
    {
        var provider = ChatProvider();
        var replies = new Queue<HttpResponseMessage>();
        replies.Enqueue(Json(HttpStatusCode.BadGateway, "{}"));
        replies.Enqueue(Json(HttpStatusCode.OK, """{"choices":[{"message":{"content":"invalid"}}]}"""));
        replies.Enqueue(Json(HttpStatusCode.OK,
            """{"choices":[{"message":{"content":"{\"answer\":\"پاسخ\",\"scope\":\"PastilData\",\"productIds\":[12]}"}}]}"""));
        var handler = new StubHandler(_ => replies.Dequeue());
        var router = CreateRouter(handler, provider);
        var request = new PastilAiProviderRequest
        {
            SystemPrompt = "دستور پاستیل و داده‌های داخلی",
            History = { new PastilAiProviderChatMessage { Role = PastilAiMessageRole.Assistant, Content = "پیام قبلی" } },
            UserMessage = "این محصول چطوره؟",
            InputType = withImage ? PastilAiInputType.Image : PastilAiInputType.Text,
            MediaDataUrl = withImage ? "data:image/png;base64,AA==" : null
        };

        var result = await router.CompleteAsync(request, CancellationToken.None);

        var fallback = withImage ? "test-vision" : "test-text";
        var expected = new[] { "primary", "complex", fallback };
        Assert.Equal(expected, result.Attempts.Select(a => a.Model));
        Assert.Equal(expected, handler.Bodies.Select(b => b["model"]!.GetValue<string>()));
        Assert.Equal(fallback, result.Response.Model);
        Assert.Equal(new long[] { 12 }, result.Response.ProductIds);
        var messages = handler.Bodies[0]["messages"]!;
        Assert.Equal("system", messages[0]!["role"]!.GetValue<string>());
        Assert.Equal(request.SystemPrompt, messages[0]!["content"]!.GetValue<string>());
        Assert.Equal("پیام قبلی", messages[1]!["content"]!.GetValue<string>());
        if (withImage)
            Assert.Equal(request.MediaDataUrl, messages[2]!["content"]![1]!["image_url"]!["url"]!.GetValue<string>());
        foreach (var body in handler.Bodies)
        {
            Assert.Equal(messages.ToJsonString(), body["messages"]!.ToJsonString());
            Assert.Equal("json_object", body["response_format"]!["type"]!.GetValue<string>());
        }
        Assert.Equal(0.55, handler.Bodies[0]["temperature"]!.GetValue<double>());
        Assert.False(handler.Bodies[1].ContainsKey("temperature"));
        Assert.Equal(0.55, handler.Bodies[2]["temperature"]!.GetValue<double>());
    }

    [Fact]
    public async Task Complex_request_skips_primary_and_cooldown_only_affects_the_failed_model()
    {
        var calls = 0;
        var handler = new StubHandler(_ => ++calls == 1
            ? Json(HttpStatusCode.TooManyRequests, "{}")
            : Json(HttpStatusCode.OK, """{"choices":[{"message":{"content":"{\"answer\":\"پاسخ\"}"}}]}"""));
        var router = CreateRouter(handler, ChatProvider(), Provider("Other", "https://other.test/v1", 2));
        var request = new PastilAiProviderRequest { SystemPrompt = "system", UserMessage = "مقایسه", PreferComplexModel = true };

        var first = await router.CompleteAsync(request, CancellationToken.None);
        var second = await router.CompleteAsync(request, CancellationToken.None);
        var simple = await router.CompleteAsync(new PastilAiProviderRequest { SystemPrompt = "system", UserMessage = "سلام" }, CancellationToken.None);

        Assert.Equal(new[] { "complex", "test-text" }, first.Attempts.Select(a => a.Model));
        Assert.Equal("Liara", second.Provider);
        Assert.Equal("test-text", Assert.Single(second.Attempts).Model);
        Assert.Equal("primary", Assert.Single(simple.Attempts).Model);
    }

    private static PastilAiProviderDefinition ChatProvider()
    {
        var provider = Provider("Liara", "https://liara.test/v1", 1);
        provider.PrimaryChatModel = new PastilAiChatModel { Id = "primary" };
        provider.ComplexChatModel = new PastilAiChatModel { Id = "complex", UseTemperature = false };
        return provider;
    }

    [Fact]
    public async Task Falls_back_to_next_provider_after_http_failure()
    {
        var handler = new StubHandler(request =>
        {
            if (request.RequestUri!.Host == "first.test")
                return Json(HttpStatusCode.TooManyRequests, """{"error":"rate limited"}""");
            return Json(HttpStatusCode.OK,
                """{"choices":[{"message":{"content":"{\"answer\":\"پاسخ\",\"scope\":\"PetGeneral\",\"isEmergency\":false}"}}],"usage":{"prompt_tokens":5,"completion_tokens":2}}""");
        });
        var router = CreateRouter(handler, Provider("First", "https://first.test/v1", 1), Provider("Second", "https://second.test/v1", 2));

        var result = await router.CompleteAsync(new PastilAiProviderRequest
        {
            SystemPrompt = "system",
            UserMessage = "چرا گربه من زیاد می‌خوابد؟"
        }, CancellationToken.None);

        Assert.True(result.Response.IsSuccess);
        Assert.Equal("Second", result.Provider);
        Assert.Equal(2, result.Attempts.Count);
        Assert.False(result.Attempts[0].Response.IsSuccess);
        Assert.Equal("پاسخ", result.Response.Answer);
    }

    [Fact]
    public async Task Invalid_json_triggers_fallback()
    {
        var call = 0;
        var handler = new StubHandler(_ =>
        {
            call++;
            var content = call == 1 ? "not-json" : """{"answer":"درست","scope":"PastilData","isEmergency":false}""";
            return Json(HttpStatusCode.OK, System.Text.Json.JsonSerializer.Serialize(new
            {
                choices = new[] { new { message = new { content } } }
            }));
        });
        var router = CreateRouter(handler, Provider("First", "https://same.test/v1", 1), Provider("Second", "https://same.test/v1", 2));

        var result = await router.CompleteAsync(new PastilAiProviderRequest
        {
            SystemPrompt = "system",
            UserMessage = "محصول"
        }, CancellationToken.None);

        Assert.True(result.Response.IsSuccess);
        Assert.Equal("Second", result.Provider);
        Assert.Equal("invalid_model_output", result.Attempts[0].Response.ErrorCode);
    }

    [Fact]
    public async Task Image_request_skips_provider_without_vision()
    {
        var handler = new StubHandler(_ => Json(HttpStatusCode.OK,
            """{"choices":[{"message":{"content":"{\"answer\":\"تصویر\",\"scope\":\"PetGeneral\",\"isEmergency\":false}"}}]}"""));
        var textOnly = Provider("TextOnly", "https://text.test/v1", 1);
        textOnly.SupportsImage = false;
        var vision = Provider("Vision", "https://vision.test/v1", 2);
        var router = CreateRouter(handler, textOnly, vision);

        var result = await router.CompleteAsync(new PastilAiProviderRequest
        {
            SystemPrompt = "system",
            UserMessage = "این عکس چیست؟",
            MediaDataUrl = "data:image/png;base64,AA==",
            InputType = Entities.Entities.PastilAIField.PastilAiInputType.Image
        }, CancellationToken.None);

        Assert.True(result.Response.IsSuccess);
        Assert.Equal("Vision", result.Provider);
        Assert.Single(result.Attempts);
    }

    [Fact]
    public async Task Preserves_outside_service_area_flag_for_recommendations()
    {
        var handler = new StubHandler(_ => Json(HttpStatusCode.OK,
            """{"choices":[{"message":{"content":"{\"answer\":\"پانسیون حضوری فقط در شهر تهران ارائه می‌شود.\",\"scope\":\"PastilData\",\"isOutsideServiceArea\":true,\"productIds\":[],\"packageIds\":[],\"productRequest\":null}"}}]}"""));
        var router = CreateRouter(handler, Provider("First", "https://first.test/v1", 1));

        var result = await router.CompleteAsync(new PastilAiProviderRequest
        {
            SystemPrompt = "system",
            UserMessage = "در شیراز هم پانسیون دارید؟"
        }, CancellationToken.None);

        Assert.True(result.Response.IsSuccess);
        Assert.True(result.Response.IsOutsideServiceArea);
    }

    [Fact]
    public async Task Keeps_food_clarification_separate_from_delivery_coverage()
    {
        var handler = new StubHandler(_ => Json(HttpStatusCode.OK,
            """{"choices":[{"message":{"content":"{\"answer\":\"ارسال به کرج با تیپاکس انجام می‌شه. گربه‌ات چند ماهشه؟\",\"scope\":\"PastilData\",\"needsProductClarification\":true,\"isOutsideServiceArea\":false,\"productIds\":[]}"}}]}"""));
        var router = CreateRouter(handler, Provider("First", "https://first.test/v1", 1));
        var result = await router.CompleteAsync(new PastilAiProviderRequest
        {
            SystemPrompt = "system",
            UserMessage = "کرج هستم، غذای گربه از کجا تهیه کنم؟"
        }, CancellationToken.None);
        Assert.True(result.Response.NeedsProductClarification);
        Assert.False(result.Response.IsOutsideServiceArea);
        Assert.Empty(result.Response.ProductIds);
    }

    [Fact]
    public async Task Preserves_provider_registration_intent_for_the_official_guide()
    {
        var handler = new StubHandler(_ => Json(HttpStatusCode.OK,
            """{"choices":[{"message":{"content":"{\"answer\":\"ثبت کسب‌وکار\",\"scope\":\"PastilData\",\"isProviderRegistration\":true}"}}]}"""));
        var router = CreateRouter(handler, Provider("First", "https://first.test/v1", 1));

        var result = await router.CompleteAsync(new PastilAiProviderRequest
        {
            SystemPrompt = "system",
            UserMessage = "چجوری میتونم کارم رو تو پاستیل ثبت کنم؟"
        }, CancellationToken.None);

        Assert.True(result.Response.IsSuccess);
        Assert.True(result.Response.IsProviderRegistration);
    }

    [Fact]
    public async Task Parses_structured_product_and_package_ids()
    {
        var handler = new StubHandler(_ => Json(HttpStatusCode.OK,
            """{"choices":[{"message":{"content":"{\"answer\":\"پیشنهاد\",\"scope\":\"PastilData\",\"isEmergency\":false,\"productIds\":[12,\"13\",12,0],\"packageIds\":[22,23,24,25]}"}}]}"""));
        var router = CreateRouter(handler, Provider("First", "https://first.test/v1", 1));

        var result = await router.CompleteAsync(new PastilAiProviderRequest
        {
            SystemPrompt = "system",
            UserMessage = "برای سگم غذا چی پیشنهاد می‌دی؟"
        }, CancellationToken.None);

        Assert.True(result.Response.IsSuccess);
        Assert.False(result.Response.IsOutsideServiceArea);
        Assert.False(result.Response.IsProviderRegistration);
        Assert.Equal(new long[] { 12, 13 }, result.Response.ProductIds);
        Assert.Equal(new long[] { 22, 23, 24 }, result.Response.PackageIds);
    }

    private static PastilAiCompletionRouter CreateRouter(HttpMessageHandler handler, params PastilAiProviderDefinition[] providers)
    {
        var options = Options.Create(new PastilAiProviderOptions
        {
            RequestTimeoutSeconds = 5,
            Providers = providers.ToList()
        });
        return new PastilAiCompletionRouter(new StubHttpClientFactory(handler), options);
    }

    private static PastilAiProviderDefinition Provider(string name, string baseUrl, int order) => new()
    {
        Name = name,
        Kind = "OpenAI",
        BaseUrl = baseUrl,
        ApiKey = "test-key",
        TextModel = "test-text",
        VisionModel = "test-vision",
        Order = order,
        Enabled = true,
        SupportsImage = true,
        SupportsAudio = true,
        SupportsVideo = true
    };

    private static HttpResponseMessage Json(HttpStatusCode status, string json) => new(status)
    {
        Content = new StringContent(json, Encoding.UTF8, "application/json")
    };

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        public List<JsonObject> Bodies { get; } = new();

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Bodies.Add(JsonNode.Parse(await request.Content!.ReadAsStringAsync(cancellationToken))!.AsObject());
            return responder(request);
        }
    }

    private sealed class StubHttpClientFactory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
    }
}
