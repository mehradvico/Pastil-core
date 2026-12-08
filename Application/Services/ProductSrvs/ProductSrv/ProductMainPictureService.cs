using Application.Common.Dto.Result;
using System;
using Application.Common.Interface;
using Application.Services.ProductSrvs.ProductSrv.Iface;
using Microsoft.EntityFrameworkCore;
using System.Linq;
using System.Threading.Tasks;

namespace Application.Services.ProductSrvs.ProductSrv;

public sealed class ProductMainPictureService(IDataBaseContext _context) : IProductMainPictureService
{
    public async Task<BaseResultDto<bool>> SetAsync(long productId, long pictureId, bool replace)
    {
        if (!await _context.Pictures.AsNoTracking().AnyAsync(p => p.Id == pictureId))
            return new BaseResultDto<bool>(false, Resource.Notification.InvalidData, false);

        var now = DateTime.Now;
        var changed = await _context.Products
            .Where(p => p.Id == productId && !p.Deleted && (replace || p.PictureId == null))
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.PictureId, pictureId).SetProperty(p => p.UpdateDate, now));

        if (changed == 0 && !await _context.Products.AsNoTracking().AnyAsync(p => p.Id == productId && !p.Deleted))
            return new BaseResultDto<bool>(false, Resource.Notification.NothingFound, false);

        return new BaseResultDto<bool>(true, changed > 0);
    }
}
