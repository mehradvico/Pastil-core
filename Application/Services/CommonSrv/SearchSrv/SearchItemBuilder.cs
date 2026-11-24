using Application.Common.Enumerable;
using Application.Common.Helpers;
using Application.Services.CommonSrv.SearchSrv.Dto;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Application.Services.CommonSrv.SearchSrv
{
    internal static class SearchItemsBuilder
    {
        public static List<SearchItemDto> Build(SearchDto result, SearchRequestDto request)
        {
            var q = request.Q;

            var items = new List<SearchItemDto>(128);

            if (result.Products != null)
            {
                // عبارت چندکلمه‌ای: فقط محصولاتی می‌مانند که بیشترین تعداد کلمه‌ی عبارت را دارند. اگر محصولی همه‌ی کلمه‌ها را
                // دارد، محصولی که فقط یکی را دارد («ادالت» برای «ماکسی ادالت») نشان داده نمی‌شود.
                var coverage = result.Products.ToDictionary(p => p.Id, p => Coverage(request, p.Name, p.SecondName, p.BrandName, p.CategoryName));
                var best = coverage.Count > 0 ? coverage.Values.Max() : 0;
                items.AddRange(result.Products.Where(p => coverage[p.Id] >= best - 0.0001).Select(p => new SearchItemDto
                {
                    Type = SearchItemType.Product,
                    Id = p.Id,
                    Title = p.Name,
                    SubTitle = $"{p.StoreName} · {p.Price:N0} تومان",
                    Picture = p.Picture,
                    Score = Score(request, p.Name, p.SecondName, p.BrandName, p.CategoryName, p.StoreName) + 5,
                    Url = $"/product/{p.Id}",
                    MatchedBy = MatchField(q, ("name", p.Name), ("brand", p.BrandName), ("category", p.CategoryName), ("store", p.StoreName))
                }));
            }

            if (result.Brands != null)
            {
                items.AddRange(result.Brands.Select(b => new SearchItemDto
                {
                    Type = SearchItemType.Brand,
                    Id = b.Id,
                    Title = b.Name,
                    SubTitle = Resource.Notification.SearchResultTypeBrand,
                    Picture = b.Icon,
                    Score = Score(request, b.Name, b.SecondName),
                    Url = $"/brand/{b.Id}",
                    MatchedBy = MatchField(q, ("name", b.Name), ("secondName", b.SecondName))
                }));
            }

            if (result.Categories != null)
            {
                items.AddRange(result.Categories.Select(c => new SearchItemDto
                {
                    Type = SearchItemType.Category,
                    Id = c.Id,
                    Title = c.Name,
                    SubTitle = Resource.Notification.SearchResultTypeCategory,
                    Picture = c.Icon,
                    Score = Score(request, c.Name, c.Label),
                    Url = $"/category/{c.Id}",
                    MatchedBy = MatchField(q, ("name", c.Name), ("label", c.Label))
                }));
            }

            if (result.Feature != null)
            {
                items.AddRange(result.Feature.Select(f => new SearchItemDto
                {
                    Type = SearchItemType.FeatureItem,
                    Id = f.Id,
                    Title = f.Name,
                    SubTitle = Resource.Notification.SearchResultTypeFeature,
                    Picture = null,
                    Score = Score(request, f.Name, f.FeatureName),
                    Url = $"/feature/{f.Id}",
                    MatchedBy = MatchField(q, ("name", f.Name), ("feature", f.FeatureName))
                }));
            }


            if (result.Clinics != null)
                items.AddRange(result.Clinics.Select(venue => new SearchItemDto {
                    Type = SearchItemType.Clinic, Id = venue.Id, Title = venue.Name,
                    SubTitle = "کلینیک", Picture = venue.Picture,
                    Score = Score(request, venue.Name, venue.Summary, venue.AddressValue) + Math.Min(10, venue.RateAvg),
                    Url = $"/clinic/center-{venue.Id}",
                    MatchedBy = MatchField(q, ("name", venue.Name), ("summary", venue.Summary), ("address", venue.AddressValue))
                }));

            if (result.Coaches != null)
                items.AddRange(result.Coaches.Select(venue => new SearchItemDto {
                    Type = SearchItemType.Coach, Id = venue.Id, Title = venue.Name,
                    SubTitle = "مربی", Picture = venue.Picture,
                    Score = Score(request, venue.Name, venue.Summary, venue.AddressValue) + Math.Min(10, venue.RateAvg),
                    Url = $"/coach/center-{venue.Id}",
                    MatchedBy = MatchField(q, ("name", venue.Name), ("summary", venue.Summary), ("address", venue.AddressValue))
                }));

            if (result.Groomers != null)
                items.AddRange(result.Groomers.Select(venue => new SearchItemDto {
                    Type = SearchItemType.Groomer, Id = venue.Id, Title = venue.Name,
                    SubTitle = "آرایشگاه", Picture = venue.Picture,
                    Score = Score(request, venue.Name, venue.Summary, venue.AddressValue) + Math.Min(10, venue.RateAvg),
                    Url = $"/groomer/groomer-{venue.Id}",
                    MatchedBy = MatchField(q, ("name", venue.Name), ("summary", venue.Summary), ("address", venue.AddressValue))
                }));

            if (result.Assistances != null)
            {
                items.AddRange(result.Assistances.Select(a => new SearchItemDto
                {
                    Type = SearchItemType.Assistance,
                    Id = a.Id,
                    Title = a.Name,
                    SubTitle = Resource.Notification.SearchResultTypeAssistance,
                    Picture = a.Picture,
                    Score = Score(request, a.Name),
                    Url = $"/assistance/{a.Id}",
                    MatchedBy = MatchField(q, ("name", a.Name))
                }));
            }

            if (result.Stores != null)
            {
                items.AddRange(result.Stores.Select(s => new SearchItemDto
                {
                    Type = SearchItemType.Store,
                    Id = s.Id,
                    Title = s.Name,
                    SubTitle = Resource.Notification.SearchResultTypeStore,
                    Picture = s.Icon ?? s.Picture,
                    Score = Score(request, s.Name) + Math.Min(10, s.RateAvg),
                    Url = $"/store/{s.Id}",
                    MatchedBy = MatchField(q, ("name", s.Name))
                }));
            }

            if (result.Pansions != null)
            {
                items.AddRange(result.Pansions.Select(p => new SearchItemDto
                {
                    Type = SearchItemType.Pansion,
                    Id = p.Id,
                    Title = p.Name,
                    SubTitle = p.IsDaycare == true ? Resource.Notification.SearchResultTypeDaycare : Resource.Notification.SearchResultTypePansion,
                    Picture = p.Picture,
                    Score = Score(request, p.Name) + Math.Min(10, p.RateAvg),
                    Url = $"/pansion/{p.Id}",
                    MatchedBy = MatchField(q, ("name", p.Name))
                }));
            }


            if (result.Schools != null)
            {
                items.AddRange(result.Schools.Select(sc => new SearchItemDto
                {
                    Type = SearchItemType.School,
                    Id = sc.Id,
                    Title = sc.Name,
                    SubTitle = Resource.Notification.SearchResultTypeSchool,
                    Picture = sc.Picture,
                    Score = Score(request, sc.Name) + Math.Min(10, sc.RateAvg),
                    Url = $"/school/{sc.Id}",
                    MatchedBy = MatchField(q, ("name", sc.Name))
                }));
            }

            if (result.SchoolCourses != null)
            {
                items.AddRange(result.SchoolCourses.Select(course => new SearchItemDto
                {
                    Type = SearchItemType.SchoolCourse,
                    Id = course.Id,
                    Title = course.Name,
                    SubTitle = $"{Resource.Notification.SearchResultTypeSchoolCourse} · {course.SchoolName}",
                    Picture = course.Picture,
                    Score = Score(request, course.Name, course.SchoolName, course.Description) + 3,
                    Url = $"/school-course/{course.Id}",
                    MatchedBy = MatchField(q, ("name", course.Name), ("school", course.SchoolName), ("description", course.Description))
                }));
            }

            if (result.ConsultationPackages != null)
            {
                items.AddRange(result.ConsultationPackages.Select(package => new SearchItemDto
                {
                    Type = SearchItemType.ConsultationPackage,
                    Id = package.Id,
                    Title = package.Name,
                    SubTitle = $"{Resource.Notification.SearchResultTypeConsultationPackage} · {package.ProviderName}",
                    Picture = package.Picture,
                    Score = Score(request, package.Name, package.ProviderName, package.Description) + 3,
                    Url = $"/consultations/buy?{(package.ClinicId.HasValue ? $"clinicId={package.ClinicId}" : package.CoachId.HasValue ? $"coachId={package.CoachId}" : $"providerId={package.ProviderId}")}&packageId={package.Id}",
                    MatchedBy = MatchField(q, ("name", package.Name), ("provider", package.ProviderName), ("description", package.Description))
                }));
            }

            return items
                .Where(item => item.Score >= 20)
                .OrderByDescending(x => x.Score)
                .ThenBy(x => (int)x.Type)
                .ToList();
        }

        private static string MatchField(string query, params (string Name, string Value)[] fields)
        {
            var normalizedQuery = SearchNormalizeHelper.Normalize(query);
            return fields
                .Where(field => !string.IsNullOrWhiteSpace(field.Value) && SearchNormalizeHelper.Normalize(field.Value).Contains(normalizedQuery))
                .Select(field => field.Name)
                .FirstOrDefault() ?? "fuzzy";
        }

        private static double Score(SearchRequestDto request, string title, params string[] secondaryTexts)
        {
            var terms = SearchNormalizeHelper.ScoringTerms(request.Q, request.SearchTerms);

            var best = terms.Max(term =>
            {
                var score = SearchScoreHelper.Score(title, term, secondaryTexts);
                return term.Equals(request.Q, StringComparison.OrdinalIgnoreCase) ? score : score * 0.9;
            });

            // نتیجه‌ای که فقط بخشی از کلمه‌های عبارت را دارد پایین‌تر می‌آید (قبلاً یک کلمه‌ی مشترک هم‌امتیازِ تطبیق کامل بود)
            var texts = new string[(secondaryTexts?.Length ?? 0) + 1];
            texts[0] = title;
            secondaryTexts?.CopyTo(texts, 1);
            return best * (0.5 + 0.5 * Coverage(request, texts));
        }

        /// <summary>چه کسری از کلمه‌های عبارت (خودشان یا معادلشان) در این متن‌ها هست؛ برای عبارت تک‌کلمه‌ای همیشه ۱.</summary>
        internal static double Coverage(SearchRequestDto request, params string[] texts)
        {
            var groups = request.WordGroups;
            if (groups == null || groups.Count < 2) return 1;
            var text = SearchNormalizeHelper.Normalize(string.Join(" ", texts.Where(value => !string.IsNullOrWhiteSpace(value))));
            return (double)groups.Count(group => group.Any(text.Contains)) / groups.Count;
        }
    }
}
