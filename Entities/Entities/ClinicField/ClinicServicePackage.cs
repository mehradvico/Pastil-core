using Entities.Entities.CommonField;
using System.Collections.Generic;

namespace Entities.Entities.ClinicField
{
    public class ClinicServicePackage : Name_Field
    {
        public System.DateTime UpdateDate { get; set; }

        public long ClinicServiceId { get; set; }
        public double Price { get; set; }
        public double PrePaymentPrice { get; set; }
        public long? PictureId { get; set; }
        public bool Active { get; set; }
        public string ActivationValue { get; set; }
        public string Discription { get; set; }
        /// <summary>سایزهای مجاز حیوان در قالب CSV با کدهای XS، S، M، L، XL و G. مقدار خالی یعنی همهٔ سایزها.</summary>
        public string PetSize { get; set; }
        public bool Deleted { get; set; }

        public ClinicService ClinicService { get; set; }
        public Picture Picture { get; set; }
        public ICollection<ClinicServicePackagePicture> Pictures { get; set; }
        public ICollection<ClinicServicePackageType> Types { get; set; }
    }
}
