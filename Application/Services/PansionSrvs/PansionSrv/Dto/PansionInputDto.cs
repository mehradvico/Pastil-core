using Application.Common.Dto.Input;
using Application.Services.PansionSrvs.PansionSrv.Iface;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Application.Services.PansionSrvs.PansionSrv.Dto
{
    public class PansionInputDto : BaseInputDto, IPansionSearchFields
    {
        public bool? IsDaycare { get; set; }
        public long? ProviderId { get; set; }
        public long? OwnerUserId { get; set; }
        public bool? Approve { get; set; }
        public List<long> NeighborhoodIds { get; set; }
        public long? StateId { get; set; }
        public long? CityId { get; set; }
        public bool? Suggested { get; set; }
        public bool? ShowToSite { get; set; }
        public long? PetId { get; set; }
        public bool? IsInfectious { get; set; }

        /// <summary>فیلتر پذیرش بیمار غیرعفونی. برای پانسیون عادی، این فیلد و IsInfectious هر دو false هستند.</summary>
        public bool? IsNonInfectiousCare { get; set; }
    }
}
