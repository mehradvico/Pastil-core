using Entities.Entities.CommonField;

namespace Entities.Entities.ClinicField
{
    public class ClinicUserExpertise : Id_Field
    {
        public long ClinicUserId { get; set; }
        public long ExpertiseId { get; set; }
        public ClinicUser ClinicUser { get; set; }
        public ServiceCatalogField.Expertise Expertise { get; set; }
    }
}
