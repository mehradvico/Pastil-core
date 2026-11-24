using Entities.Entities.CommonField;

namespace Entities.Entities
{
    public class ReserveExtraPackage : Id_Field
    {
        public string Kind { get; set; }
        public long VenueId { get; set; }
        public string Name { get; set; }
        public double Price { get; set; }
        public bool Active { get; set; } = true;
    }

    public class ReserveExtraPackageItem : Id_Field
    {
        public string Kind { get; set; }
        public long ReserveId { get; set; }
        public long PackageId { get; set; }
        public string Name { get; set; }
        public double Price { get; set; }
        public bool Removed { get; set; }
        public string RemovalReason { get; set; }
        public long ChangedByUserId { get; set; }
        public System.DateTime ChangedAt { get; set; }
    }
}
