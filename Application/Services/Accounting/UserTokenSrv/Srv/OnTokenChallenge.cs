using Application.Common.Dto.Result;
using Application.Services.Accounting.UserTokenSrv.Iface;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Http;
using System.Text.Json;
using System.Threading.Tasks;

namespace Application.Services.Accounting.UserTokenSrv.Srv
{
    public class OnTokenChallenge : IOnTokenChallenge
    {
        public async Task Execute(JwtBearerChallengeContext context)
        {
            context.HandleResponse();
            var error = context.HttpContext.Items[typeof(SessionError)] as SessionError ?? new SessionError(SessionError.Token);
            if (context.Response.HasStarted) return;
            context.Response.StatusCode = error.HttpStatus();
            if (context.Response.StatusCode == 401) context.Response.Headers.WWWAuthenticate = "Bearer";
            await context.Response.WriteAsJsonAsync(error);
        }
    }
}
