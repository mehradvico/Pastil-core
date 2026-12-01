using Application.Common.Dto.Field;
using Application.Services.Filing.PictureSrv.Dto;

namespace Application.Services.ConsultationSrvs.ConsultationPackageSrv.Dto
{
    public class SearchConsultationPackageDto : Name_FieldDto
    {
        /// <summary>Server-managed row modification time for cache revalidation.</summary>
        public System.DateTime? UpdateDate { get; set; }

        public long? ProviderId { get; set; }
        public long? ClinicId { get; set; }
        public long? CoachId { get; set; }
        // نام مرکز مالک (نمایندگی / کلینیک / مربی)
        public string ProviderName { get; set; }
        public int ChannelId { get; set; }
        public int DurationMinutes { get; set; }
        public double Price { get; set; }
        public string Description { get; set; }
        public PictureVDto Picture { get; set; }
    }
}
