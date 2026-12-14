using Application.Common.Enumerable.Code;
using Application.Common.Interface;
using Entities.Entities;
using Microsoft.EntityFrameworkCore;
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Application.Services.ProductSrvs.StoreSrv
{
    public static class VeterinaryImportPolicy
    {
        public const string Source = "veterinary";
        public const string DisabledMessage = "اتصال به دامپزشکیار برای این پت‌شاپ فعال نیست.";
        public const int DisabledCode = 403;

        public static bool IsVeterinarySource(string source) =>
            string.Equals(source?.Trim(), Source, StringComparison.OrdinalIgnoreCase);

        internal static IQueryable<Store> PetShops(IDataBaseContext context) =>
            context.Stores.Where(store => !store.Deleted && store.TypeId == (long)StoreTypeEnum.StoreType_PetShop);

        internal static Task<bool> IsEnabledAsync(IDataBaseContext context, long storeId, CancellationToken cancellationToken = default) =>
            PetShops(context).AnyAsync(store => store.Id == storeId && store.VeterinaryImportEnabled, cancellationToken);
    }
}
