namespace Application.Services.ProductSrvs.StoreSrv.Dto
{
    public class StoreSalesSettingsDto
    {
        public bool? Active { get; set; }
        public bool? ExpressShippingEnabled { get; set; }
        public bool? ShowToSite { get; set; }
        public bool? VeterinaryImportEnabled { get; set; }
    }

    public record StoreSalesSettingsVDto(bool Active, bool ExpressShippingEnabled, bool ShowToSite, bool VeterinaryImportEnabled);
}
