using Entities.Entities;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Application.Services.Setting.NoticeSrv.Iface
{
    public sealed record TelegramTextEntity(string Type, int Offset, int Length, string Url = null);

    public interface ITelegramNoticeService
    {
        bool IsConfigured { get; }
        Task<TimeSpan?> SendNoticeAsync(long noticeId, string title, string message, string navigationUrl,
            string noticeTypeLabel, NoticeImportance importance, CancellationToken ct);
        Task SendFeedReportAsync(string text, IReadOnlyList<TelegramTextEntity> entities, CancellationToken ct);
        Task<TimeSpan?> SendFeedMilestoneAsync(long milestone, string text, IReadOnlyList<TelegramTextEntity> entities, CancellationToken ct);
    }
}
