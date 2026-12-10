using Entities.Entities;
using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace Application.Services.ProductSrvs.ProductItemSrv.Dto
{
    public sealed class ProductItemBarcodeDto
    {
        [JsonRequired, MaxLength(ProductItem.BarcodeMaxLength)]
        public string Barcode { get; set; }
    }
}
