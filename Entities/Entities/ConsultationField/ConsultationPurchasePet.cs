using Entities.Entities.CommonField;
using System;

namespace Entities.Entities
{
    public class ConsultationPurchasePet : Id_Field
    {
        public long ConsultationPurchaseId { get; set; }
        public long UserPetId { get; set; }
        public DateTime CreateDate { get; set; }

        public ConsultationPurchase ConsultationPurchase { get; set; }
        public UserPet UserPet { get; set; }
    }
}
