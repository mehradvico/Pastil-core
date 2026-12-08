using Entities.Entities.CommonField;
using Entities.Entities.Security;
using System;
using System.Collections.Generic;

namespace Entities.Entities.PrescriptionField
{
    public class OnlinePrescription : Id_Field
    {
        public long? ClinicReserveId { get; set; }
        public long? ConsultationPurchaseId { get; set; }
        public long AuthorUserId { get; set; }
        public string Text { get; set; }
        public DateTime CreateDate { get; set; }
        public DateTime? UpdateDate { get; set; }
        public bool Deleted { get; set; }

        public Entities.ClinicField.ClinicReserve ClinicReserve { get; set; }
        public ConsultationPurchase ConsultationPurchase { get; set; }
        public User AuthorUser { get; set; }
        public ICollection<OnlinePrescriptionPicture> Pictures { get; set; }
    }

    public class OnlinePrescriptionPicture : Id_Field
    {
        public long OnlinePrescriptionId { get; set; }
        public long PictureId { get; set; }
        public int SortOrder { get; set; }
        public OnlinePrescription OnlinePrescription { get; set; }
        public Picture Picture { get; set; }
    }
}
