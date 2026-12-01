using Application.Common.Dto.Field;
using Application.Services.LocationFields.StateSrv.Dto;

namespace Application.Services.LocationFields.CitySrv.Dto
{
    public class CityVDto : Name_FieldDto
    {
        /// <summary>Server-managed row modification time; compare the complete value for cache revalidation.</summary>
        public System.DateTime UpdateDate { get; set; }

        public long StateId { get; set; }
        public StateVDto State { get; set; }
    }
}
