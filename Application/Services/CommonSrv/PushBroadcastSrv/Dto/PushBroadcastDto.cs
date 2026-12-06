using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Application.Services.CommonSrv.PushBroadcastSrv.Dto
{
    public class PushBroadcastDto
    {
        public long PushMessageId { get; set; }
        // Keep the same contact key if the scheduler revisits an occurrence after midnight.
        [System.Text.Json.Serialization.JsonIgnore]
        public DateTime? ScheduledOccurrence { get; internal set; }
    }
}
