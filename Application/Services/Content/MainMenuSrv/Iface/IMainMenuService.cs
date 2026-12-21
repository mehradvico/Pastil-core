using Application.Common.Dto.Input;
using Application.Common.Dto.Result;
using Application.Services.Content.BannerSrv.Dto;
using Application.Services.Content.MainMenuSrv.Dto;
using System.Threading.Tasks;

namespace Application.Services.Content.MainMenuSrv.Iface
{
    public interface IMainMenuService
    {
        BaseSearchDto<MainMenuDto> Search(BaseInputDto input);
        BaseSearchDto<BannerVDto> TrySearchLegacyBanners(BannerInputDto input);
        Task<BaseResultDto<MainMenuDto>> FindAsync(long id);
        Task<BaseResultDto<MainMenuDto>> CreateAsync(MainMenuDto dto);
        Task<BaseResultDto> UpdateAsync(MainMenuDto dto);
        Task<BaseResultDto> DeleteAsync(long id);
    }
}
