using Entities.Entities;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Application.Services.Setting.NoticeSrv.Iface
{
    public sealed record TelegramTextEntity(string Type, int Offset, int Length);

    public interface ITelegramNoticeService
    {
        void QueueNotice(long noticeId, string title, string message, string navigationUrl = null, NoticeImportance importance = NoticeImportance.Normal);
        Task SendFeedReportAsync(string text, IReadOnlyList<TelegramTextEntity> entities, CancellationToken ct);
    }
}
