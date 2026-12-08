namespace Application.Services.SchoolSrvs.SchoolCourseLiveSrv
{
    public class LiveKitOptions
    {
        public const string SectionName = "LiveKit";

        public string Host { get; set; }
        public string ApiKey { get; set; }
        public string ApiSecret { get; set; }
        public string WebhookApiKey { get; set; }
        public string WebhookApiSecret { get; set; }
        public string RecordingBucket { get; set; }
        public string RecordingRegion { get; set; }
        public string RecordingAccessKey { get; set; }
        public string RecordingSecret { get; set; }
        public string RecordingPublicBaseUrl { get; set; }
    }
}
