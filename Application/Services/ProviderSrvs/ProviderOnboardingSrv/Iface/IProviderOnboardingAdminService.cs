using Application.Common.Dto.Input;
using Application.Services.ProviderSrvs.ProviderOnboardingSrv.Dto;
using System.Threading.Tasks;

namespace Application.Services.ProviderSrvs.ProviderOnboardingSrv.Iface;

public interface IProviderOnboardingAdminService
{
    Task<object> ListAsync(string kind, string status, bool countsOnly);

    Task<ProviderOnboardingResult> FindAsync(long id);

    Task<ProviderOnboardingResult> FindDocumentAsync(long documentId);

    Task<ProviderOnboardingResult> DecideAsync(long adminId, long id, OnboardingDecision input);
}
