using Application.Services.ClinicSrvs.ClinicSrv.Dto;
using Application.Services.CoachSrvs.CoachSrv.Dto;
using Application.Services.GroomerSrvs.GroomerSrv.Dto;
using Application.Services.CategorySrv.Dto;
using Application.Services.ServiceCatalogSrvs.AssistanceSrv.Dto;
using Application.Services.PansionSrvs.PansionSrv.Dto;
using Application.Services.ProductSrvs.BrandSrv.Dto;
using Application.Services.ProductSrvs.FeatureSrv.Dto;
using Application.Services.ProductSrvs.ProductSrv.Dto;
using Application.Services.ProductSrvs.StoreSrv.Dto;
using Application.Services.SchoolSrvs.SchoolSrv.Dto;
using Application.Services.SchoolSrvs.SchoolCourseSrv.Dto;
using Application.Services.ConsultationSrvs.ConsultationPackageSrv.Dto;
using System.Collections.Generic;

namespace Application.Services.CommonSrv.SearchSrv.Dto
{
    public class SearchDto
    {
        public List<SearchProductDto> Products { get; set; }
        public List<SearchCategoryDto> Categories { get; set; }
        public List<SearchBrandDto> Brands { get; set; }
        public List<SearchFeatureItemDto> Feature { get; set; }
        public List<SearchAssistanceDto> Assistances { get; set; }
        public List<SearchStoreDto> Stores { get; set; }
        public List<SearchPansionDto> Pansions { get; set; }
        public List<SearchClinicDto> Clinics { get; set; }
        public List<SearchCoachDto> Coaches { get; set; }
        public List<SearchGroomerDto> Groomers { get; set; }

        public List<SearchSchoolDto> Schools { get; set; }
        public List<SearchSchoolCourseDto> SchoolCourses { get; set; }
        public List<SearchConsultationPackageDto> ConsultationPackages { get; set; }
        public List<SearchItemDto> Items { get; set; } = new();
        public List<string> Suggestions { get; set; } = new();
        public string Query { get; set; }
        public string NormalizedQuery { get; set; }
        // عبارتی که عملاً نتیجه داد وقتی با نوشته‌ی کاربر فرق دارد (غلط املایی/کیبورد اشتباه)؛ وگرنه null. برای «نتایج برای …»
        public string CorrectedQuery { get; set; }
        public int TotalCount { get; set; }
        public long TookMilliseconds { get; set; }
        // سقف زمان جستجو (۳ ثانیه) رسید و فقط بخش‌هایی که تمام شدند برگشتند؛ این نتیجه کش نمی‌شود
        public bool IsPartial { get; set; }
        // از کش ۵ دقیقه‌ای آمد (برای عیب‌یابی)
        public bool FromCache { get; set; }

        public SearchDto ShallowCopy() => (SearchDto)MemberwiseClone();
    }

}
