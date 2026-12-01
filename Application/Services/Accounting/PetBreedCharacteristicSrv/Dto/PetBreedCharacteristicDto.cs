using Application.Common.Dto.Field;

namespace Application.Services.Accounting.PetBreedCharacteristicSrv.Dto
{
    public class PetBreedCharacteristicDto : Name_FieldDto
    {
        /// <summary>Read-only server timestamp; callers do not need to submit this value.</summary>
        public System.DateTime UpdateDate { get; set; }

        public long PetBreedId { get; set; }
        public bool IsPositive { get; set; }
        public int Priority { get; set; }
    }
}
