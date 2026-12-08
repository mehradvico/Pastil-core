namespace Application.Services.ProviderSrvs.ProviderOnboardingSrv.Dto;

#nullable enable

public enum ProviderOnboardingStatus
{
    Success,
    Invalid,
    Missing,
    Forbidden,
    Conflict,
    Unavailable
}

public sealed record ProviderOnboardingResult(ProviderOnboardingStatus Status, object? Value = null);
