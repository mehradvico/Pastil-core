using Entities.Entities.CommonField;
using Entities.Entities.PansionField;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Entities.Entities
{
    public class SettlementReservation : Id_Field
    {
        public long? PansionReserveId { get; set; }
        public long? ConsultationPurchaseId { get; set; }
        public long? SchoolReserveId { get; set; }
        public long SettlementId { get; set; }

        public Settlement Settlement { get; set; }
        public PansionReserve PansionReserve { get; set; }
        public ConsultationPurchase ConsultationPurchase { get; set; }
        public Entities.SchoolField.SchoolReserve SchoolReserve { get; set; }
    }
}
