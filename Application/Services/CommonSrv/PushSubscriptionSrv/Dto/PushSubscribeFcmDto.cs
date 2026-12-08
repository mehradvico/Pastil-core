using System;

namespace Application.Services.CommonSrv.PushSubscriptionSrv.Dto
{
    public class PushSubscribeFcmDto
    {
        public Guid DeviceKey { get; set; }
        public string FcmToken { get; set; }
        public string Platform { get; set; }
        public string UserAgent { get; set; }
    }
}
