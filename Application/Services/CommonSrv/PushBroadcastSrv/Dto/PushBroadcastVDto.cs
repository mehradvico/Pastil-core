using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Application.Services.CommonSrv.PushBroadcastSrv.Dto
{
    public class PushBroadcastVDto
    {
        public int Sent { get; set; }
        public int TargetedInboxCount { get; set; }
        public int Failed { get; set; }
        public int FcmAccepted { get; set; }
        public int WebPushAccepted { get; set; }
    }
}
