using Application.Common.Security;
using Api.Authorization;
using Api.Filters;
using Api.HangFire;
using Api.Health;
using Api.Hubs;
using Api.Middleware;
using Api.Swagger;
using Application.Common.Enumerable;
using Application.Common.Interface;
using Application.Configures;
using Application.Services.CommonSrv.PushNotificationSrv.Iface;
using Application.Services.CommonSrv.PushSubscriptionSrv.Dto;
using Application.Services.PastilAISrv.Provider;
using Application.Services.ProductSrvs.AiProductMatchSrv;
using Application.Services.Setting.NoticeSrv.Iface;
using Hangfire;
using Hangfire.SqlServer;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NetTopologySuite.IO.Converters;
using Persistence.Context;
using Utility.BackgroundTask.Iface;
using Utility.ExternalRequest.Iface;
using Utility.ExternalRequest.Service;
using Utility.Observability;
using Utility.Reflection;
using Utility.Reflection.Iface;

namespace Api.Hosting;

internal static class ApiServiceRegistration
{
    public static void AddApiServices(this WebApplicationBuilder builder)
    {
        var otlpEndpoint = builder.Configuration["Observability:OtlpEndpoint"];
        if (string.IsNullOrWhiteSpace(otlpEndpoint))
            otlpEndpoint = Environment.GetEnvironmentVariable("OTEL_EXPORTER_OTLP_ENDPOINT");

        builder.Services.AddPastilOpenTelemetry(
            serviceName: "pastil-api",
            environmentName: builder.Environment.EnvironmentName,
            otlpEndpoint: otlpEndpoint,
            traceSampleRatio: builder.Configuration.GetValue<double?>("Observability:TraceSampleRatio") ?? 0.10);

        builder.Services.AddOutputCache();
        builder.Services.Configure<ForwardedHeadersOptions>(options =>
            ForwardedHeadersTrust.Apply(options, builder.Configuration));

        builder.AddApiRateLimiting();

        builder.Services.AddSignalR();
        builder.Services.AddSingleton<CallSessionTracker>();
        builder.Services.AddSingleton<Application.Services.ReservationTransferSrv.IVenueCallActivity>(sp => sp.GetRequiredService<CallSessionTracker>());
        builder.Services.AddSingleton<CallDurationRecorder>();
        builder.Services.AddSingleton<CallWindowScheduler>();
        builder.Services.AddSingleton<Api.Services.TarantulaSso.TarantulaSsoTickets>();
        builder.Services.AddHttpClient(Api.Services.ServerMonitoring.ServerMonitoringAgentClient.HttpClientName,
            client => client.Timeout = TimeSpan.FromSeconds(8));
        builder.Services.AddScoped<Api.Services.ServerMonitoring.ServerMonitoringAgentClient>();
        builder.Services.Configure<Application.Services.ServerMonitoringAlerts.ServerAlertOptions>(
            builder.Configuration.GetSection(Application.Services.ServerMonitoringAlerts.ServerAlertOptions.SectionName));
        builder.Services.AddScoped<Application.Services.ServerMonitoringAlerts.IServerAlertPushSender, Application.Services.ServerMonitoringAlerts.ServerAlertPushSender>();
        builder.Services.AddHostedService<Api.Services.ServerMonitoring.ServerAlertBackgroundService>();
        builder.Services.AddScoped<Microsoft.AspNetCore.Authorization.IAuthorizationHandler, Api.Authorization.AdminAreaAuthorizationHandler>();
        builder.Services.AddScoped<Microsoft.AspNetCore.Authorization.IAuthorizationHandler, Api.Authorization.AreaMembershipAuthorizationHandler>();
        builder.Services.AddScoped<Microsoft.AspNetCore.Authorization.IAuthorizationHandler, Api.Authorization.SuperAdminAuthorizationHandler>();
        builder.Services.AddAuthorization(options =>
        {
            options.AddPolicy(PolicyNames.AdminOnly, policy => policy.RequireClaim("RoleId",
                SuperAdminIdentity.AdminRoleIds.Select(id => id.ToString())));
            options.AddPolicy(PolicyNames.SuperAdminOnly, policy => policy.RequireAuthenticatedUser().AddRequirements(new Api.Authorization.SuperAdminRequirement()));
            options.AddPolicy(PolicyNames.AdminArea, policy => policy.RequireAuthenticatedUser().AddRequirements(new Api.Authorization.AdminAreaRequirement()));
            foreach (var membershipArea in new[] { "Seller", "Provider", "Driver" })
                options.AddPolicy(PolicyNames.AreaMember(membershipArea), policy => policy.RequireAuthenticatedUser().AddRequirements(new Api.Authorization.AreaMembershipRequirement(membershipArea)));
        });
        builder.Services
            .AddControllersWithViews(options =>
            {
                options.Conventions.Add(new AdminAreaAuthorizationConvention());
                options.Filters.Add<ScrubAnonymousUserPiiFilter>();
                options.Filters.Add<Api.Filters.ProviderPanelAccessFilter>();
                options.Filters.Add<Api.Filters.VenueHistoryActionFilter>();
            })
            .AddJsonOptions(options =>
            {
                options.JsonSerializerOptions.Converters.Add(
                    new GeoJsonConverterFactory()
                );
            });
        builder.Services.AddCors(options =>
        {
            options.AddPolicy("AllowPanel", policy =>
            {
                var panelOrigins = new List<string>
                {
                    "https://panel.pastil.pet",
                    "https://app.pastil.pet",
                    "https://pastil.pet",
                    "https://www.pastil.pet"
                };
                if (builder.Environment.IsDevelopment())
                {
                    panelOrigins.Add("http://localhost:3000");
                    panelOrigins.Add("http://localhost:3001");
                }
                policy
                    .WithOrigins(panelOrigins.ToArray())
                    .AllowAnyHeader()
                    .AllowAnyMethod()
                    .AllowCredentials();
            });
        });

        builder.Services.AddHttpContextAccessor();
        builder.Services.AddScoped<Api.Services.VenueHistory.VenueHistorySaveInterceptor>();
        builder.Services.AddScoped<Api.Services.VenueHistory.VenueHistoryBulkInterceptor>();
        builder.Services.AddDbContext<IDataBaseContext, DataBaseContext>((services, p) => p.UseSqlServer(
            builder.Configuration["connection"],
            sql => sql.UseNetTopologySuite()
                .UseParameterizedCollectionMode(ParameterTranslationMode.Parameter)
                .MigrationsAssembly(typeof(DataBaseContext).Assembly.FullName))
            .AddInterceptors(services.GetRequiredService<Api.Services.VenueHistory.VenueHistorySaveInterceptor>(),
                services.GetRequiredService<Api.Services.VenueHistory.VenueHistoryBulkInterceptor>()));
        builder.Services.AddHealthChecks()
            .AddCheck<DatabaseHealthCheck>("database", tags: new[] { "ready" });
        builder.Services.AddApplicationServices();
        builder.Services.AddHostedService<Api.BackgroundJobs.SearchCatalogWarmup>();
        builder.Services.AddHostedService<Api.BackgroundJobs.TelegramNoticeWorker>();
        builder.Services.AddScoped<Api.Services.Hesabfa.HesabfaSyncService>();
        builder.Services.AddScoped<Api.BackgroundJobs.HesabfaSyncJob>();
        builder.Services.Configure<PastilAiProviderOptions>(
            builder.Configuration.GetSection(PastilAiProviderOptions.SectionName));
        builder.Services.Configure<AiProductMatchOptions>(
            builder.Configuration.GetSection(AiProductMatchOptions.SectionName));
        builder.Services.Configure<Application.Services.ProductSrvs.ProductImageEnhanceSrv.ProductImageEnhanceOptions>(
            builder.Configuration.GetSection(Application.Services.ProductSrvs.ProductImageEnhanceSrv.ProductImageEnhanceOptions.SectionName));
        builder.Services.Configure<Application.Services.CommonSrv.SearchSrv.SearchHybridOptions>(
            builder.Configuration.GetSection(Application.Services.CommonSrv.SearchSrv.SearchHybridOptions.SectionName));
        builder.Services.AddScoped<INoticeRealtimePublisher, NoticeRealtimePublisher>();
        builder.Services.AddScoped<ISignalRPushSender, SignalRPushSender>();
        builder.Services.AddScoped<IRestSharpApi, RestSharpApi>();
        builder.Services.AddScoped<IBackgroundTask, HangFireSchedule>();
        builder.Services.AddScoped<IControllerActionDiscoveryService, ControllerActionDiscoveryService>();
        builder.Services.AddEndpointsApiExplorer();
        builder.Services.Configure<VapidKeysOption>(
        builder.Configuration.GetSection("VapidKeys"));
        builder.Services.Configure<Application.Services.CommonSrv.PushNotificationSrv.FcmOptions>(
            builder.Configuration.GetSection(Application.Services.CommonSrv.PushNotificationSrv.FcmOptions.SectionName));
        builder.Services.AddApiSwagger();
        builder.AddApiAuthentication();

        builder.Services.Configure<ApiBehaviorOptions>(options =>
        {
            options.SuppressModelStateInvalidFilter = true;
        });
        builder.Services.AddHangfire(configuration => configuration
               .SetDataCompatibilityLevel(CompatibilityLevel.Version_170)
               .UseSimpleAssemblyNameTypeSerializer()
               .UseRecommendedSerializerSettings()
               .UseSqlServerStorage(builder.Configuration["connection"], new SqlServerStorageOptions
               {
                   CommandBatchMaxTimeout = TimeSpan.FromMinutes(5),
                   SlidingInvisibilityTimeout = TimeSpan.FromMinutes(5),
                   QueuePollInterval = TimeSpan.Zero,
                   UseRecommendedIsolationLevel = true,
                   DisableGlobalLocks = true
               }));

        builder.Services.AddHangfireServer();
    }
}
