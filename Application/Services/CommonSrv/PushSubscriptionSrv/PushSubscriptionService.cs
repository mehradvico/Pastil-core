using Application.Common.Dto.Result;
using Application.Common.Enumerable;
using Application.Services.CommonSrv.PushSubscriptionSrv.Dto;
using Application.Services.CommonSrv.PushSubscriptionSrv.Iface;
using AutoMapper;
using Entities.Entities;
using Microsoft.EntityFrameworkCore;
using Application.Common.Interface;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace Application.Services.CommonSrv.PushSubscriptionSrv
{
    public class PushSubscriptionService : IPushSubscriptionService
    {
        private readonly IDataBaseContext _context;
        private readonly IMapper _mapper;

        public PushSubscriptionService(IDataBaseContext context, IMapper mapper)
        {
            _context = context;
            _mapper = mapper;
        }

        public async Task<BaseResultDto> SubscribeAsync(long? userId, PushSubscribeDto dto)
        {
            if (dto == null || string.IsNullOrWhiteSpace(dto.Endpoint) || dto.Keys == null)
                return new BaseResultDto(false, Resource.Notification.InvalidData);

            var sub = await _context.PushSubscriptions.AsTracking().FirstOrDefaultAsync(x => x.Endpoint == dto.Endpoint);

            if (sub == null)
            {
                sub = _mapper.Map<PushSubscription>(dto);

                sub.UserId = userId;
                sub.DeviceKey = dto.DeviceKey;
                sub.Provider = (long)PushProviderEnum.WebPush;
                sub.IsActive = true;
                sub.CreateDate = DateTime.UtcNow;
                sub.LastSeen = DateTime.UtcNow;

                _context.PushSubscriptions.Add(sub);
            }
            else
            {
                _mapper.Map(dto, sub);
                ApplyIdentity(sub, userId, dto.DeviceKey);
            }

            await DeactivateStaleSiblingsAsync(sub, PushProviderEnum.WebPush);
            await _context.SaveChangesAsync();
            return new BaseResultDto(true);
        }

        private async Task DeactivateStaleSiblingsAsync(PushSubscription current, PushProviderEnum provider)
        {
            if (!current.DeviceKey.HasValue || current.DeviceKey.Value == Guid.Empty)
                return;
            var currentId = current.Id;
            var stale = await _context.PushSubscriptions.AsTracking()
                .Where(x => x.IsActive && x.DeviceKey == current.DeviceKey && x.Provider == (long)provider
                    && x.Id != currentId)
                .ToListAsync();
            foreach (var item in stale)
                item.IsActive = false;
        }

        private static void ApplyIdentity(PushSubscription sub, long? userId, Guid deviceKey)
        {
            sub.IsActive = true;
            sub.LastSeen = DateTime.UtcNow;
            sub.DeviceKey = deviceKey;

            if (userId.HasValue)
                sub.UserId = userId.Value;
        }

        public async Task<BaseResultDto> SubscribeFcmAsync(long? userId, PushSubscribeFcmDto dto)
        {
            if (dto == null || string.IsNullOrWhiteSpace(dto.FcmToken))
                return new BaseResultDto(false, Resource.Notification.InvalidData);

            var platform = NormalizePlatform(dto.Platform);
            if (platform == null)
                return new BaseResultDto(false, Resource.Notification.InvalidData);

            var sub = await _context.PushSubscriptions.AsTracking().FirstOrDefaultAsync(x => x.FcmToken == dto.FcmToken);

            if (sub == null)
            {
                sub = _mapper.Map<PushSubscription>(dto);

                sub.UserId = userId;
                sub.DeviceKey = dto.DeviceKey;
                sub.Platform = platform;
                sub.Provider = (long)PushProviderEnum.Fcm;
                sub.IsActive = true;
                sub.CreateDate = DateTime.UtcNow;
                sub.LastSeen = DateTime.UtcNow;

                _context.PushSubscriptions.Add(sub);
            }
            else
            {
                _mapper.Map(dto, sub);
                sub.Platform = platform;
                sub.Provider = (long)PushProviderEnum.Fcm;
                ApplyIdentity(sub, userId, dto.DeviceKey);
            }

            sub.AndroidVersionCode = dto.UserAgent == PushNotificationSrv.FcmSender.CustomerApp && dto.VersionCode > 0
                ? dto.VersionCode : null;
            await DeactivateStaleSiblingsAsync(sub, PushProviderEnum.Fcm);
            await _context.SaveChangesAsync();
            return new BaseResultDto(true);
        }

        private static string NormalizePlatform(string platform)
        {
            if (string.IsNullOrWhiteSpace(platform))
                return null;

            var value = platform.Trim().ToLowerInvariant();
            return value == "android" || value == "ios" ? value : null;
        }

        public async Task<BaseResultDto> UnsubscribeFcmAsync(long userId, Guid deviceKey)
        {
            if (userId <= 0)
                return new BaseResultDto(false, Resource.Notification.InvalidUser);

            if (deviceKey == Guid.Empty)
                return new BaseResultDto(false, Resource.Notification.InvalidDeviceKey);

            var subs = await _context.PushSubscriptions.AsTracking()
                .Where(x => x.DeviceKey == deviceKey &&
                            x.UserId == userId &&
                            x.Provider == (long)PushProviderEnum.Fcm)
                .ToListAsync();

            if (subs.Count == 0)
                return new BaseResultDto(true);

            foreach (var s in subs)
            {
                s.IsActive = false;
                s.UserId = null;
                s.LastSeen = DateTime.UtcNow;
            }

            await _context.SaveChangesAsync();
            return new BaseResultDto(true);
        }

        public async Task<BaseResultDto> AttachAsync(long userId, Guid deviceKey)
        {
            if (userId <= 0)
                return new BaseResultDto(false, Resource.Notification.InvalidUser);

            if (deviceKey == Guid.Empty)
                return new BaseResultDto(false, Resource.Notification.InvalidDeviceKey);

            var subs = await _context.PushSubscriptions.AsTracking().Where(x => x.UserId == null && x.DeviceKey == deviceKey).ToListAsync();

            if (subs.Count == 0)
                return new BaseResultDto(true);

            foreach (var s in subs)
            {
                s.UserId = userId;
                s.DeviceKey = null;
                s.IsActive = true;
                s.LastSeen = DateTime.UtcNow;
            }
            _context.PushSubscriptions.UpdateRange(subs);
            await _context.SaveChangesAsync();
            return new BaseResultDto(true);
        }
    }

}
