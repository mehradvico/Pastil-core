using Api.HangFire;
using Api.Health;
using Api.Hubs;
using Api.Middleware;
using Api.Swagger;
using Hangfire;

namespace Api.Hosting;

internal static class ApiPipeline
{
    public static void ConfigureApiPipeline(this WebApplication app)
    {
        app.UseRequestLocalization();
        app.UseForwardedHeaders();
        app.Use(async (httpContext, next) =>
        {
            httpContext.Response.OnStarting(() =>
            {
                httpContext.Response.Headers["X-Pastil-Utc-Offset"] = DateTimeOffset.Now.ToString("zzz", System.Globalization.CultureInfo.InvariantCulture);
                return Task.CompletedTask;
            });
            await next();
        });
        app.UseMiddleware<BffClientIpMiddleware>();
        app.UseHttpsRedirection();
        var contentTypes = new Microsoft.AspNetCore.StaticFiles.FileExtensionContentTypeProvider();
        contentTypes.Mappings.Remove(".apk");
        app.UseStaticFiles(new StaticFileOptions { ContentTypeProvider = contentTypes });
        app.UseRouting();
        app.UseCors("AllowPanel");
        app.UseAuthentication();
        app.UseMiddleware<Api.Middleware.SecurityAuditMiddleware>();
        app.UseAuthorization();
        app.UseHangfireDashboard(Application.Common.Security.AdminCompanionPermissions.DashboardPath, new DashboardOptions
        {
            Authorization = [new AdminDashboardAuthorizationFilter()]
        });
        app.UseRateLimiter();
        app.UseOutputCache();
        app.MapApiHealthChecks();
        app.MapControllers();
        app.MapHub<NoticeHub>(Application.Common.Security.AdminCompanionPermissions.NoticePath);
        app.MapHub<CallHub>("/hubs/call");
        app.MapHub<Api.Hubs.SchoolLiveHub>("/hubs/schoolLive");
        app.MapHub<PushHub>("/hubs/push");

        app.UseApiSwagger();
    }
}
