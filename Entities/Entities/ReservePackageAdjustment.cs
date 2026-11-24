using Entities.Entities.CommonField;
using System;

namespace Entities.Entities
{
    public class ReservePackageAdjustment : Id_Field
    {
        public string Kind { get; set; }
        public long ReserveId { get; set; }
        public long PackageId { get; set; }
        public string PackageName { get; set; }
        public string Action { get; set; }
        public double PackagePrice { get; set; }
        public double OnlineAmount { get; set; }
        public double RefundAmount { get; set; }
        public string Reason { get; set; }
        public long ActorUserId { get; set; }
        public bool ByAdmin { get; set; }
        public DateTime CreatedAt { get; set; }
    }
}
