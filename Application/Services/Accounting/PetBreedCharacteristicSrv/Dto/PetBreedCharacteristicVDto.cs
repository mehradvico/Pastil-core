using Application.Common.Dto.Field;

namespace Application.Services.Accounting.PetBreedCharacteristicSrv.Dto
{
    public class PetBreedCharacteristicVDto : Name_FieldDto
    {
        /// <summary>Server-managed row modification time; compare the complete value for cache revalidation.</summary>
        public System.DateTime UpdateDate { get; set; }

        public long PetBreedId { get; set; }
        public bool IsPositive { get; set; }
        public int Priority { get; set; }
    }
}
