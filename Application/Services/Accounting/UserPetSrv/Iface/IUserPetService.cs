using Application.Common.Dto.Result;
using Application.Common.Interface;
using Application.Services.Accounting.UserPetSrv.Dto;
using Entities.Entities;
using System.Threading;
using System.Threading.Tasks;

namespace Application.Services.Accounting.UserPetSrv.Iface
{
    public interface IUserPetService : ICommonSrv<UserPet, UserPetDto>
    {
        UserPetSearchDto Search(UserPetInputDto baseSearchDto);
        UserPetSearchDto SearchForAdmin(UserPetInputDto dto, string ownerQuery);
        Task<BaseResultDto<UserPetVDto>> FindAsyncVDto(long id, bool includeInactive = false);
        Task<BaseResultDto<UserPetDto>> UpdateAsyncDto(UserPetDto dto);
        Task SendBirthdayPushesAsync(CancellationToken cancellationToken = default);
        Task SendOwnerBirthdayGreetingsAsync(CancellationToken cancellationToken = default);

    }
}
