using Application.Common.Dto.Result;
using Application.Services.FinanceSrvs.SettlementReservationSrv.Dto;
using Application.Services.FinanceSrvs.SettlementReservationSrv.Iface;
using AutoMapper;
using Entities.Entities;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Application.Services.FinanceSrvs.SettlementReservationSrv.Dto
{
    public class SettlementReservationSearchDto : BaseSearchDto<SettlementReservation, SettlementReservationVDto>, ISettlementReservationSearchFields
    {
        public SettlementReservationSearchDto(SettlementReservationInputDto dto, IQueryable<SettlementReservation> list, IMapper mapper) : base(dto, list, mapper)
        {
            this.SettlementId = dto.SettlementId;
        }
        public long? SettlementId { get; set; }

    }
}
