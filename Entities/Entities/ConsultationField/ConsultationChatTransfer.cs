using Entities.Entities.CommonField;
using System;

namespace Entities.Entities
{
    public class ConsultationChatTransfer : Id_Field
    {
        public long ConsultationPurchaseId { get; set; }
        public int Revision { get; set; }
        public long SourcePackageId { get; set; }
        public long TargetPackageId { get; set; }
        public long? SourceAgentUserId { get; set; }
        public long? TargetAgentUserId { get; set; }
        public long AdminUserId { get; set; }
        public string Reason { get; set; }
        public DateTime CreateDate { get; set; }
        public DateTime? PreviousDeadline { get; set; }
        public DateTime StartDeadline { get; set; }
    }
}
