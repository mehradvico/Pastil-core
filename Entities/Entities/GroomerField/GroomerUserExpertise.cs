using Entities.Entities.CommonField;

namespace Entities.Entities.GroomerField
{
    public class GroomerUserExpertise : Id_Field
    {
        public long GroomerUserId { get; set; }
        public long ExpertiseId { get; set; }
        public GroomerUser GroomerUser { get; set; }
        public ServiceCatalogField.Expertise Expertise { get; set; }
    }
}
