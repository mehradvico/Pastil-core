using Entities.Entities.CommonField;
using System;

namespace Entities.Entities
{
    public class TripDriverExclusion : Id_Field
    {
        public long TripId { get; set; }
        public long DriverId { get; set; }
        public int ReasonId { get; set; }
        public DateTime CreateDate { get; set; }

        public Trip Trip { get; set; }
        public Driver Driver { get; set; }
    }
}
