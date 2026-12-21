using Application.Common.Dto.Input;
using Application.Common.Dto.Result;
using Application.Common.Enumerable;
using Application.Common.Helpers;
using Application.Common.Interface;
using Application.Services.Content.BannerSrv.Dto;
using Application.Services.Content.MainMenuSrv.Dto;
using Application.Services.Content.MainMenuSrv.Iface;
using AutoMapper;
using Entities.Entities;
using Microsoft.EntityFrameworkCore;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace Application.Services.Content.MainMenuSrv
{
    public class MainMenuService : IMainMenuService
    {
        private const string LegacyLabel = "main-category";
        private readonly IDataBaseContext _context;
        private readonly IMapper _mapper;

        public MainMenuService(IDataBaseContext context, IMapper mapper)
        {
            _context = context;
            _mapper = mapper;
        }

        internal static IQueryable<Category> LegacyCategories(IDataBaseContext context) =>
            context.Categories.Where(category => category.Label == LegacyLabel
                && category.Parent != null && category.Parent.Label == "sliders-and-banner"
                && category.Parent.ParentId == null);

        public BaseSearchDto<MainMenuDto> Search(BaseInputDto input) =>
            new BaseSearchDto<MainMenu, MainMenuDto>(input, BuildQuery(input), _mapper);

        public BaseSearchDto<BannerVDto> TrySearchLegacyBanners(BannerInputDto input)
        {
            if (!input.CategoryId.HasValue && !string.Equals(input.CategoryLabel?.Trim(), LegacyLabel, StringComparison.OrdinalIgnoreCase))
                return null;

            var legacyCategories = LegacyCategories(_context);
            if (input.CategoryId.HasValue)
                legacyCategories = legacyCategories.Where(category => category.Id == input.CategoryId.Value);
            var categoryId = legacyCategories.OrderBy(category => category.Id).Select(category => (long?)category.Id).FirstOrDefault();
            if (input.CategoryId.HasValue && categoryId == null)
                return null;

            var query = BuildQuery(input);
            if (input.ShowToSite == true)
                query = query.Where(_ => false);
            var result = new BaseSearchDto<MainMenu, BannerVDto>(input, query, _mapper);
            foreach (var card in result.List)
                card.CategoryId = categoryId;
            return result;
        }

        public async Task<BaseResultDto<MainMenuDto>> FindAsync(long id)
        {
            var item = await _context.MainMenus.AsNoTracking().Include(card => card.Picture)
                .FirstOrDefaultAsync(card => card.Id == id && !card.Deleted);
            return item == null
                ? new BaseResultDto<MainMenuDto>(false, Resource.Notification.NothingFound, null)
                : new BaseResultDto<MainMenuDto>(true, _mapper.Map<MainMenuDto>(item));
        }

        public async Task<BaseResultDto<MainMenuDto>> CreateAsync(MainMenuDto dto)
        {
            var error = await ValidateAsync(dto);
            if (error != null)
                return new BaseResultDto<MainMenuDto>(false, error, null);

            var item = new MainMenu();
            SetFields(item, dto);
            _context.MainMenus.Add(item);
            await _context.SaveChangesAsync();
            return new BaseResultDto<MainMenuDto>(true, _mapper.Map<MainMenuDto>(item));
        }

        public async Task<BaseResultDto> UpdateAsync(MainMenuDto dto)
        {
            var item = await _context.MainMenus.AsTracking().FirstOrDefaultAsync(card => card.Id == dto.Id && !card.Deleted);
            if (item == null)
                return new BaseResultDto(false, Resource.Notification.NothingFound);
            var error = await ValidateAsync(dto);
            if (error != null)
                return new BaseResultDto(false, error);

            SetFields(item, dto);
            await _context.SaveChangesAsync();
            return new BaseResultDto(true);
        }

        public async Task<BaseResultDto> DeleteAsync(long id)
        {
            var item = await _context.MainMenus.AsTracking().FirstOrDefaultAsync(card => card.Id == id);
            if (item == null)
                return new BaseResultDto(false, Resource.Notification.NothingFound);
            if (item.Deleted)
                return new BaseResultDto(true);

            item.Deleted = true;
            item.UpdateDate = DateTime.Now;
            await _context.SaveChangesAsync();
            return new BaseResultDto(true);
        }

        private IQueryable<MainMenu> BuildQuery(BaseInputDto input)
        {
            var query = _context.MainMenus.AsNoTracking().Include(card => card.Picture).Where(card => !card.Deleted);
            if (input.Available.HasValue)
                query = query.Where(card => card.Active == input.Available.Value);
            if (!string.IsNullOrWhiteSpace(input.Q))
            {
                var term = input.Q.Trim();
                query = query.Where(card => card.Name.Contains(term) || (card.Url != null && card.Url.Contains(term)));
            }

            return input.SortBy switch
            {
                SortEnum.New => query.OrderByDescending(card => card.Id),
                SortEnum.Old => query.OrderBy(card => card.Id),
                SortEnum.MorePriority => query.OrderByDescending(card => card.Priority).ThenBy(card => card.Id),
                _ => query.OrderBy(card => card.Priority).ThenBy(card => card.Id),
            };
        }

        private async Task<string> ValidateAsync(MainMenuDto dto)
        {
            if (string.IsNullOrWhiteSpace(dto.Name) || dto.Priority < 0)
                return Resource.Notification.InvalidData;
            var url = dto.Url?.Trim();
            if (!string.IsNullOrEmpty(url) && !IsWebDestination(url))
                return "مسیر مقصد یا نشانی وب معتبر وارد کنید.";
            if (!dto.PictureId.HasValue || !await _context.Pictures.AnyAsync(picture => picture.Id == dto.PictureId.Value))
                return "تصویر کارت را انتخاب کنید.";
            return null;
        }

        private static bool IsWebDestination(string url)
        {
            if (url.Any(char.IsControl) || url.Contains('\\') || url.StartsWith("//", StringComparison.Ordinal))
                return false;
            var origin = new Uri("https://app.pastil.pet/");
            return Uri.TryCreate(origin, url, out var destination)
                && (destination.Scheme == Uri.UriSchemeHttps || destination.Scheme == Uri.UriSchemeHttp);
        }

        private static void SetFields(MainMenu item, MainMenuDto dto)
        {
            item.Name = dto.Name.Trim();
            item.Summary = PlainTextContent.Normalize(dto.Summary);
            item.Description = PlainTextContent.Normalize(dto.Description);
            item.Url = dto.Url?.Trim();
            item.Priority = dto.Priority;
            item.PictureId = dto.PictureId;
            item.Active = dto.Active;
            item.UpdateDate = DateTime.Now;
        }
    }
}
