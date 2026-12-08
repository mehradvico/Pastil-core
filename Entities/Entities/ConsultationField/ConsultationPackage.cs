using Entities.Entities.CommonField;
using System;

namespace Entities.Entities
{
    public class ConsultationPackage : Id_Field
    {
        public long? ProviderId { get; set; }
        public long? ClinicId { get; set; }
        public long? CoachId { get; set; }
        public int ChannelId { get; set; }
        public int DurationMinutes { get; set; }
        public string Name { get; set; }
        public string Description { get; set; }
        public long? PictureId { get; set; }
        public int SortOrder { get; set; }
        public double Price { get; set; }
        public decimal CommissionPercent { get; set; }
        public bool Bookable { get; set; }
        public bool Active { get; set; }
        public bool Approved { get; set; }
        public bool Deleted { get; set; }
        public DateTime CreateDate { get; set; }
        public DateTime? UpdateDate { get; set; }

        public ProviderField.Provider Provider { get; set; }
        public ClinicField.Clinic Clinic { get; set; }
        public CoachField.Coach Coach { get; set; }
        public Picture Picture { get; set; }
    }
}
