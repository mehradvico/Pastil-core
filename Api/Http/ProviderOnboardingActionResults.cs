using Application.Services.ProviderSrvs.ProviderOnboardingSrv.Dto;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Api.Http;

internal static class ProviderOnboardingActionResults
{
    public static IActionResult ToActionResult(this ControllerBase controller, ProviderOnboardingResult result) => result.Status switch
    {
        ProviderOnboardingStatus.Success when result.Value is ProviderOnboardingDocumentContent document =>
            controller.File(document.Content, document.ContentType),
        ProviderOnboardingStatus.Success => controller.Ok(result.Value),
        ProviderOnboardingStatus.Invalid when result.Value is not null => controller.BadRequest(result.Value),
        ProviderOnboardingStatus.Invalid => controller.BadRequest(),
        ProviderOnboardingStatus.Missing => controller.NotFound(),
        ProviderOnboardingStatus.Forbidden => controller.Forbid(),
        ProviderOnboardingStatus.Conflict when result.Value is not null => controller.Conflict(result.Value),
        ProviderOnboardingStatus.Conflict => controller.Conflict(),
        ProviderOnboardingStatus.Unavailable when result.Value is not null =>
            controller.StatusCode(StatusCodes.Status503ServiceUnavailable, result.Value),
        ProviderOnboardingStatus.Unavailable => controller.StatusCode(StatusCodes.Status503ServiceUnavailable),
        _ => throw new ArgumentOutOfRangeException(nameof(result))
    };
}
