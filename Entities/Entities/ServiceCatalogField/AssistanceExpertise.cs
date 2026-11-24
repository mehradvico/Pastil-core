using Entities.Entities.CommonField;

namespace Entities.Entities.ServiceCatalogField
{
    // تخصص‌های مرتبط با یک «خدمت» (مثلاً زایمان ← متخصص زنان و زایمان).
    public class AssistanceExpertise : Id_Field
    {
        public long AssistanceId { get; set; }
        public long ExpertiseId { get; set; }
        public Assistance Assistance { get; set; }
        public Expertise Expertise { get; set; }
    }
}
