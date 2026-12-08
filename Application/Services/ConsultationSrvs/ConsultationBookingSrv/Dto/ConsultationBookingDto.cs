using System;
using System.Collections.Generic;

namespace Application.Services.ConsultationSrvs.ConsultationBookingSrv.Dto
{
    public class ConsultationAvailabilityWindowDto
    {
        public int WeekDayId { get; set; }
        public string Start { get; set; }
        public string End { get; set; }
        public int Capacity { get; set; } = 1;
    }

    public class ConsultationSlotVDto
    {
        public DateTime Start { get; set; }
        public DateTime End { get; set; }
        public bool Available { get; set; }
    }

    public class ConsultationSlotsVDto
    {
        public long PackageId { get; set; }
        public int DurationMinutes { get; set; }
        public DateTime Date { get; set; }
        public List<ConsultationSlotVDto> Slots { get; set; } = new();
        public DateTime ServerNow { get; set; }
    }

    public class ConsultationBookingDayVDto
    {
        public DateTime Date { get; set; }
        public int WeekDayId { get; set; }
        public int AvailableSlots { get; set; }
    }

    public class ConsultationBookingDaysVDto
    {
        public long PackageId { get; set; }
        public int DurationMinutes { get; set; }
        public List<ConsultationBookingDayVDto> Days { get; set; } = new();
        public DateTime ServerNow { get; set; }
    }
}
