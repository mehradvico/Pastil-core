namespace Application.Services.ProductSrvs.AiProductMatchSrv.Dto
{
    public class AiProductMatchJobStatusDto
    {
        public string Status { get; set; }
        public int TotalBatches { get; set; }
        public int CompletedBatches { get; set; }

        public AiProductMatchAnalyzeResultDto Result { get; set; }
    }
}
