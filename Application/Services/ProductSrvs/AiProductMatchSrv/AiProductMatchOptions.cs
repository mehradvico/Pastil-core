using System.Collections.Generic;

namespace Application.Services.ProductSrvs.AiProductMatchSrv
{
    public class AiProductMatchOptions
    {
        public const string SectionName = "AiProductMatch";

        public bool Enabled { get; set; } = true;

        public string ProviderName { get; set; } = "GapGPT";

        public List<string> FallbackProviderNames { get; set; } = new() { "AvalAI" };

        public int MaxImagesPerRequest { get; set; } = 8;
        public int MaxImageSizeBytes { get; set; } = 8 * 1024 * 1024;

        public int MaxTableImagesPerRequest { get; set; } = 40;

        public int TableImagesPerVisionCall { get; set; } = 4;

        public int CandidateShortlistSize { get; set; } = 25;

        public int MatchRowsPerCall { get; set; } = 4;
        public int RequestTimeoutSeconds { get; set; } = 15;

        public int TotalBudgetSeconds { get; set; } = 50;

        public int MatchStageReserveSeconds { get; set; } = 22;

        public double AutoSelectConfidenceThreshold { get; set; } = 0.80;
    }
}
