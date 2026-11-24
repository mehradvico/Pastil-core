using Application.Common.Dto.Field;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Application.Services.FinanceSrvs.SettlementReservationSrv.Dto
{
    public class SettlementReservationDto : Id_FieldDto
    {
        public long? PansionReserveId { get; set; }
        public long? ConsultationPurchaseId { get; set; }
        public long? SchoolReserveId { get; set; }
        public long SettlementId { get; set; }
    }
}
