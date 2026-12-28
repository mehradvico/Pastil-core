using Application.Common.Security;
using Application.Common.Configuration;
using Application.Configures;
using Application.Common.Enumerable;
using File.Middleware;
using Application.Services.Accounting.UserTokenSrv.Iface;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc.Razor;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using Persistence.Context;
using Application.Common.Interface;
using System.Text;
using System.Threading.RateLimiting;
using Utility.Observability;

DotEnvLoader.Load();

var builder = WebApplication.CreateBuilder(args);
SecretConfiguration.Apply(builder.Configuration, "PASTIL_FILE_CONNECTION");

var otlpEndpoint = builder.Configuration["Observability:OtlpEndpoint"];
if (string.IsNullOrWhiteSpace(otlpEndpoint))
    otlpEndpoint = Environment.GetEnvironmentVariable("OTEL_EXPORTER_OTLP_ENDPOINT");

builder.Services.AddPastilOpenTelemetry(
    serviceName: "pastil-file",
    environmentName: builder.Environment.EnvironmentName,
    otlpEndpoint: otlpEndpoint,
    traceSampleRatio: builder.Configuration.GetValue<double?>("Observability:TraceSampleRatio") ?? 0.10);

var allowedCorsOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>()
    ?.Where(origin => Uri.TryCreate(origin, UriKind.Absolute, out _))
    .Distinct(StringComparer.OrdinalIgnoreCase)
    .ToArray()
    ?? [
        "http://localhost:3000",
        "http://localhost:3001",
        "https://panel.pastil.pet",
        "https://app.pastil.pet",
        "https://pastil.pet",
        "https://www.pastil.pet"
    ];

builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new OpenApiInfo { Title = "MehradVico.Api", Version = "v1" });
    var security = new OpenApiSecurityScheme
    {
        Name = "JWT Auth",
        Description = Resource.Notification.PleaseEnterTheToken,
        In = ParameterLocation.Header,
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        Reference = new OpenApiReference
        {
            Id = JwtBearerDefaults.AuthenticationScheme,
            Type = ReferenceType.SecurityScheme
        }
    };
    c.AddSecurityDefinition(security.Reference.Id, security);
    c.AddSecurityRequirement(new OpenApiSecurityRequirement
                {
                    { security , new string[]{ } }
                });


});
builder.Services.AddControllers().AddViewLocalization(LanguageViewLocationExpanderFormat.Suffix)
                .AddDataAnnotationsLocalization();
builder.Services.AddDbContext<IDataBaseContext, DataBaseContext>(options =>
    options.UseSqlServer(builder.Configuration["connection"],
        sql => sql.UseNetTopologySuite().UseParameterizedCollectionMode(ParameterTranslationMode.Parameter)));
builder.Services.AddHealthChecks()
    .AddCheck<File.Health.DatabaseHealthCheck>("database", tags: ["ready"]);
builder.Services.AddApplicationServices();

builder.Services.AddAuthorization(options => options.AddPolicy(
    "AdminOnly",
    policy => policy.RequireAuthenticatedUser().RequireAssertion(context =>
        context.Resource is HttpContext http &&
        http.Items.TryGetValue(SuperAdminIdentity.AdminAreaPermissionItemKey, out var granted) &&
        granted is true)));

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("PictureUpload", context =>
        RateLimitPartition.GetTokenBucketLimiter(
            UploadPartitionKey(context),
            _ => new TokenBucketRateLimiterOptions
            {
                // The AI table-import flow can upload 40 screenshots in one request.
                // Leave room for that legitimate burst, while preventing an account
                // from continuously consuming image processing capacity.
                TokenLimit = 45,
                TokensPerPeriod = 9,
                ReplenishmentPeriod = TimeSpan.FromMinutes(1),
                AutoReplenishment = true,
                QueueLimit = 0
            }));
    options.AddPolicy("FileUpload", context =>
        RateLimitPartition.GetTokenBucketLimiter(
            UploadPartitionKey(context),
            _ => new TokenBucketRateLimiterOptions
            {
                TokenLimit = 8,
                TokensPerPeriod = 4,
                ReplenishmentPeriod = TimeSpan.FromMinutes(5),
                AutoReplenishment = true,
                QueueLimit = 0
            }));
});

builder.Services.AddCors(options => options.AddPolicy("TrustedOrigins", policy => policy
    .WithOrigins(allowedCorsOrigins)
    .AllowAnyHeader()
    .AllowAnyMethod()));

builder.Services.AddAuthentication(Options =>
{
    Options.DefaultSignInScheme = JwtBearerDefaults.AuthenticationScheme;
    Options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
    Options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
})
         .AddJwtBearer(configureOptions =>
         {
             configureOptions.TokenValidationParameters = new TokenValidationParameters()
             {
                 ValidIssuer = builder.Configuration["JWtConfig:issuer"],
                 ValidAudience = builder.Configuration["JWtConfig:audience"],
                 IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(builder.Configuration["JWtConfig:Key"] ?? throw new InvalidOperationException("JWT signing key is not configured."))),
                 ValidateIssuerSigningKey = true,
                 ValidateLifetime = true,
                 ValidateIssuer = true,
                 ValidateAudience = true,
                 RequireExpirationTime = true,
                 RequireSignedTokens = true,
                 // فقط HS256 (الگوریتمی که خودمان با آن امضا می‌کنیم)؛ الگوریتم‌های دیگر/none رد می‌شوند
                 ValidAlgorithms = new[] { SecurityAlgorithms.HmacSha256 },
                 // پیش‌فرض ۵ دقیقه بود و هر توکن را عملاً ۵ دقیقه بیشتر زنده نگه می‌داشت؛ بررسی دقیق‌تر انقضا در دیتابیس (CheckUser) هم هست
                 ClockSkew = TimeSpan.FromSeconds(30),

             };
             configureOptions.SaveToken = true;
             configureOptions.Events = new JwtBearerEvents
             {
                 OnAuthenticationFailed = context =>
                 {
                     var tokenValidatorService = context.HttpContext.RequestServices.GetRequiredService<IOnTokenNotValidService>();
                     return tokenValidatorService.Execute(context);

                 },
                 OnTokenValidated = context =>
                 {
                     //log
                     var tokenValidatorService = context.HttpContext.RequestServices.GetRequiredService<IOnTokenValidatedService>();
                     return tokenValidatorService.Execute(context);

                 },
                 OnChallenge = context =>
                 {
                     var tokenValidatorService = context.HttpContext.RequestServices.GetRequiredService<IOnTokenChallenge>();
                     return tokenValidatorService.Execute(context);
                 },
                 OnMessageReceived = context =>
                 {
                     return Task.CompletedTask;

                 },
                 OnForbidden = context =>
                 {
                     return Task.CompletedTask;

                 }
             };

         });
builder.Services.Configure<FormOptions>(x =>
{
    // Individual upload actions may set a smaller ceiling. The global cap is
    // a safe fallback for every future multipart endpoint.
    x.ValueLengthLimit = 1024 * 1024;
    x.MultipartBodyLengthLimit = 80 * 1024 * 1024;
});

var app = builder.Build();
app.UseBackendSecurityHeaders();
app.UseUnhandledExceptionResult();
Application.Common.Helpers.ExceptionResultHelper.Initialize(app.Services.GetRequiredService<ILoggerFactory>());


if (app.Environment.IsDevelopment())
{

}
else
{
    app.UseHsts();
}
// This package is supplied by the release build, outside all public upload directories.
var androidPackage = Path.Combine(app.Environment.ContentRootPath, "AndroidRelease", "pastil-android.apk");
// The APK is immutable within each deployment. A strong validator lets Android resume
// a partial download while ensuring that bytes from different releases cannot be mixed.
Microsoft.Net.Http.Headers.EntityTagHeaderValue? androidPackageTag = null;
if (System.IO.File.Exists(androidPackage))
{
    using var packageStream = System.IO.File.OpenRead(androidPackage);
    var digest = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(packageStream));
    androidPackageTag = new Microsoft.Net.Http.Headers.EntityTagHeaderValue($"\"{digest}\"");
}
app.Map("/downloads", downloads => downloads.Run(async context =>
{
    context.Response.Headers.CacheControl = "no-store";
    if (context.Request.Path.Value != "/pastil-android.apk" || !System.IO.File.Exists(androidPackage))
    {
        context.Response.StatusCode = StatusCodes.Status404NotFound;
        return;
    }
    if (!HttpMethods.IsGet(context.Request.Method) && !HttpMethods.IsHead(context.Request.Method))
    {
        context.Response.Headers.Allow = "GET, HEAD";
        context.Response.StatusCode = StatusCodes.Status405MethodNotAllowed;
        return;
    }
    context.Response.Headers["Content-Security-Policy"] = "default-src 'none'; frame-ancestors 'none'";
    await Results.File(androidPackage, "application/vnd.android.package-archive", "pastil-android.apk",
        entityTag: androidPackageTag, enableRangeProcessing: true).ExecuteAsync(context);
}));
app.UseStaticFiles(new StaticFileOptions
{
    // فایل‌های آپلودی روی origin عمومی سرو می‌شوند؛ مرورگر نباید نوع محتوا را حدس بزند (MIME sniffing → اجرای HTML/JS)
    OnPrepareResponse = ctx => ctx.Context.Response.Headers["X-Content-Type-Options"] = "nosniff"
});
// Fallback برای فایل‌هایی که فقط روی Object Storage هستند (آپلودهای بعد از مهاجرت فاز ۳):
// اگر UseStaticFiles چیزی روی دیسک محلی پیدا نکرد (404)، همان مسیر نسبی را به‌عنوان
// key از باکت لیارا می‌خواند - فایل‌های قدیمی که هنوز روی دیسک هستند از این مسیر رد نمی‌شوند.
app.Use(async (context, next) =>
{
    await next();

    if (context.Response.StatusCode != StatusCodes.Status404NotFound
        || !HttpMethods.IsGet(context.Request.Method))
        return;

    var path = context.Request.Path.Value?.TrimStart('/');
    if (string.IsNullOrEmpty(path)
        || !(path.StartsWith("StaticFile/", StringComparison.OrdinalIgnoreCase)
             || path.StartsWith("Media/", StringComparison.OrdinalIgnoreCase)))
        return;

    var storage = context.RequestServices.GetRequiredService<Application.Common.Storage.IObjectStorageService>();
    if (!storage.IsConfigured)
        return;

    // Range (مثل UseStaticFiles برای فایل‌های روی دیسک): Safari/iOS ویدیو را فقط با پاسخ 206 پخش می‌کند.
    // فقط یک بازه پشتیبانی می‌شود؛ درخواست چندبازه‌ای کل فایل را با 200 می‌گیرد (مجاز طبق RFC 9110).
    string? byteRange = null;
    var range = context.Request.GetTypedHeaders().Range;
    if (range != null && string.Equals(range.Unit.Value, "bytes", StringComparison.OrdinalIgnoreCase) && range.Ranges.Count == 1)
    {
        var single = range.Ranges.First();
        byteRange = $"bytes={single.From}-{single.To}";
    }

    var file = await storage.TryGetAsync(path, byteRange, context.RequestAborted);
    if (file == null)
        return;

    await using (file.Content)
    {
        context.Response.Headers["X-Content-Type-Options"] = "nosniff";
        context.Response.Headers.AcceptRanges = "bytes";
        if (file.RangeNotSatisfiable)
        {
            context.Response.StatusCode = StatusCodes.Status416RangeNotSatisfiable;
            return;
        }

        context.Response.StatusCode = file.ContentRange != null ? StatusCodes.Status206PartialContent : StatusCodes.Status200OK;
        if (file.ContentRange != null)
            context.Response.Headers.ContentRange = file.ContentRange;
        if (file.ContentLength.HasValue)
            context.Response.ContentLength = file.ContentLength;
        context.Response.ContentType = string.IsNullOrWhiteSpace(file.ContentType) ? "application/octet-stream" : file.ContentType;
        await file.Content.CopyToAsync(context.Response.Body, context.RequestAborted);
    }
});
app.UseHttpsRedirection();
app.UseRouting();
app.UseCors("TrustedOrigins");
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();
app.MapHealthChecks("/health/live", new HealthCheckOptions
{
    Predicate = _ => false,
    ResponseWriter = WriteHealthCheckResponseAsync
}).AllowAnonymous();
app.MapHealthChecks("/health/ready", new HealthCheckOptions
{
    Predicate = check => check.Tags.Contains("ready"),
    ResponseWriter = WriteHealthCheckResponseAsync
}).AllowAnonymous();
app.MapControllers();
app.UseSwaggerAccessControl();
app.UseSwagger();
app.UseSwaggerUI(c =>
{
    c.SwaggerEndpoint("/swagger/v1/swagger.json", "v1");
});
app.Run();

static string UploadPartitionKey(HttpContext context)
{
    var userId = context.User.FindFirst("UserId")?.Value;
    return !string.IsNullOrWhiteSpace(userId)
        ? $"user:{userId}"
        : $"ip:{context.Connection.RemoteIpAddress?.ToString() ?? "unknown"}";
}

static Task WriteHealthCheckResponseAsync(HttpContext context, HealthReport report)
{
    context.Response.ContentType = "application/json; charset=utf-8";
    return context.Response.WriteAsJsonAsync(new
    {
        status = report.Status.ToString(),
        checks = report.Entries.ToDictionary(
            entry => entry.Key,
            entry => new
            {
                status = entry.Value.Status.ToString(),
                description = entry.Value.Description
            })
    }, cancellationToken: context.RequestAborted);
}
