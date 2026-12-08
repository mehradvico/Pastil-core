using Application.Services.Setting.NoticeSrv.Dto;
using Application.Services.Setting.NoticeSrv.Iface;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Application.Common.Interface;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Application.Services.ReservationReviewSrv
{
    public class ReservationRefundNoticeJob
    {
        private readonly IDataBaseContext _context;
        private readonly INoticeEventService _notices;
        private readonly ILogger<ReservationRefundNoticeJob> _logger;
        public ReservationRefundNoticeJob(IDataBaseContext context, INoticeEventService notices, ILogger<ReservationRefundNoticeJob> logger)
        { _context = context; _notices = notices; _logger = logger; }
        public async Task RunAsync(CancellationToken ct = default)
        {
            var rows = await _context.ReservationRefundRequests.AsNoTracking()
                .Where(r => r.Status == "pending" && r.NoticeNotifiedAt == null).OrderBy(r => r.Id).Take(100).ToListAsync(ct);
            foreach (var r in rows)
            {
                try
                {
                    var elapsed = r.DueAt.HasValue && r.DueAt < DateTime.Now
                        ? $"{Math.Floor((DateTime.Now - r.DueAt.Value).TotalHours):N0} ساعت از زمان رزرو گذشته است. " : "";
                    var result = await _notices.CreateAsync(new NoticeCreateDto
                    {
                        Label = "ReservationRefund.Pending", ReferenceType = r.Kind + "Reserve", ReferenceId = r.ReserveId,
                        DeduplicationKey = "ReservationRefund.Pending:" + r.Id,
                        Metadata = new Dictionary<string, string>
                        {
                            ["reserveId"] = r.ReserveId.ToString(CultureInfo.InvariantCulture), ["kind"] = r.Kind switch
                            { "clinic" => "کلینیک", "coach" => "مربی", "groomer" => "آرایشگاه", "pansion" => "پانسیون", "school" => "مدرسه", _ => r.Kind },
                            ["amount"] = r.Amount.ToString("N0", CultureInfo.InvariantCulture), ["reason"] = r.Reason ?? "",
                            ["elapsed"] = elapsed, ["url"] = $"/admin/{r.Kind}reserve/detail-{r.ReserveId}"
                        }
                    });
                    if (result.IsSuccess)
                        await _context.ReservationRefundRequests.Where(x => x.Id == r.Id && x.NoticeNotifiedAt == null)
                            .ExecuteUpdateAsync(s => s.SetProperty(x => x.NoticeNotifiedAt, DateTime.Now), ct);
                }
                catch (Exception ex) { _logger.LogError(ex, "Refund notice {RefundId} will be retried.", r.Id); }
            }
        }
    }
}
