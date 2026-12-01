using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Persistence.Interface;
using System;
using System.Threading.Tasks;

namespace Application.Services.ProviderSrvs.ProviderPanelAccessSrv
{
    public class ProviderPanelAccessVDto
    {
        /// <summary>true = کاربر می‌تواند وارد پنل/اپ نماینده شود (ارائه‌دهنده است، یا مرکزی دارد، یا عضو تیم فعال یک مرکز است).</summary>
        public bool CanEnter { get; set; }
        /// <summary>روی کاربر یک ارائه‌دهنده (Provider) ثبت شده است.</summary>
        public bool IsProvider { get; set; }
        /// <summary>مالک حداقل یک مرکز است (نمایندگی، کلینیک، مربی یا آرایشگاه؛ حتی اگر هنوز «در حال بررسی» باشد).</summary>
        public bool OwnsCenter { get; set; }
        /// <summary>عضو فعال و تأییدشده‌ی تیم حداقل یک مرکز است (دعوت‌نامه‌ی پذیرفته‌نشده حساب نمی‌شود). پرسنل فقط پنل اپراتور و endpointهای شخصی را دارد.</summary>
        public bool IsStaff { get; set; }
        /// <summary>
        /// کارمند فعال پنل حداقل یک ارائه‌دهنده است (ProviderUser). این به‌تنهایی CanEnter نمی‌دهد: کارمند باید با هدر X-Provider-Id و فقط در
        /// محدوده‌ی دسترسی نقشش وارد شود؛ لیست ارائه‌دهنده‌ها و دسترسی‌ها از GET api/EndUser/ProviderMembership می‌آید.
        /// </summary>
        public bool IsProviderUser { get; set; }
    }

    /// <summary>نوع ورود کاربر به ناحیه‌ی Provider بدون هدر جانشینی.</summary>
    public enum ProviderPanelEntry
    {
        None = 0,
        /// <summary>ارائه‌دهنده یا مالک یک مرکز: همه‌ی endpointها با هویت خودش (چک مالکیت هر endpoint داده را محدود می‌کند).</summary>
        Owner = 1,
        /// <summary>فقط پرسنل/اپراتور یک مرکز: فقط endpointهای شخصی و اپراتوری (ProviderEndpointPolicy.StaffAllowed).</summary>
        StaffOnly = 2,
    }

    public interface IProviderPanelAccessService
    {
        Task<ProviderPanelAccessVDto> GetAsync(long userId);
        /// <summary>برای فیلتر ناحیه‌ی Provider: فقط نتیجه‌ی مثبت ۶۰ ثانیه کش می‌شود تا کاربر تازه‌تأییدشده معطل نماند.</summary>
        Task<bool> CanEnterAsync(long userId);
        /// <summary>مثل CanEnterAsync ولی مالک را از پرسنلِ صرف جدا می‌کند؛ فقط نتیجه‌ی مثبت ۶۰ ثانیه کش می‌شود.</summary>
        Task<ProviderPanelEntry> EntryAsync(long userId);
    }

    /// <summary>
    /// ورود به ناحیه‌ی Provider (پنل/اپ نماینده) فقط برای کسی است که ارائه‌دهنده است یا مرکزی دارد یا عضو تیم یک مرکز است.
    /// مشتری معمولی بدون هیچ‌کدام از این‌ها به هیچ endpoint ناحیه‌ی Provider دسترسی ندارد.
    /// </summary>
    public class ProviderPanelAccessService : IProviderPanelAccessService
    {
        private static readonly TimeSpan PositiveCacheTtl = TimeSpan.FromSeconds(60);

        private readonly IDataBaseContext _context;
        private readonly IMemoryCache _cache;

        public ProviderPanelAccessService(IDataBaseContext context, IMemoryCache cache)
        {
            _context = context;
            _cache = cache;
        }

        public async Task<ProviderPanelAccessVDto> GetAsync(long userId)
        {
            var isProvider = await _context.Providers.AsNoTracking().AnyAsync(p => p.UserId == userId && !p.Deleted && p.Active && p.Approved);

            var ownsCenter =
                await _context.Clinics.AsNoTracking().AnyAsync(c => c.OwnerId == userId && !c.Deleted) ||
                await _context.Coaches.AsNoTracking().AnyAsync(c => c.OwnerId == userId && !c.Deleted) ||
                await _context.Groomers.AsNoTracking().AnyAsync(c => c.OwnerId == userId && !c.Deleted) ||
                await _context.Pansions.AsNoTracking().AnyAsync(c => !c.Deleted && c.Provider != null && !c.Provider.Deleted && c.Provider.UserId == userId) ||
                await _context.Schools.AsNoTracking().AnyAsync(c => !c.Deleted && c.Provider != null && !c.Provider.Deleted && c.Provider.UserId == userId) ||
                await _context.Stores.AsNoTracking().AnyAsync(c => !c.Deleted && c.Provider != null && !c.Provider.Deleted && c.Provider.UserId == userId);

            // عضویت در مرکزی که خودِ کاربر مالکش است (مثلاً ردیف ClinicUser مالک برای مشاوره‌ی آنلاین) «پرسنل بودن» نیست؛
            // وگرنه اپ برای مالک پیام «شما پرسنل یک مرکز هستید» نشان می‌دهد (Operator/Workplace هم مرکز مالک را IsOwner می‌دهد).
            var isStaff =
                await _context.ClinicUsers.AsNoTracking().AnyAsync(u => u.UserId == userId && !u.Deleted && u.Active && u.UserAccept == true && !u.Clinic.Deleted && u.Clinic.OwnerId != userId) ||
                await _context.CoachUsers.AsNoTracking().AnyAsync(u => u.UserId == userId && !u.Deleted && u.Active && u.UserAccept == true && !u.Coach.Deleted && u.Coach.OwnerId != userId) ||
                await _context.GroomerUsers.AsNoTracking().AnyAsync(u => u.UserId == userId && !u.Deleted && u.Active && u.UserAccept == true && !u.Groomer.Deleted && u.Groomer.OwnerId != userId);

            var isProviderUser = await _context.ProviderUsers.AsNoTracking().AnyAsync(u =>
                u.UserId == userId && !u.Deleted && u.Active && u.UserAccept == true && !u.ProviderUserRole.Deleted &&
                !u.Provider.Deleted && u.Provider.Active && u.Provider.Approved && u.Provider.UserId != userId);

            return new ProviderPanelAccessVDto
            {
                IsProvider = isProvider,
                OwnsCenter = ownsCenter,
                IsStaff = isStaff,
                IsProviderUser = isProviderUser,
                CanEnter = isProvider || ownsCenter || isStaff,
            };
        }

        public async Task<ProviderPanelEntry> EntryAsync(long userId)
        {
            var key = "provider-panel-entry:" + userId;
            if (_cache.TryGetValue(key, out ProviderPanelEntry cached) && cached != ProviderPanelEntry.None)
                return cached;

            var access = await GetAsync(userId);
            var entry = access.IsProvider || access.OwnsCenter ? ProviderPanelEntry.Owner
                : access.IsStaff ? ProviderPanelEntry.StaffOnly
                : ProviderPanelEntry.None;
            if (entry != ProviderPanelEntry.None)
                _cache.Set(key, entry, new MemoryCacheEntryOptions { AbsoluteExpirationRelativeToNow = PositiveCacheTtl, Size = 1 });
            return entry;
        }

        public async Task<bool> CanEnterAsync(long userId)
        {
            var key = "provider-panel-access:" + userId;
            if (_cache.TryGetValue(key, out bool cached) && cached)
                return true;

            var access = await GetAsync(userId);
            if (access.CanEnter)
                _cache.Set(key, true, new MemoryCacheEntryOptions { AbsoluteExpirationRelativeToNow = PositiveCacheTtl, Size = 1 }); // کش برنامه SizeLimit دارد
            return access.CanEnter;
        }
    }
}
