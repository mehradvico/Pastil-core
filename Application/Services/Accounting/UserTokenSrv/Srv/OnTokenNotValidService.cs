using Application.Common.Dto.Result;
using Application.Services.Accounting.UserTokenSrv.Iface;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Http;
using System.Text.Json;
using System.Threading.Tasks;

namespace Application.Services.Accounting.UserTokenSrv.Srv
{
    public class OnTokenNotValidService : IOnTokenNotValidService
    {
        public async Task Execute(AuthenticationFailedContext context)
        {
            // Database or identity-service failures must reach the temporary-error handler.
            if (context.Exception is not Microsoft.IdentityModel.Tokens.SecurityTokenException)
                throw new System.InvalidOperationException("Access-token validation service unavailable.", context.Exception);
            context.NoResult();
            context.HttpContext.Items[typeof(SessionError)] = new SessionError(
                context.Exception is Microsoft.IdentityModel.Tokens.SecurityTokenExpiredException ? SessionError.AccessExpired : SessionError.Token);
            await Task.CompletedTask;
        }
    }
}
