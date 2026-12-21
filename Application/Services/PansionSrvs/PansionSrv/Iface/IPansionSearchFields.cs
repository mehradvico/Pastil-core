using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Application.Services.PansionSrvs.PansionSrv.Iface
{
    public interface IPansionSearchFields
    {
        public bool? IsDaycare { get; set; }
        public bool? OffersDaycare { get; set; }
        public bool? OffersNormalBoarding { get; set; }
        public bool? IsInfectious { get; set; }
        public bool? IsNonInfectiousCare { get; set; }
        public long? ProviderId { get; set; }
        public bool? Approve { get; set; }
        public long? StateId { get; set; }
        public long? CityId { get; set; }
        public List<long> NeighborhoodIds { get; set; }
        public bool? Suggested { get; set; }
        public bool? ShowToSite { get; set; }
        public long? PetId { get; set; }
    }
}
