namespace Application.Services.CommonSrv.CallIceSrv
{
    public class CallIceOptions
    {
        public const string SectionName = "CallIce";

        public string[] StunUrls { get; set; }
        public string[] TurnUrls { get; set; }
        public string TurnSharedSecret { get; set; }
        public string TurnUsername { get; set; }
        public string TurnCredential { get; set; }
        public int CredentialTtlMinutes { get; set; } = 180;
    }
}
