using Application.Common.Dto.Field;

namespace Application.Services.LocationFields.CountrySrv.Dto
{
    public class CountryVDto : Name_FieldDto
    {
        /// <summary>Server-managed row modification time; compare the complete value for cache revalidation.</summary>
        public System.DateTime UpdateDate { get; set; }

        public string EnName { get; set; }
    }
}
