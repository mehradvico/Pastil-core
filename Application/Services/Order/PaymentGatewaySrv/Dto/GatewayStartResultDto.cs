namespace Application.Services.Order.PaymentGatewaySrv.Dto
{
    public class GatewayStartResultDto
    {
        public bool IsSuccess { get; set; }
        // Only start failures without a usable gateway response may switch providers.
        public bool IsUnavailable { get; set; }
        public string ErrorMessage { get; set; }
        public bool PaymentIsLink { get; set; }
        public string PaymentUrl { get; set; }
        public string HtmlForm { get; set; }
        public string Token { get; set; }
        public string GatewayOrderId { get; set; }
    }
}
