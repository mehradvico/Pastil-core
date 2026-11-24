using Entities.Entities.CommonField;
using Entities.Entities.LocationField;
using Entities.Entities.Security;

namespace Entities.Entities
{
    public class Driver : Name_Field
    {
        public long OwnerId { get; set; }
        public string Phone { get; set; }

        public string Vehicle { get; set; }
        public string LicensePlateNumber { get; set; }
        public string OwnerDetail { get; set; }
        public bool Active { get; set; }
        /// <summary>null = کلاینت قدیمی هنوز وضعیت سروری را تنظیم نکرده؛ زمان گذشته = آفلاین.</summary>
        public System.DateTime? OnlineExpiresAtUtc { get; set; }
        public bool Deleted { get; set; }
        // درصد کمیسیون سایت از مبلغ هر سفر این راننده (۰ تا ۱۰۰)؛ null = هنوز تنظیم نشده (سهم سایت صفر حساب می‌شود)
        public decimal? CommissionPercent { get; set; }
        public int Rate { get; set; }
        public long? ProfilePictureId { get; set; }
        public long? CertificatePictureId { get; set; }
        public long? VehicleCardPictureId { get; set; }
        // پشتِ کارت خودرو و پشتِ گواهینامه (CertificatePictureId/VehicleCardPictureId = روی کارت)
        public long? CertificateBackPictureId { get; set; }
        public long? VehicleCardBackPictureId { get; set; }
        public long CityId { get; set; }
        public long? NeighborhoodId { get; set; }
        public long StatusId { get; set; }
        public string AdminDetail { get; set; }
        public bool Approved { get; set; }

        // نوع خودروی راننده (سواری/وانت) - Code از CodeGroup «نوع خودرو»، برای
        // جدا کردن راننده‌های سواری و وانت در Broadcast سفرها.
        public long? VehicleTypeId { get; set; }
        public Code VehicleType { get; set; }
        public City City { get; set; }
        public Neighborhood Neighborhood { get; set; }
        public Picture ProfilePicture { get; set; }
        public Picture CertificatePicture { get; set; }
        public Picture VehicleCardPicture { get; set; }
        public Picture CertificateBackPicture { get; set; }
        public Picture VehicleCardBackPicture { get; set; }
        public User Owner { get; set; }
        public Code Status { get; set; }
    }
}
