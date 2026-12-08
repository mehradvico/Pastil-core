using Application.Common.Dto.Input;
using Application.Services.ProviderSrvs.ProviderOnboardingSrv.Dto;
using System.Threading.Tasks;

namespace Application.Services.ProviderSrvs.ProviderOnboardingSrv.Iface;

public interface IProviderOnboardingService
{
    Task<object> ListAsync(long userId);

    Task<ProviderOnboardingResult> FindAsync(long userId, long id);

    Task<ProviderOnboardingResult> CreateAsync(long userId, ApplicationInput input);

    Task<ProviderOnboardingResult> EditAsync(long userId, long id, ApplicationInput input);

    Task<ProviderOnboardingResult> UploadAsync(long userId, long id, string kind, UploadedFile file);

    Task<ProviderOnboardingResult> SubmitAsync(long userId, long id, SubmissionConfirmation input);
}
