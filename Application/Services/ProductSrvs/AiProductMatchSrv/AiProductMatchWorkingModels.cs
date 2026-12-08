using Application.Services.ProductSrvs.AiProductMatchSrv.Dto;
using System.Collections.Generic;

namespace Application.Services.ProductSrvs.AiProductMatchSrv
{

    public class AiProductMatchWorkingRow
    {
        public string RowId { get; set; }
        public string Name { get; set; }
        public string ExternalCode { get; set; }
        public double? Price { get; set; }
        public int? Quantity { get; set; }
        public string Unit { get; set; }

        public string Brand { get; set; }
        public string AnimalType { get; set; }
        public double? PackageSizeValue { get; set; }
        public string PackageSizeUnit { get; set; }

        public string ExtractionIssue { get; set; }

        public List<AiProductMatchBoundingBoxDto> BoundingBoxes { get; set; } = new();
        public double? NameConfidence { get; set; }
    }

    public class AiProductMatchCandidateProduct
    {
        public long ProductId { get; set; }
        public string Name { get; set; }
        public string BrandName { get; set; }
        public string CodeValue { get; set; }
        public List<AiProductMatchPackageDto> Packages { get; set; } = new();
    }
}
