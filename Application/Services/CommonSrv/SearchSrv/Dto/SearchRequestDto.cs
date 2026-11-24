using System.Collections.Generic;

using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace Application.Services.CommonSrv.SearchSrv.Dto
{
    public class SearchRequestDto
    {
        // هر بخش (محصول، مرکز، ...) حداکثر ۱۰ نتیجه
        public const int MaxPerTypeCount = 10;
        public const int MaxQueryLength = 100;
        public const int MaxTotalCount = 50;

        public long ProductNotId { get; set; }
        public int ProductCount { get; set; } = 5;
        public int BrandCount { get; set; } = 5;
        public int CategoryCount { get; set; } = 5;
        public int FeatureCount { get; set; } = 5;
        public int AssistanceCount { get; set; } = 5;
        public int StoreCount { get; set; } = 5;
        public int PansionCount { get; set; } = 5;
        public int ClinicCount { get; set; } = 5;
        public int CoachCount { get; set; } = 5;
        public int GroomerCount { get; set; } = 5;

        public int SchoolCount { get; set; } = 5;
        public int SchoolCourseCount { get; set; } = 5;
        public int ConsultationPackageCount { get; set; } = 5;
        public int TotalCount { get; set; } = 20;

        // جستجوی فازی (بیگرام‌ها) سنگین است: فقط وقتی اجرا می‌شود که جستجوی عادی هیچ نتیجه‌ای نداشت و این پرچم true باشد
        public bool EnableFuzzy { get; set; } = true;

        /// <summary>
        /// مبدأ جستجو برای آمار؛ فقط مقدار «Shop» (جستجوی فروشگاه) شناخته می‌شود و بقیه «App» ثبت می‌شوند.
        /// </summary>
        [StringLength(20)]
        public string Channel { get; set; }

        [Required]
        [StringLength(100, MinimumLength = 2)]
        public string Q { get; set; }

        [JsonIgnore]
        public string[] SearchTerms { get; set; } = [];

        /// <summary>برای هر کلمه‌ی عبارت، خودش و معادل‌هایش؛ امتیازدهی با آن می‌سنجد هر نتیجه چند کلمه از عبارت را پوشش می‌دهد.</summary>
        [JsonIgnore]
        public List<string[]> WordGroups { get; set; } = [];

        public void ClampCounts()
        {
            ProductCount = Clamp(ProductCount);
            BrandCount = Clamp(BrandCount);
            CategoryCount = Clamp(CategoryCount);
            FeatureCount = Clamp(FeatureCount);
            AssistanceCount = Clamp(AssistanceCount);
            StoreCount = Clamp(StoreCount);
            PansionCount = Clamp(PansionCount);
            ClinicCount = Clamp(ClinicCount);
            CoachCount = Clamp(CoachCount);
            GroomerCount = Clamp(GroomerCount);

            SchoolCount = Clamp(SchoolCount);
            SchoolCourseCount = Clamp(SchoolCourseCount);
            ConsultationPackageCount = Clamp(ConsultationPackageCount);
            TotalCount = System.Math.Clamp(TotalCount, 1, MaxTotalCount);
        }

        private static int Clamp(int value) => System.Math.Clamp(value, 0, MaxPerTypeCount);
    }


}
