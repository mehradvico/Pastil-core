using Application.Common.Dto.Result;
using Application.Common.PostCommit;
using Application.Common.Helpers;
using Application.Services.CommonSrv.PushNotificationSrv.Iface;
using Application.Services.Setting.NoticeSrv.Dto;
using Application.Services.Setting.NoticeSrv.Iface;
using AutoMapper;
using Entities.Entities;
using Microsoft.AspNetCore.Http;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Persistence.Interface;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace Application.Services.Setting.NoticeSrv
{
    public class NoticeEventService : INoticeEventService
    {
        private readonly IDataBaseContext _context;
        private readonly IMapper _mapper;
        private readonly INoticeRealtimePublisher _realtimePublisher;
        private readonly IPushNotificationService _pushNotificationService;
        private readonly ILogger<NoticeEventService> _logger;
        private readonly IHttpContextAccessor _httpContextAccessor;
        private readonly IPanelNoticePushService _panelPush;
        private readonly IPostCommitQueue _postCommit;
        private readonly ITelegramNoticeService _telegram;

        public NoticeEventService(IDataBaseContext context, IMapper mapper, INoticeRealtimePublisher realtimePublisher, IPushNotificationService pushNotificationService, ILogger<NoticeEventService> logger, IHttpContextAccessor httpContextAccessor, IPanelNoticePushService panelPush = null, IPostCommitQueue postCommit = null, ITelegramNoticeService telegram = null)
        {
            _telegram = telegram;
            _panelPush = panelPush;
            _postCommit = postCommit;
            _context = context;
            _mapper = mapper;
            _realtimePublisher = realtimePublisher;
            _pushNotificationService = pushNotificationService;
            _logger = logger;
            _httpContextAccessor = httpContextAccessor;
        }

        public async Task<BaseResultDto<NoticeDto>> CreateAsync(NoticeCreateDto dto)
        {
            if (IsAdminEndpoint())
                return new BaseResultDto<NoticeDto>(true, (NoticeDto)null);
            if (dto == null || string.IsNullOrWhiteSpace(dto.Label))
                return new BaseResultDto<NoticeDto>(false, "Notice label is required.", null);
            // اعلان «ارسال پیامک» دیگر هرگز ساخته نمی‌شود (رویداد اصلی مثل «ثبت‌نام کاربر جدید» خودش اعلان دارد)
            if (dto.Label == NoticeTypeLabels.SmsSent)
                return new BaseResultDto<NoticeDto>(true, (NoticeDto)null);
            var noticeType = await _context.NoticeTypes.FirstOrDefaultAsync(x => x.Label == dto.Label && x.IsActive);
            if (noticeType == null)
                return new BaseResultDto<NoticeDto>(false, "Active notice type was not found.", null);
            var metadata = GetMetadata(dto);
            var metadataJson = JsonSerializer.Serialize(metadata);
            var deduplicationKey = GetDeduplicationKey(dto, metadataJson);
            var duplicate = await NoticeQuery().FirstOrDefaultAsync(x => x.DeduplicationKey == deduplicationKey);
            if (duplicate != null)
                return new BaseResultDto<NoticeDto>(true, _mapper.Map<NoticeDto>(duplicate));
            var display = metadata;
            var noticeText = noticeType.Title + " " + noticeType.Name;
            if (dto.ReferenceId is long id && (noticeText.Contains("{referenceId}", StringComparison.OrdinalIgnoreCase) ||
                noticeText.Contains("{reserveId}", StringComparison.OrdinalIgnoreCase) ||
                noticeText.Contains("{reserveCode}", StringComparison.OrdinalIgnoreCase)))
            {
                var code = await ReservationPublicCode.ForDisplayAsync(_context, dto.ReferenceType, id);
                if (code != null)
                    display = new Dictionary<string, string>(metadata, StringComparer.OrdinalIgnoreCase)
                    {
                        ["referenceId"] = code, ["reserveId"] = code, ["reserveCode"] = code
                    };
            }
            var now = DateTime.UtcNow;
            var notice = new Notice
            {
                NoticeTypeId = noticeType.Id,
                ActorUserId = dto.ActorUserId,
                ReferenceType = string.IsNullOrWhiteSpace(dto.ReferenceType) ? dto.Label : dto.ReferenceType.Trim(),
                ReferenceId = dto.ReferenceId,
                Title = Render(noticeType.Title, display),
                Message = Render(noticeType.Name, display),
                NavigationUrl = NoticeNavigationResolver.Resolve(
                    Render(noticeType.NavigationTemplate, metadata),
                    noticeType.Label,
                    dto.ReferenceType,
                    dto.ReferenceId,
                    metadata,
                    dto.ActorUserId),
                MetadataJson = metadataJson,
                DeduplicationKey = deduplicationKey,
                CreateDateUtc = now,
                ArchiveDueAtUtc = now.AddDays(7)
            };
            await _context.Notices.AddAsync(notice);
            try
            {
                await _context.SaveChangesAsync();
            }
            catch (DbUpdateException ex) when (IsUniqueConstraintViolation(ex))
            {
                _context.Entry(notice).State = EntityState.Detached;
                duplicate = await NoticeQuery().FirstOrDefaultAsync(x => x.DeduplicationKey == deduplicationKey);
                return new BaseResultDto<NoticeDto>(duplicate != null, _mapper.Map<NoticeDto>(duplicate));
            }
            var created = await NoticeQuery().FirstAsync(x => x.Id == notice.Id);
            await DispatchAsync(created);
            return new BaseResultDto<NoticeDto>(true, _mapper.Map<NoticeDto>(created));
        }

        private async Task DispatchAsync(Notice notice)
        {
            // Telegram mirrors every level, independently of the system-push preference.
            try
            {
                var id = notice.Id;
                var title = notice.Title;
                var message = notice.Message;
                var navigationUrl = notice.NavigationUrl;
                var importance = notice.NoticeType.Importance;
                if (_postCommit?.IsActive == true && _context.CurrentTransaction != null)
                    _postCommit.Add($"telegram-notice:{id}", services =>
                    {
                        services.GetRequiredService<ITelegramNoticeService>().QueueNotice(id, title, message, navigationUrl, importance);
                        return Task.CompletedTask;
                    });
                else
                    _telegram?.QueueNotice(id, title, message, navigationUrl, importance);
            }
            catch (Exception ex)
            {
                _logger.LogWarning("Queueing Telegram notice {NoticeId} failed ({ExceptionType})", notice.Id, ex.GetType().Name);
            }
            // اعلان «عادی» فقط درون پنل نمایش داده می‌شود (toast + صدا)، بدون پوش سیستمی.
            if (!notice.NoticeType.SendPush)
                return;
            var dto = _mapper.Map<NoticeVDto>(notice);
            if (_postCommit?.IsActive == true && _context.CurrentTransaction != null)
            {
                var id = notice.Id;
                var title = notice.Title;
                var message = notice.Message;
                var url = notice.NavigationUrl;
                _postCommit.Add($"panel-push:{id}", services =>
                {
                    services.GetRequiredService<IPanelNoticePushService>().QueueNotice(id, title, message, url);
                    return Task.CompletedTask;
                });
                _postCommit.Add($"panel-realtime:{id}", services =>
                    services.GetRequiredService<INoticeRealtimePublisher>().PublishAsync(dto));
                return;
            }
            // «مهم» و «بحرانی»: پوش سیستمی فقط به دستگاه‌هایی که خودِ ادمین در هدر پنل فعال کرده (Platform=panel)؛ در پس‌زمینه، بدون معطلی درخواست اصلی
            try
            {
                _panelPush?.QueueNotice(notice.Id, notice.Title, notice.Message, notice.NavigationUrl);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Queueing panel push failed for NoticeId {NoticeId}", notice.Id);
            }
            try
            {
                await _realtimePublisher.PublishAsync(dto);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Realtime notice delivery failed for NoticeId {NoticeId}", notice.Id);
            }
        }

        private IQueryable<Notice> NoticeQuery()
        {
            return _context.Notices.Include(x => x.NoticeType).Include(x => x.ActorUser).Include(x => x.Read).ThenInclude(x => x.Admin);
        }

        private static Dictionary<string, string> GetMetadata(NoticeCreateDto dto)
        {
            var metadata = new Dictionary<string, string>(dto.Metadata ?? new Dictionary<string, string>(), StringComparer.OrdinalIgnoreCase);
            if (dto.ReferenceId.HasValue)
                metadata["referenceId"] = dto.ReferenceId.Value.ToString();
            if (!string.IsNullOrWhiteSpace(dto.ReferenceType))
                metadata["referenceType"] = dto.ReferenceType.Trim();
            return metadata;
        }

        private static string GetDeduplicationKey(NoticeCreateDto dto, string metadataJson)
        {
            if (!string.IsNullOrWhiteSpace(dto.DeduplicationKey))
            {
                var key = dto.DeduplicationKey.Trim();
                return key.Length <= 450 ? key : Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key)));
            }
            var source = $"{dto.Label}:{dto.ReferenceType}:{dto.ReferenceId}:{metadataJson}";
            return $"{dto.Label}:{Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(source)))}";
        }

        private static string Render(string template, Dictionary<string, string> metadata)
        {
            if (string.IsNullOrWhiteSpace(template))
                return string.Empty;
            foreach (var item in metadata)
                template = template.Replace($"{{{item.Key}}}", item.Value ?? string.Empty, StringComparison.OrdinalIgnoreCase);
            return template;
        }

        private static bool IsUniqueConstraintViolation(DbUpdateException exception)
        {
            return exception.InnerException is SqlException sqlException && (sqlException.Number == 2601 || sqlException.Number == 2627);
        }

        private bool IsAdminEndpoint()
        {
            var context = _httpContextAccessor.HttpContext;
            if (context == null)
                return false;
            var area = context.Request.RouteValues["area"]?.ToString();
            return string.Equals(area, "Admin", StringComparison.OrdinalIgnoreCase) || context.Request.Path.StartsWithSegments("/api/Admin", StringComparison.OrdinalIgnoreCase);
        }
    }
}
