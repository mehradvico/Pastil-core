namespace Application.Services.Order.PaymentGatewaySrv.Dto
{
    public class GatewayCallbackResultDto
    {
        public bool IsSuccess { get; set; }
        public bool IsPending { get; set; }
        public string ErrorMessage { get; set; }
        public string RefNumber { get; set; }
        public string TraceNumber { get; set; }
        public string Description { get; set; }
        public string Token { get; set; }
    }
}
