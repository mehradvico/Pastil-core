using Application.Common.Dto.Field;
using Application.Services.LocationFields.StateSrv.Dto;
using System.Runtime.Serialization;

namespace Application.Services.LocationFields.CitySrv.Dto
{
    public class CityDto : Name_FieldDto
    {
        /// <summary>Read-only server timestamp; callers do not need to submit this value.</summary>
        public System.DateTime UpdateDate { get; set; }

        public int StateId { get; set; }
        [IgnoreDataMember]
        public StateDto State { get; set; }
    }
}
