using Application.Common.Dto.Result;
using Application.Common.Helpers;
using Application.Common.Interface;
using Application.Services.ProductSrvs.ProductItemSrv.Dto;
using Application.Services.ProductSrvs.ProductItemSrv.Iface;
using Application.Services.ProductSrvs.StoreSrv;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Api.Areas.Seller.Controllers
{
    /// <summary>
    /// مدیریت فروشگاه ها
    /// </summary>
    ///
    [Area("Seller")]
    [Route("api/[area]/[controller]")]
    [ApiController]
    [Authorize]
    public class ProductItemController : ControllerBase
    {
        private readonly IProductItemService _productItemService;
        private readonly ICurrentUserHelper _currentUser;
        /// <summary>
        /// مدیریت فروشگاه ها
        /// </summary>
        ///
        public ProductItemController(IProductItemService productItemService, ICurrentUserHelper currentUser)
        {
            this._productItemService = productItemService;
            this._currentUser = currentUser;
        }
        /// <summary>
        /// جستجو
        /// </summary>
        [HttpGet]
        [ProducesResponseType(typeof(ProductItemSearchDto), 200)]
        public IActionResult Get([FromQuery] ProductItemInputDto dto)
        {
            dto.StoreId = _currentUser.CurrentUser.StoreId;
            dto.Available = true;
            var ProductItem = _productItemService.SearchDto(dto);
            return Ok(ProductItem);
        }
        /// <summary>
        /// همه تنوع ها با شناسه محصول
        /// </summary>
        [HttpGet("id")]
        [ProducesResponseType(typeof(BaseResultDto<ProductItemDto>), 200)]
        public async Task<IActionResult> Get(long id, [FromQuery] string varietyItemIds = null, [FromQuery] string variety2ItemIds = null)
        {
            var dto = new ProductItemListRequestDto();
            dto.StoreId = _currentUser.CurrentUser.StoreId;
            dto.ProductId = id;
            dto.VarietyItemIds = ParseIds(varietyItemIds);
            dto.Variety2ItemIds = ParseIds(variety2ItemIds);
            var ProductItem = await _productItemService.GetInsertOrUpdateListAsync(dto);
            return Ok(ProductItem);
        }
        private static List<long> ParseIds(string csv) =>
            string.IsNullOrWhiteSpace(csv)
                ? null
                : csv.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .Select(part => long.TryParse(part, out var value) ? value : 0)
                    .Where(value => value > 0)
                    .Distinct()
                    .ToList();

        /// <summary>ثبت یا پاک کردن بارکد یک آیتم در فروشگاه نماینده بدون تغییر قیمت و موجودی</summary>
        [HttpPut("{id:long}/barcode")]
        [ProducesResponseType(typeof(BaseResultDto), 200)]
        public async Task<IActionResult> UpdateBarcode(long id, [FromBody] ProductItemBarcodeDto dto)
        {
            return Ok(await _productItemService.UpdateBarcodeAsync(id, _currentUser.CurrentUser.StoreId, dto.Barcode));
        }

        /// <summary>
        /// ویرایش و اضافه تنوع
        /// </summary>
        [HttpPost]
        [ProducesResponseType(typeof(BaseResultDto<ProductItemDto>), 200)]
        [ProducesResponseType(typeof(BaseResultDto), StatusCodes.Status403Forbidden)]
        public async Task<IActionResult> Post(ProductItemListUpdateDto dto, [FromQuery] string sourceType = null)
        {
            dto.StoreId = _currentUser.CurrentUser.StoreId;
            var result = await _productItemService.InsertOrUpdateAsync(dto, VeterinaryImportPolicy.IsVeterinarySource(sourceType));
            return result.Code == VeterinaryImportPolicy.DisabledCode
                ? StatusCode(StatusCodes.Status403Forbidden, result)
                : Ok(result);
        }
    }
}
