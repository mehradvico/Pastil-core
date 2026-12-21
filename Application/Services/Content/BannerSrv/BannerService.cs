using Application.Common.Dto.Result;
using Application.Common.Dto.Field;
using Application.Common.Helpers;
using Application.Common.Service;
using Application.Services.Content.BannerSrv.Dto;
using Application.Services.Content.BannerSrv.Iface;
using Application.Services.Content.MainMenuSrv;
using AutoMapper;
using Entities.Entities;
using Microsoft.EntityFrameworkCore;
using Application.Common.Interface;
using System.Linq;
using System.Threading.Tasks;

namespace Application.Services.Content.BannerSrv
{
    public class BannerService : CommonSrv<Banner, BannerDto>, IBannerService
    {
        private readonly IDataBaseContext _context;
        private readonly IMapper mapper;
        private readonly IQueryable<Banner> _baseQuery;

        public BannerService(IDataBaseContext _context, IMapper mapper) : base(_context, mapper)
        {
            this._context = _context;
            this.mapper = mapper;
            var homepageCategoryIds = MainMenuService.LegacyCategories(_context).Select(category => category.Id);
            this._baseQuery = _context.Banners.Where(banner => !banner.Deleted
                && (!banner.ShowToApp || !banner.CategoryId.HasValue || !homepageCategoryIds.Contains(banner.CategoryId.Value)));
        }

        public async Task<BaseResultDto<BannerVDto>> FindAsyncVDto(long id)
        {

            var item = await _baseQuery.Include(s => s.Picture2).Include(s => s.Picture).Include(s => s.Category).FirstOrDefaultAsync(s => s.Id == id);
            if (item != null)
            {
                var result = mapper.Map<BannerVDto>(item);
                SanitizeTextFields(result);
                return new BaseResultDto<BannerVDto>(true, result);
            }
            return new BaseResultDto<BannerVDto>(false, mapper.Map<BannerVDto>(item));
        }

        public BaseSearchDto<BannerVDto> Search(BannerInputDto searchDto)
        {
            var query = _baseQuery.Include(s => s.Picture2).Include(s => s.Picture).Include(s => s.Category).AsQueryable();

            if (searchDto.CategoryId.HasValue)
            {
                query = query.Where(s => s.CategoryId == searchDto.CategoryId);
            }
            else if (!string.IsNullOrEmpty(searchDto.CategoryLabel))
            {
                query = query.Where(s => s.Category.Label == searchDto.CategoryLabel);
            }
            if (searchDto.Available.HasValue)
            {
                query = query.Where(s => s.Active == searchDto.Available);
            }
            if (searchDto.ShowToApp.HasValue)
            {
                query = query.Where(s => s.ShowToApp == searchDto.ShowToApp.Value);
            }
            if (searchDto.ShowToSite.HasValue)
            {
                query = query.Where(s => s.ShowToSite == searchDto.ShowToSite.Value);
            }
            if (!string.IsNullOrWhiteSpace(searchDto.Q))
            {
                var term = searchDto.Q.Trim();
                query = query.Where(s => s.Name.Contains(term) || (s.Label != null && s.Label.Contains(term))
                    || (s.Category != null && (s.Category.Name.Contains(term) || s.Category.Label.Contains(term)
                        || (s.Category.BannerRoute != null && s.Category.BannerRoute.Contains(term)))));
            }
            if (searchDto.SortBy != Common.Enumerable.SortEnum.Default)
            {
                switch (searchDto.SortBy)
                {
                    case Common.Enumerable.SortEnum.Default:
                        {
                            break;
                        }
                    case Common.Enumerable.SortEnum.New:
                        {
                            query = query.OrderByDescending(s => s.Id);
                            break;
                        }
                    case Common.Enumerable.SortEnum.Old:
                        {
                            query = query.OrderBy(s => s.Id);
                            break;
                        }
                    case Common.Enumerable.SortEnum.Name:
                        {
                            query = query.OrderByDescending(s => s.Name);
                            break;
                        }
                    case Common.Enumerable.SortEnum.MoreVisit:
                        {
                            query = query.OrderByDescending(s => s.ClickCount);
                            break;
                        }
                    case Common.Enumerable.SortEnum.LessVisit:
                        {
                            query = query.OrderBy(s => s.ClickCount);
                            break;
                        }
                    case Common.Enumerable.SortEnum.MorePriority:
                        {
                            query = query.OrderByDescending(s => s.Priority).ThenBy(s => s.Id);
                            break;
                        }
                    case Common.Enumerable.SortEnum.LessPriority:
                        {
                            query = query.OrderBy(s => s.Priority).ThenBy(s => s.Id);
                            break;
                        }

                    default:
                        break;
                }
            }
            var result = new BaseSearchDto<Banner, BannerVDto>(searchDto, query, mapper);
            result.List.ForEach(SanitizeTextFields);
            return result;
        }

        public override async Task<BaseResultDto<BannerDto>> InsertAsyncDto(BannerDto dto)
        {
            if (UsesMainMenuCategory(dto))
                return new BaseResultDto<BannerDto>(false, "کارت‌های صفحه اصلی از بخش صفحه اصلی مدیریت می‌شوند.", dto);
            SanitizeTextFields(dto);
            return await base.InsertAsyncDto(dto);
        }

        public override BaseResultDto UpdateDto(BannerDto dto)
        {
            if (UsesMainMenuCategory(dto) || IsLegacyHomepageCard(dto.Id))
                return new BaseResultDto(false, "کارت‌های صفحه اصلی از بخش صفحه اصلی مدیریت می‌شوند.");
            SanitizeTextFields(dto);
            return base.UpdateDto(dto);
        }

        public override BaseResultDto DeleteDto(long id)
        {
            if (IsLegacyHomepageCard(id))
                return new BaseResultDto(false, "کارت‌های صفحه اصلی از بخش صفحه اصلی مدیریت می‌شوند.");
            return base.DeleteDto(id);
        }

        private static void SanitizeTextFields(FullName_FieldDto dto)
        {
            if (dto == null)
            {
                return;
            }

            dto.Summary = PlainTextContent.Normalize(dto.Summary);
            dto.Description = PlainTextContent.Normalize(dto.Description);
        }

        private bool UsesMainMenuCategory(BannerDto dto) => dto.ShowToApp && dto.CategoryId.HasValue
            && MainMenuService.LegacyCategories(_context).Any(category => category.Id == dto.CategoryId.Value);

        private bool IsLegacyHomepageCard(long id)
        {
            var homepageCategoryIds = MainMenuService.LegacyCategories(_context).Select(category => category.Id);
            return _context.Banners.IgnoreQueryFilters().Any(banner => banner.Id == id && banner.ShowToApp
                && banner.CategoryId.HasValue && homepageCategoryIds.Contains(banner.CategoryId.Value));
        }
    }
}
