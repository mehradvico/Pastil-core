using Application.Services.Filing.PictureSrv.Dto;
using Application.Common.Helpers;
using System.Collections.Generic;

namespace Application.Services.GroomerSrvs.GroomerCatalogSrv.Dto
{
    public static class GroomerPetSizes
    {
        public const string ExtraSmall = VenuePetSizes.ExtraSmall;
        public const string Small = VenuePetSizes.Small;
        public const string Medium = VenuePetSizes.Medium;
        public const string Large = VenuePetSizes.Large;
        public const string ExtraLarge = VenuePetSizes.ExtraLarge;
        public const string Giant = VenuePetSizes.Giant;
        public static readonly string[] All = VenuePetSizes.All;
    }

    public class GroomerServiceInputDto
    {
        public long Id { get; set; }
        public long GroomerId { get; set; }
        /// <summary>خدمت از کاتالوگ سایت (Assistance)؛ بعد از ساخت قابل تغییر نیست.</summary>
        public long AssistanceId { get; set; }
        public int DurationMinutes { get; set; }
        public string Description { get; set; }
    }

    public class GroomerServiceApproveDto
    {
        public long Id { get; set; }
        public bool Approve { get; set; }
        public string ApprovalValue { get; set; }
        /// <summary>درصد کمیسیون سایت از این خدمت (۰ تا ۱۰۰)؛ خالی = بدون تغییر.</summary>
        public decimal? CommissionPercent { get; set; }
    }

    public class GroomerServicePackageInputDto
    {
        public long Id { get; set; }
        public long GroomerServiceId { get; set; }
        public string Name { get; set; }
        public double Price { get; set; }
        public double PrePaymentPrice { get; set; }
        public long? PictureId { get; set; }
        public string Discription { get; set; }
        /// <summary>سایزها به شکل CSV با کدهای XS، S، M، L، XL و G (Giant). مقدار خالی یعنی همهٔ سایزها.</summary>
        public string PetSize { get; set; }
        /// <summary>لیست غیرخالی بر PetSize مقدم است. انتخاب هر شش اندازه یعنی همهٔ سایزها.</summary>
        public List<string> PetSizes { get; set; }
    }

    public class GroomerServicePackageVDto
    {
        /// <summary>Server-managed row modification time for cache revalidation.</summary>
        public System.DateTime UpdateDate { get; set; }

        public long Id { get; set; }
        public long GroomerServiceId { get; set; }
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
    }

    public class GroomerServiceVDto
    {
        /// <summary>Server-managed row modification time for cache revalidation.</summary>
        public System.DateTime UpdateDate { get; set; }

        public long Id { get; set; }
        public long GroomerId { get; set; }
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
        public List<GroomerServicePackageVDto> Packages { get; set; } = new List<GroomerServicePackageVDto>();
        public List<long> UserIds { get; set; } = new List<long>();
    }
}
