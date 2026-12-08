namespace Application.Services.ProductSrvs.AiProductMatchSrv.Dto
{
    public class AiProductMatchPackageDto
    {
        public long? ProductItemId { get; set; }
        public string Label { get; set; }
        public long? VarietyItemId { get; set; }
        public long? VarietyItem2Id { get; set; }
        public bool ExistsForCurrentStore { get; set; }
    }
}
