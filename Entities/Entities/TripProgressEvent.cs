using Entities.Entities.CommonField;
using System;

namespace Entities.Entities
{
    public class TripProgressEvent : Id_Field
    {
        public long TripId { get; set; }
        public string Kind { get; set; }
        public bool IsReturnLeg { get; set; }
        public DateTimeOffset OccurredAt { get; set; }
        public Trip Trip { get; set; }
    }
}
