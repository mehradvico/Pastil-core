using Application.Common.Dto.Field;

namespace Application.Services.LocationFields.CitySrv.Dto
{
    public class CityStateVDto : Name_FieldDto
    {
        /// <summary>Server-managed row modification time; compare the complete value for cache revalidation.</summary>
        public System.DateTime UpdateDate { get; set; }

        public long StateId { get; set; }
        public string StateName { get; set; }
        public string FullName { get; set; }
    }
}
