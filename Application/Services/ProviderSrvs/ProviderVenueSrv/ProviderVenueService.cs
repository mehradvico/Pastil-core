using Application.Common.Dto.Result;
using Application.Services.ProviderSrvs.ProviderVenueSrv.Dto;
using Application.Services.ProviderSrvs.ProviderVenueSrv.Iface;
using Application.Services.ProviderSrvs.ProviderSubscriptionSyncSrv.Iface;
using Microsoft.EntityFrameworkCore;
using Entities.Entities.ProviderField;
using Persistence.Interface;
using System.Linq;
using System.Threading.Tasks;

namespace Application.Services.ProviderSrvs.ProviderVenueSrv
{
    public class ProviderVenueService : IProviderVenueService
    {
        private readonly IDataBaseContext _context;
        private readonly IProviderSubscriptionSyncService _sync;

        public ProviderVenueService(IDataBaseContext _context, IProviderSubscriptionSyncService sync)
        {
            this._context = _context;
            this._sync = sync;
        }

        /// <summary>
        /// هر مرکز فقط یک کارکرد دارد و ارائه‌دهنده برای هر کارکرد باید نقش تأییدشده‌ی همان کارکرد را داشته باشد
        /// (Groomer/Clinic/Coach/Store در ProviderRoleLabels). مرکز بدون نقش مربوط وصل نمی‌شود.
        /// </summary>
        private Task<bool> HasRoleAsync(long providerId, string roleLabel) =>
            _context.ProviderRoleAssignments.AsNoTracking().AnyAsync(a =>
                a.ProviderId == providerId && a.Approved && !a.Deleted
                && a.ProviderRole.Label == roleLabel && a.ProviderRole.Active && !a.ProviderRole.Deleted);

        public async Task<BaseResultDto<ProviderVenuesVDto>> GetVenuesAsync(long providerId)
        {
            if (!await _context.Providers.AnyAsync(x => x.Id == providerId && !x.Deleted))
                return new BaseResultDto<ProviderVenuesVDto>(false, Resource.Notification.ProviderNotFound, null);

            var result = new ProviderVenuesVDto
            {
                Groomers = await _context.Groomers.AsNoTracking()
                    .Where(x => x.ProviderId == providerId && !x.Deleted)
                    .Select(x => new ProviderVenueVDto { Id = x.Id, Name = x.Name, Active = x.Active, Approved = x.Approved })
                    .ToListAsync(),

                Clinics = await _context.Clinics.AsNoTracking()
                    .Where(x => x.ProviderId == providerId && !x.Deleted)
                    .Select(x => new ProviderVenueVDto { Id = x.Id, Name = x.Name, Active = x.Active, Approved = x.Approved })
                    .ToListAsync(),
                Coaches = await _context.Coaches.AsNoTracking()
                    .Where(x => x.ProviderId == providerId && !x.Deleted)
                    .Select(x => new ProviderVenueVDto { Id = x.Id, Name = x.Name, Active = x.Active, Approved = x.Approved })
                    .ToListAsync(),
                Schools = await _context.Schools.AsNoTracking()
                    .Where(x => x.ProviderId == providerId && !x.Deleted)
                    .Select(x => new ProviderVenueVDto { Id = x.Id, Name = x.Name, Active = x.Active, Approved = x.Approve })
                    .ToListAsync(),
                Pansions = await _context.Pansions.AsNoTracking()
                    .Where(x => x.ProviderId == providerId && !x.Deleted)
                    .Select(x => new ProviderVenueVDto { Id = x.Id, Name = x.Name, Active = x.Active, Approved = x.Approve })
                    .ToListAsync(),
                Stores = await _context.Stores.AsNoTracking()
                    .Where(x => x.ProviderId == providerId && !x.Deleted)
                    .Select(x => new ProviderVenueVDto { Id = x.Id, Name = x.Name, Active = x.Active, Approved = x.Approved })
                    .ToListAsync(),
            };
            result.Venues = result.Clinics.Select(x => { x.Kind = "clinic"; return x; })
                .Concat(result.Coaches.Select(x => { x.Kind = "coach"; return x; }))
                .Concat(result.Groomers.Select(x => { x.Kind = "groomer"; return x; }))
                .Concat(result.Schools.Select(x => { x.Kind = "school"; return x; }))
                .Concat(result.Pansions.Select(x => { x.Kind = "pansion"; return x; }))
                .Concat(result.Stores.Select(x => { x.Kind = "store"; return x; })).ToList();
            return new BaseResultDto<ProviderVenuesVDto>(true, result);
        }

        /// <summary>فقط ProviderId عوض می‌شود؛ OwnerId قدیمی دست‌نخورده می‌ماند تا ردیابی‌های مبتنی بر آن نشکند.</summary>



        /// <summary>آرایشگاه (Groomer) را به ارائه‌دهنده وصل می‌کند؛ مالک آرایشگاه = کاربر ارائه‌دهنده و سطح اشتراک همگام می‌شود.</summary>
        public async Task<BaseResultDto> AssignGroomerAsync(ProviderVenueAssignDto dto)
        {
            var provider = await _context.Providers.AsNoTracking().FirstOrDefaultAsync(x => x.Id == dto.ProviderId && !x.Deleted);
            if (provider == null)
                return new BaseResultDto(false, Resource.Notification.ProviderNotFound);
            var item = await _context.Groomers.AsTracking().FirstOrDefaultAsync(x => x.Id == dto.Id && !x.Deleted);
            if (item == null)
                return new BaseResultDto(false, Resource.Notification.NothingFound);
            if (!await HasRoleAsync(provider.Id, ProviderRoleLabels.Groomer))
                return new BaseResultDto(false, Resource.Notification.ProviderRoleRequired);
            item.ProviderId = provider.Id;
            item.OwnerId = provider.UserId;
            await _context.SaveChangesAsync();
            await _sync.SyncProviderAsync(provider.Id);
            return new BaseResultDto(true);
        }

        /// <summary>کلینیک (Clinic) را به ارائه‌دهنده وصل می‌کند؛ مالک کلینیک = کاربر ارائه‌دهنده و سطح اشتراک همگام می‌شود.</summary>
        public async Task<BaseResultDto> AssignClinicAsync(ProviderVenueAssignDto dto)
        {
            var provider = await _context.Providers.AsNoTracking().FirstOrDefaultAsync(x => x.Id == dto.ProviderId && !x.Deleted);
            if (provider == null)
                return new BaseResultDto(false, Resource.Notification.ProviderNotFound);
            var item = await _context.Clinics.AsTracking().FirstOrDefaultAsync(x => x.Id == dto.Id && !x.Deleted);
            if (item == null)
                return new BaseResultDto(false, Resource.Notification.NothingFound);
            if (!await HasRoleAsync(provider.Id, ProviderRoleLabels.Clinic))
                return new BaseResultDto(false, Resource.Notification.ProviderRoleRequired);
            item.ProviderId = provider.Id;
            item.OwnerId = provider.UserId;
            await _context.SaveChangesAsync();
            await _sync.SyncProviderAsync(provider.Id);
            return new BaseResultDto(true);
        }
        /// <summary>مربی (Coach) را به ارائه‌دهنده وصل می‌کند؛ مالک مربی = کاربر ارائه‌دهنده و سطح اشتراک همگام می‌شود.</summary>
        public async Task<BaseResultDto> AssignCoachAsync(ProviderVenueAssignDto dto)
        {
            var provider = await _context.Providers.AsNoTracking().FirstOrDefaultAsync(x => x.Id == dto.ProviderId && !x.Deleted);
            if (provider == null)
                return new BaseResultDto(false, Resource.Notification.ProviderNotFound);
            var item = await _context.Coaches.AsTracking().FirstOrDefaultAsync(x => x.Id == dto.Id && !x.Deleted);
            if (item == null)
                return new BaseResultDto(false, Resource.Notification.NothingFound);
            if (!await HasRoleAsync(provider.Id, ProviderRoleLabels.Coach))
                return new BaseResultDto(false, Resource.Notification.ProviderRoleRequired);
            item.ProviderId = provider.Id;
            item.OwnerId = provider.UserId;
            await _context.SaveChangesAsync();
            await _sync.SyncProviderAsync(provider.Id);
            return new BaseResultDto(true);
        }
        /// <summary>اتصال مدرسه به ارائه‌دهنده مستقل.</summary>
        public async Task<BaseResultDto> AssignSchoolAsync(ProviderVenueAssignDto dto)
        {
            if (!await _context.Providers.AnyAsync(x => x.Id == dto.ProviderId && !x.Deleted))
                return new BaseResultDto(false, Resource.Notification.ProviderNotFound);
            var item = await _context.Schools.AsTracking().FirstOrDefaultAsync(x => x.Id == dto.Id && !x.Deleted);
            if (item == null)
                return new BaseResultDto(false, Resource.Notification.NothingFound);
            if (!await HasRoleAsync(dto.ProviderId, ProviderRoleLabels.School))
                return new BaseResultDto(false, Resource.Notification.ProviderRoleRequired);
            item.ProviderId = dto.ProviderId;
            // نمایندگی‌ای که مال همین ارائه‌دهنده نیست جدا می‌شود تا مالکیت و تسویه دوگانه نشود
            await _context.SaveChangesAsync();
            return new BaseResultDto(true);
        }

        /// <summary>
        /// پانسیون را به ارائه‌دهنده وصل می‌کند (مالک پانسیون = کاربر ارائه‌دهنده؛ تسویه از استخر «پانسیون»). نیازمند نقش تأییدشده‌ی Pansion.
        /// نمایندگی‌ای که مال همین ارائه‌دهنده نیست جدا می‌شود تا مالکیت و تسویه دوگانه نشود.
        /// </summary>
        public async Task<BaseResultDto> AssignPansionAsync(ProviderVenueAssignDto dto)
        {
            if (!await _context.Providers.AnyAsync(x => x.Id == dto.ProviderId && !x.Deleted))
                return new BaseResultDto(false, Resource.Notification.ProviderNotFound);
            var item = await _context.Pansions.AsTracking().FirstOrDefaultAsync(x => x.Id == dto.Id && !x.Deleted);
            if (item == null)
                return new BaseResultDto(false, Resource.Notification.NothingFound);
            if (!await HasRoleAsync(dto.ProviderId, ProviderRoleLabels.Pansion))
                return new BaseResultDto(false, Resource.Notification.ProviderRoleRequired);
            item.ProviderId = dto.ProviderId;
            await _context.SaveChangesAsync();
            return new BaseResultDto(true);
        }

        public async Task<BaseResultDto> AssignStoreAsync(ProviderVenueAssignDto dto)
        {
            if (!await _context.Providers.AnyAsync(x => x.Id == dto.ProviderId && !x.Deleted))
                return new BaseResultDto(false, Resource.Notification.ProviderNotFound);
            var item = await _context.Stores.AsTracking().FirstOrDefaultAsync(x => x.Id == dto.Id && !x.Deleted);
            if (item == null)
                return new BaseResultDto(false, Resource.Notification.NothingFound);
            if (!await HasRoleAsync(dto.ProviderId, ProviderRoleLabels.Store))
                return new BaseResultDto(false, Resource.Notification.ProviderRoleRequired);
            item.ProviderId = dto.ProviderId;
            await _context.SaveChangesAsync();
            return new BaseResultDto(true);
        }
    }
}
