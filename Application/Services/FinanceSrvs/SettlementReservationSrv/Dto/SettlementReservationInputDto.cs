using Application.Common.Dto.Input;
using Application.Services.FinanceSrvs.SettlementReservationSrv.Iface;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Application.Services.FinanceSrvs.SettlementReservationSrv.Dto
{
    public class SettlementReservationInputDto : BaseInputDto, ISettlementReservationSearchFields
    {
        public long? SettlementId { get; set; }
    }
}
