using Application.Services.ProductSrvs.WalletSrv.Dto;
using System.Collections.Generic;

namespace Application.Services.ProductSrvs.WalletSrv.IFace
{
    public interface IWalletDescriptionService
    {
        void Apply(IReadOnlyCollection<WalletVDto> rows);
        string Describe(WalletDto dto);
    }
}
