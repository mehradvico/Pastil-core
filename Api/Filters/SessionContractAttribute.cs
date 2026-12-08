using Application.Common.Security;
using Application.Services.Accounting.UserTokenSrv;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.Infrastructure;

namespace Api.Filters;

[AttributeUsage(AttributeTargets.Method)]
public sealed class SessionContractAttribute : Attribute, IAlwaysRunResultFilter
{
    public void OnResultExecuting(ResultExecutingContext context)
    {
        if (context.Result is IStatusCodeActionResult { StatusCode: StatusCodes.Status415UnsupportedMediaType })
        {
            var http = context.HttpContext;
            if (http.Request.Path.StartsWithSegments("/api/Account/refreshtoken"))
                http.RequestServices.GetRequiredService<ISecurityAudit>().Failure("RefreshToken", detail: SessionError.Input);
            context.Result = new ObjectResult(new SessionError(SessionError.Input))
                { StatusCode = StatusCodes.Status415UnsupportedMediaType };
        }
    }

    public void OnResultExecuted(ResultExecutedContext context) { }
}
