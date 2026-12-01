using Application.Common.Dto.Field;

namespace Application.Services.LocationFields.CountrySrv.Dto
{
    public class CountryDto : Name_FieldDto
    {
        /// <summary>Read-only server timestamp; callers do not need to submit this value.</summary>
        public System.DateTime UpdateDate { get; set; }

        public string EnName { get; set; }
    }
}
