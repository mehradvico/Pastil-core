using Application.Common.Dto.Field;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Application.Services.Accounting.PetBreedSrv.Dto
{
    public class PetBreedDto : Name_FieldDto
    {
        /// <summary>Read-only server timestamp; callers do not need to submit this value.</summary>
        public System.DateTime UpdateDate { get; set; }

        public long PetId { get; set; }
        public int Priority { get; set; }
        public string Label { get; set; }
        public string Slug { get; set; }
        public long? PictureId { get; set; }
    }
}
