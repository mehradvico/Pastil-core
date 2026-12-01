using Application.Services.Filing.PictureSrv.Dto;
using Application.Common.Helpers;
using System.Collections.Generic;

namespace Application.Services.CoachSrvs.CoachCatalogSrv.Dto
{
    public static class CoachPetSizes
    {
        public const string ExtraSmall = VenuePetSizes.ExtraSmall;
        public const string Small = VenuePetSizes.Small;
        public const string Medium = VenuePetSizes.Medium;
        public const string Large = VenuePetSizes.Large;
        public const string ExtraLarge = VenuePetSizes.ExtraLarge;
        public const string Giant = VenuePetSizes.Giant;
        public static readonly string[] All = VenuePetSizes.All;
    }

    public class CoachServiceInputDto
    {
        public long Id { get; set; }
        public long CoachId { get; set; }
        /// <summary>خدمت از کاتالوگ سایت (Assistance)؛ بعد از ساخت قابل تغییر نیست.</summary>
        public long AssistanceId { get; set; }
        public int DurationMinutes { get; set; }
        public string Description { get; set; }
    }

    public class CoachServiceApproveDto
    {
        public long Id { get; set; }
        public bool Approve { get; set; }
        public string ApprovalValue { get; set; }
        /// <summary>درصد کمیسیون سایت از این خدمت (۰ تا ۱۰۰)؛ خالی = بدون تغییر.</summary>
        public decimal? CommissionPercent { get; set; }
    }

    /// <summary>
    /// قیمت و پیش‌پرداخت یک بسته برای یک نحوه‌ی ارائه (Mode: ۳۷ آنلاین، ۳۸ پانسیون آموزشی (در مرکز)، ۳۹ در محل مشتری).
    /// Mode=۳۸: Price = هزینه‌ی دوره، PrePaymentPrice = پیش‌پرداخت دوره، StayDays = تعداد روز پانسیون، DailyPrice = پانسیون روزانه.
    /// کل = هزینه‌ی دوره + روزانه × روز؛ آنلاین = فقط پیش‌پرداخت (حداکثر کل)؛ باقی در مرکز.
    /// </summary>
    public class CoachPackageTypeDto
    {
        public int Mode { get; set; }
        public double Price { get; set; }
        public double PrePaymentPrice { get; set; }
        /// <summary>فقط Mode=۳۸: تعداد روز پانسیون (۱ تا ۳۶۵؛ با پانسیون روزانه الزامی).</summary>
        public int? StayDays { get; set; }
        /// <summary>تعداد جلسات (Mode=۳۹؛ اختیاری).</summary>
        public int? SessionCount { get; set; }
        /// <summary>فقط Mode=۳۸: هزینه‌ی پانسیون روزانه (اختیاری).</summary>
        public double? DailyPrice { get; set; }
    }

    public class CoachPackageTypeVDto : CoachPackageTypeDto
    {
        /// <summary>Server-managed row modification time for cache revalidation.</summary>
        public System.DateTime UpdateDate { get; set; }

        public long Id { get; set; }
        public string ModeName { get; set; }
    }

    public class CoachServicePackageInputDto
    {
        public long Id { get; set; }
        public long CoachServiceId { get; set; }
        public string Name { get; set; }
        public double Price { get; set; }
        public double PrePaymentPrice { get; set; }
        public long? PictureId { get; set; }
        public string Discription { get; set; }
        /// <summary>سایزها به شکل CSV با کدهای XS، S، M، L، XL و G (Giant). مقدار خالی یعنی همهٔ سایزها.</summary>
        public string PetSize { get; set; }
        /// <summary>لیست غیرخالی بر PetSize مقدم است. انتخاب هر شش اندازه یعنی همهٔ سایزها.</summary>
        public List<string> PetSizes { get; set; }
        /// <summary>قیمت به‌ازای نحوه‌ی ارائه. اگر خالی باشد بسته همه‌ی حالت‌ها را با Price/PrePaymentPrice ارائه می‌دهد؛ اگر پر باشد فقط حالت‌های لیست‌شده (Price/PrePaymentPrice بسته = ارزان‌ترین حالت).</summary>
        public List<CoachPackageTypeDto> Types { get; set; } = new List<CoachPackageTypeDto>();
    }

    public class CoachServicePackageVDto
    {
        /// <summary>Server-managed row modification time for cache revalidation.</summary>
        public System.DateTime UpdateDate { get; set; }

        public long Id { get; set; }
        public long CoachServiceId { get; set; }
        public string Name { get; set; }
        public double Price { get; set; }
        public double PrePaymentPrice { get; set; }
        public long? PictureId { get; set; }
        public PictureVDto Picture { get; set; }
        public bool Active { get; set; }
        public string ActivationValue { get; set; }
        public string Discription { get; set; }
        public string PetSize { get; set; }
        /// <summary>سایزهای بسته به‌صورت لیست. لیست خالی یعنی همهٔ سایزها. PetSize همین مقدار را در قالب CSV مانند «XS,M» دارد.</summary>
        public List<string> PetSizes { get; set; } = new List<string>();
        public List<CoachPackageTypeVDto> Types { get; set; } = new List<CoachPackageTypeVDto>();
    }

    public class CoachServiceVDto
    {
        /// <summary>Server-managed row modification time for cache revalidation.</summary>
        public System.DateTime UpdateDate { get; set; }

        public long Id { get; set; }
        public long CoachId { get; set; }
        public long AssistanceId { get; set; }
        public string AssistanceName { get; set; }
        public PictureVDto AssistancePicture { get; set; }
        public bool Active { get; set; }
        public bool Approved { get; set; }
        public string ActivationValue { get; set; }
        public decimal CommissionPercent { get; set; }
        /// <summary>درصد مؤثر کمیسیون پاستیل (درصد خود خدمت اگر &gt; ۰ وگرنه کمیسیون اصلی مرکز). حداقل پیش‌پرداخت هر پکیج = مبلغ کل × این درصد ÷ ۱۰۰.</summary>
        public decimal EffectiveCommissionPercent { get; set; }
        public int DurationMinutes { get; set; }
        public string Description { get; set; }
        public List<CoachServicePackageVDto> Packages { get; set; } = new List<CoachServicePackageVDto>();
        public List<long> UserIds { get; set; } = new List<long>();
    }
}
