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
        // Set by the scheduler so one-time scheduled campaigns share the marketing allowance too.
        [System.Text.Json.Serialization.JsonIgnore]
        public bool ScheduledDispatch { get; internal set; }
    }
}
