using Entities.Entities.CommonField;

namespace Entities.Entities.CoachField
{
    public class CoachUserExpertise : Id_Field
    {
        public long CoachUserId { get; set; }
        public long ExpertiseId { get; set; }
        public CoachUser CoachUser { get; set; }
        public ServiceCatalogField.Expertise Expertise { get; set; }
    }
}
