using Entities.Entities.CommonField;
using Entities.Entities.Security;
using System;
using System.Collections.Generic;

namespace Entities.Entities
{
    public class OnlineSession : Id_Field
    {
        public long InitiatorUserId { get; set; }
        public long TargetUserId { get; set; }
        public int ChannelId { get; set; }
        public DateTime CreateDate { get; set; }
        public DateTime? EndDate { get; set; }
        public DateTime? ExpireDate { get; set; }
        public long? TripId { get; set; }
        public long? ConsultationPurchaseId { get; set; }
        public DateTime? CallStartDate { get; set; }
        public DateTime? CallEndDate { get; set; }
        public int CallSeconds { get; set; }

        public User InitiatorUser { get; set; }
        public User TargetUser { get; set; }
        public ICollection<OnlineSessionMessage> Messages { get; set; }
    }
}
