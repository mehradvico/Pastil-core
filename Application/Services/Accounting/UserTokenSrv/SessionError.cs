using Application.Common.Dto.Result;

namespace Application.Services.Accounting.UserTokenSrv;

public sealed class SessionError : BaseResultDto
{
    public const string AccessExpired = "access_token_expired";
    public const string Credentials = "invalid_credentials";
    public const string Rate = "rate_limited";
    public const string Expired = "session_expired";
    public const string Revoked = "session_revoked";
    public const string Account = "account_unavailable";
    public const string Token = "invalid_token";
    public const string Proof = "invalid_device_proof";
    public const string Window = "recovery_expired";
    public const string Superseded = "operation_superseded";
    public const string Conflict = "idempotency_conflict";
    public const string Input = "invalid_request";
    public const string Permission = "panel_access_denied";
    public const string Temporary = "temporarily_unavailable";

    public string ErrorCode { get; }

    public SessionError(string code, string message = null) : base(false, message ?? code switch
    {
        AccessExpired or Expired or Window => Resource.Notification.TokenExpired,
        Revoked => Resource.Notification.SessionEndedSignInAgain,
        Superseded => Resource.Notification.RefreshOperationSuperseded,
        Account => Resource.Notification.TheUserAccountIsBlocked,
        Permission => Resource.Notification.AccessDenied,
        Input or Conflict => Resource.Notification.InvalidData,
        Temporary => Resource.Notification.SomethingWentWrong,
        _ => Resource.Notification.InvalidToken
    }) => ErrorCode = code;

    public int HttpStatus() => ErrorCode switch
    {
        Rate => 429,
        Input => 400,
        Permission => 403,
        Conflict or Superseded => 409,
        Window => 410,
        Temporary => 503,
        _ => 401
    };
}
