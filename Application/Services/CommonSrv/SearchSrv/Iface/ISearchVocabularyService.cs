using Application.Common.Helpers;
using Application.Services.ProductSrvs.ProductSrv;

namespace Application.Services.CommonSrv.SearchSrv.Iface
{
    public interface ISearchVocabularyService
    {
        /// <summary>کلمه‌های نام محصولاتِ قابل‌نمایش به مشتری؛ برای لیست/جستجوی محصولات.</summary>
        SearchVocabulary Products { get; }
        ProductSearchCatalog Catalog { get; }

        /// <summary>محصولات + برند، دسته، ویژگی، فروشگاه، مراکز، خدمات، دوره‌ها و بسته‌ها؛ برای جستجوی اصلی.</summary>
        SearchVocabulary Global { get; }
    }
}
