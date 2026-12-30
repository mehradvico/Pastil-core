using Application.Common.Dto.Result;
using Microsoft.AspNetCore.RateLimiting;
using System.Diagnostics;
using System.Globalization;
using System.Threading.RateLimiting;

namespace File.Middleware;

// Bound the whole request, including the database lookup in JWT validation and multipart buffering.
internal sealed class UploadCapacityMiddleware(RequestDelegate next, ILogger<UploadCapacityMiddleware> logger)
{
    private readonly SemaphoreSlim slots = new(12, 12);

    public async Task InvokeAsync(HttpContext context)
    {
        if (!UploadLimits.IsUpload(context))
        {
            await next(context);
            return;
        }

        if (!slots.Wait(0))
        {
            await UploadLimits.RejectAsync(context, 2, context.RequestAborted);
            return;
        }

        var timing = new UploadTiming();
        context.Features.Set(timing);
        try
        {
            await next(context);
        }
        finally
        {
            slots.Release();
            var elapsed = timing.ElapsedMs;
            if (elapsed >= 5000)
                logger.LogWarning(
                    "Slow upload {Endpoint}, {Bytes} bytes. Receive and auth {ReceiveMs} ms, processing {ProcessMs} ms, storage {StorageMs} ms, total {TotalMs} ms",
                    context.Request.RouteValues["controller"], context.Request.ContentLength,
                    timing.Received, timing.Processed - timing.Received, timing.Stored - timing.Processed, elapsed);
        }
    }
}

internal sealed class UploadTiming
{
    private readonly long start = Stopwatch.GetTimestamp();
    public long ElapsedMs => (long)Stopwatch.GetElapsedTime(start).TotalMilliseconds;
    public long? Received { get; set; }
    public long? Processed { get; set; }
    public long? Stored { get; set; }
}

internal static class UploadLimits
{
    public static bool IsUpload(HttpContext context) =>
        context.GetEndpoint()?.Metadata.GetMetadata<EnableRateLimitingAttribute>()?.PolicyName
            is "PictureUpload" or "FileUpload";

    public static void AddUploadLimits(this IServiceCollection services)
    {
        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.OnRejected = async (rejected, ct) =>
            {
                var seconds = rejected.Lease.TryGetMetadata(MetadataName.RetryAfter, out var delay)
                    ? Math.Max(1, (int)Math.Ceiling(delay.TotalSeconds))
                    : 2;
                await RejectAsync(rejected.HttpContext, seconds, ct);
            };

            // Both upload endpoints share the account's concurrent slots.
            options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
                IsUpload(context)
                    ? RateLimitPartition.GetConcurrencyLimiter(Account(context),
                        _ => new ConcurrencyLimiterOptions { PermitLimit = 3, QueueLimit = 0 })
                    : RateLimitPartition.GetNoLimiter("other"));

            // Keep enough burst capacity for the 40-picture table import.
            options.AddPolicy("PictureUpload", context => Bucket(context, 45, 9, 1));
            options.AddPolicy("FileUpload", context => Bucket(context, 8, 4, 5));
            options.AddConcurrencyLimiter("RebuildPictures", limiter =>
            {
                limiter.PermitLimit = 1;
                limiter.QueueLimit = 0;
            });
        });
    }

    private static string Account(HttpContext context) =>
        context.User.FindFirst("UserId")?.Value ?? "unknown";

    private static RateLimitPartition<string> Bucket(HttpContext context, int capacity, int refill, int minutes) =>
        RateLimitPartition.GetTokenBucketLimiter(Account(context), _ => new TokenBucketRateLimiterOptions
        {
            TokenLimit = capacity,
            TokensPerPeriod = refill,
            ReplenishmentPeriod = TimeSpan.FromMinutes(minutes),
            AutoReplenishment = true,
            QueueLimit = 0
        });

    public static Task RejectAsync(HttpContext context, int seconds, CancellationToken ct)
    {
        context.Response.StatusCode = StatusCodes.Status429TooManyRequests;
        context.Response.Headers.RetryAfter = seconds.ToString(CultureInfo.InvariantCulture);
        return context.Response.WriteAsJsonAsync(new BaseResultDto(false,
            $"تعداد درخواست‌های بارگذاری زیاد است. {seconds} ثانیه دیگر دوباره تلاش کنید."), ct);
    }
}
