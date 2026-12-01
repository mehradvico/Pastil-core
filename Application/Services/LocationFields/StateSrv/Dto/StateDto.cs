using Application.Common.Dto.Field;
using System.Globalization;

namespace Application.Services.LocationFields.StateSrv.Dto
{
    public class StateDto : Name_FieldDto
    {
        /// <summary>Read-only server timestamp; callers do not need to submit this value.</summary>
        public System.DateTime UpdateDate { get; set; }

        public string EnName { get; set; }
        public long CountryId { get; set; }
    }
}
