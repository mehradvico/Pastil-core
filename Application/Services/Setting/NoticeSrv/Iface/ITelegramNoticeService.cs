using Entities.Entities;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Application.Services.Setting.NoticeSrv.Iface
{
    public sealed record TelegramTextEntity(string Type, int Offset, int Length);

    public interface ITelegramNoticeService
    {
        bool IsConfigured { get; }
        // Null means Telegram acknowledged delivery. Otherwise retry after the returned interval.
        Task<TimeSpan?> SendNoticeAsync(long noticeId, string title, string message, string navigationUrl, NoticeImportance importance, CancellationToken ct);
        Task SendFeedReportAsync(string text, IReadOnlyList<TelegramTextEntity> entities, CancellationToken ct);
    }
}
