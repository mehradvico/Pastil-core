using Application.Services.Filing.PictureSrv.Dto;

namespace Application.Services.ConsultationSrvs.ConsultationPackageSrv.Dto
{
    public class ConsultationPackageItemDto
    {
        /// <summary>Server-managed row modification time for cache revalidation.</summary>
        public System.DateTime? UpdateDate { get; set; }

        public long Id { get; set; }
        public int ChannelId { get; set; }
        public int DurationMinutes { get; set; }
        public double Price { get; set; }
        public bool Active { get; set; }
        public bool Approved { get; set; }
        public bool? Bookable { get; set; }
        public string Name { get; set; }
        public string Description { get; set; }
        public long? PictureId { get; set; }
        public PictureVDto Picture { get; set; }
        public int SortOrder { get; set; }
    }

    public class ConsultationPackagePublicVDto
    {
        public bool IsChatReservation { get; set; }
        public int? ResponseDeadlineMinutes { get; set; }
        /// <summary>Server-managed row modification time for cache revalidation.</summary>
        public System.DateTime? UpdateDate { get; set; }

        public long Id { get; set; }
        public long? ProviderId { get; set; }
        public long? ClinicId { get; set; }
        public long? CoachId { get; set; }
        public int ChannelId { get; set; }
        public int DurationMinutes { get; set; }
        public double Price { get; set; }
        public string Name { get; set; }
        public string Description { get; set; }
        public PictureVDto Picture { get; set; }
        public int SortOrder { get; set; }
        public bool ProviderOnline { get; set; }
        public bool Bookable { get; set; }
    }
}
