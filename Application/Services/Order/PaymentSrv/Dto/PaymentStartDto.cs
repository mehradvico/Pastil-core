using Application.Services.Dto;
using Application.Services.Order.MerchantSrv.Dto;
using Application.Services.TripSrv.TripSrv.Dto;

namespace Application.Services.Order.PaymentSrv.Dto
{
    public class PaymentStartDto
    {
        public string PaymentCode { get; set; }
        public bool IsOnline { get; set; }
        public string ProductOrderId { get; set; }
        public long? PansionReserveId { get; set; }
        public long? SchoolReserveId { get; set; }
        public long? GroomerReserveId { get; set; }
        public long? ClinicReserveId { get; set; }
        public long? CoachReserveId { get; set; }
        public VenuePetResanRequest VenuePetResan { get; set; }
        internal VenuePetResanDraft VenuePetResanDraft { get; set; }
        internal bool? VenueWalletRequested { get; set; }
        public long? TripId { get; set; }
        public long? CargoId { get; set; }
        public long PaymentId { get; set; }
        public long? MerchantId { get; set; }
        public long? RebateId { get; set; }
        public double Amount { get; set; }
        public double GrossAmount { get; set; }
        public double RebateAmount { get; set; }
        public double WalletAmount { get; set; }
        public MerchantVDto Merchant { get; set; }
        public string PaymentUrl { get; set; }
        public bool PaymentIsLink { get; set; }
        public bool IsTestMode { get; set; }
        public string TestSuccessUrl { get; set; }
        public string TestFailureUrl { get; set; }
        public long? UserId { get; set; }
        public long TypeId { get; set; }
        public string CallBackTypeLabel { get; set; }
        public string CallBackId { get; set; }
        public string CallbackUrl { get; set; }
        // توکن/Authority که درگاه هنگام شروع داد؛ در Payment.Token ذخیره می‌شود تا callback فقط نتیجه‌ی همین پرداخت را بپذیرد
        public string GatewayToken { get; set; }
        public UserMinVDto User { get; set; }
    }
}
