using Api.BackgroundJobs;
using Api.Hosting;
using Api.Middleware;
using Application.Common.Configuration;
using Application.Common.Helpers;
using Application.Common.Security;

DotEnvLoader.Load();

var builder = WebApplication.CreateBuilder(args);
SecretConfiguration.Apply(builder.Configuration, "PASTIL_API_CONNECTION", includeVapidKeys: true);
builder.AddApiServices();

var app = builder.Build();
AppSettingsHelper.Initialize(builder.Configuration);
app.UseBackendSecurityHeaders();
app.UseUnhandledExceptionResult();
ExceptionResultHelper.Initialize(app.Services.GetRequiredService<ILoggerFactory>());

app.LogStartupWarnings();
app.ConfigureApiPipeline();
await app.InitializeAdminAccessAsync(app.Lifetime.ApplicationStopping);
app.RegisterRecurringJobs();
app.Run();
