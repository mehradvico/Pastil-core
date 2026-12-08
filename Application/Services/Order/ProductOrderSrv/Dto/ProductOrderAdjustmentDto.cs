namespace Application.Services.Order.ProductOrderSrv.Dto
{
    public class ProductOrderCancelInputDto
    {
        public string OrderId { get; set; }

        /// <summary>دلیل لغو؛ در پیامک ادمین می‌آید (برای فروشنده الزامی، برای ادمین اختیاری).</summary>
        public string Reason { get; set; }
    }

    public class ProductOrderItemAdjustInputDto
    {
        public long ProductOrderItemId { get; set; }
        public int NewCount { get; set; }
        public string Reason { get; set; }
    }
}
