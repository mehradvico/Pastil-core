using Application.Common.Dto.Field;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Application.Services.TripSrv.TripSrv.Dto
{
    public class TripUserChangeStatusDto : Id_FieldDto
    {
        public long TripStatusId { get; set; }
        public int? UserRate { get; set; }
        public string UserComment { get; set; }
    }
}
