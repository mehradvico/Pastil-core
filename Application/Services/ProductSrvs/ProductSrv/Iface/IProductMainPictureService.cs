using Application.Common.Dto.Result;
using System.Threading.Tasks;

namespace Application.Services.ProductSrvs.ProductSrv.Iface;

public interface IProductMainPictureService
{
    Task<BaseResultDto<bool>> SetAsync(long productId, long pictureId, bool replace);
}
