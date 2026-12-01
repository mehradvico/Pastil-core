using Entities.Entities.CommonField;

namespace Entities.Entities.ClinicField
{
    public class ClinicType : Id_Field
    {
        public System.DateTime UpdateDate { get; set; }

        public long ClinicId { get; set; }
        public long TypeId { get; set; }
        public bool Deleted { get; set; }

        public Clinic Clinic { get; set; }
        public Code Type { get; set; }
    }
}
