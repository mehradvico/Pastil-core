using System.Collections.Generic;

namespace Application.Services.ProductSrvs.ProductImageEnhanceSrv
{
    public class ProductImageEnhanceOptions
    {
        public const string SectionName = "ProductImageEnhance";

        public bool Enabled { get; set; } = true;

        public string ProviderName { get; set; } = "Liara";
        public List<string> FallbackProviderNames { get; set; } = new();

        public string Model { get; set; } = "openai/gpt-image-1-mini";
        public string ImageEditsPath { get; set; } = "images/edits";

        public int RequestTimeoutSeconds { get; set; } = 80;

        public long MaxImageSizeBytes { get; set; } = 8 * 1024 * 1024;

        public int OutputSize { get; set; } = 1024;

        public double PaddingPercent { get; set; } = 7;
    }
}
