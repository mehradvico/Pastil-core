using Application.Common.Dto.Result;
using Application.Services.PansionSrvs.PansionSrv.Iface;
using AutoMapper;
using Entities.Entities;
using Entities.Entities.PansionField;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Application.Services.PansionSrvs.PansionSrv.Dto
{
    public class PansionSearchDto : BaseSearchDto<Pansion, PansionVDto>, IPansionSearchFields
    {
        public PansionSearchDto(PansionInputDto dto, IQueryable<Pansion> list, IMapper mapper) : base(dto, list, mapper)
        {
            this.IsDaycare = dto.IsDaycare;
            this.OffersDaycare = dto.OffersDaycare;
            this.OffersNormalBoarding = dto.OffersNormalBoarding;
            this.IsInfectious = dto.IsInfectious;
            this.IsNonInfectiousCare = dto.IsNonInfectiousCare;
            this.Approve = dto.Approve;
            this.ProviderId = dto.ProviderId;
            this.NeighborhoodIds = dto.NeighborhoodIds;
            this.StateId = dto.StateId;
            this.CityId = dto.CityId;
            this.PetId = dto.PetId;
            this.Suggested = dto.Suggested;
            this.ShowToSite = dto.ShowToSite;
        }
        public bool? IsDaycare { get; set; }
        public bool? OffersDaycare { get; set; }
        public bool? OffersNormalBoarding { get; set; }
        public bool? IsInfectious { get; set; }
        public bool? IsNonInfectiousCare { get; set; }
        public long? ProviderId { get; set; }
        public bool? Approve { get; set; }
        public List<long> NeighborhoodIds { get; set; }
        public long? StateId { get; set; }
        public long? CityId { get; set; }
        public bool? Suggested { get; set; }
        public bool? ShowToSite { get; set; }
        public long? PetId { get; set; }
    }
}
