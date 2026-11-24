using Application.Common.Interface;
using Application.Services.FinanceSrvs.SettlementReservationSrv.Dto;
using Entities.Entities;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Application.Services.FinanceSrvs.SettlementReservationSrv.Iface
{
    public interface ISettlementReservationService : ICommonSrv<SettlementReservation, SettlementReservationDto>
    {
    }
}
