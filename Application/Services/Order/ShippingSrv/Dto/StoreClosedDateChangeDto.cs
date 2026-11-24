using System.Collections.Generic;

namespace Application.Services.Order.ShippingSrv.Dto
{
    public class StoreClosedDateChangeDto
    {
        /// <summary>تاریخ میلادیِ روز محلی تهران، به شکل yyyy-MM-dd.</summary>
        public List<string> Dates { get; set; }
        /// <summary>true = تعطیل، false = بازگشایی.</summary>
        public bool Closed { get; set; }
    }
}
