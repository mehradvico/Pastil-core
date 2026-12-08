using System;

namespace Application.Services.Order.ShippingSrv.Dto
{
    public class StoreWorkingHourDto
    {
        public DayOfWeek DayOfWeek { get; set; }
        public string OpenTime { get; set; }
        public string CloseTime { get; set; }
    }
}
