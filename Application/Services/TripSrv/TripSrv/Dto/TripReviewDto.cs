namespace Application.Services.TripSrv.TripSrv.Dto
{
    public sealed class TripReviewDto
    {
        public int UserRate { get; init; }
        public string UserComment { get; init; }
        public string[] UserFeedbackTags { get; init; }
    }
}
