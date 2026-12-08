using System;

namespace Application.Services.CommunicationSrvs.ConsultationOnlineSrv
{
    public static class ConsultationOnlineRules
    {
        public static readonly TimeSpan OnlineWindow = TimeSpan.FromHours(3);
        public static readonly TimeSpan CoachOnlineWindow = TimeSpan.FromHours(6);

        public static DateTime ExpiresAt(DateTime now) => now.Add(OnlineWindow);

        public static bool IsOnline(bool flag, DateTime? expiresAt, DateTime now)
            => flag && expiresAt.HasValue && now < expiresAt.Value;
    }
}
