using Application.Services.ProductSrvs.ProductSrv;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Application.Services.PastilAISrv
{
    public sealed class PastilAiProductSearch
    {
        private readonly ProductProfile requested;
        private readonly string[] queryWords;
        private static readonly HashSet<string> ShoppingWords = new()
        {
            "بهترین", "یک", "یه", "چه", "چی", "چیست", "چیه", "خوبه", "برای", "مناسب", "مخصوص", "رو", "را",
            "بخرم", "بخریم", "خرید", "میخوام", "می", "خوام", "میخواهم", "خواهم", "معرفی", "پیشنهاد", "کن", "بده", "دارید"
        };
        public string Term { get; }
        public string TitleTerm => requested.Kind switch
        {
            "dry_food" => "غذای خشک",
            "food" => "غذا",
            _ => Term
        };

        public PastilAiProductSearch(string question, string selectedSpecies = null)
        {
            var text = ProductRelationEngine.Normalize(question);
            // محاورهٔ کاربر و نام رسمی حیوان در کاتالوگ به یک گونه اشاره می‌کنند.
            text = Regex.Replace(text, @"\b(سگ|گربه|خرگوش|همستر|پرنده)(?:م|ت|ش|مون|تون|شون|ها)\b", "$1");
            text = Regex.Replace(text, @"\bگرب(?:م|ت|ش)\b", "گربه");
            text = Regex.Replace(text, @"\b(?:خوراک|غذای)\b", "غذا");
            text = Regex.Replace(text, @"\b(خشک|مرطوب)ی\b", "$1");
            queryWords = text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(t => !ShoppingWords.Contains(t)).ToArray();
            requested = ProductRelationEngine.Profile(new ProductCandidate { Name = text, ParentName = selectedSpecies });
            Term = ProductRelationEngine.IdentifyKind(text).Term
                ?? text.Split(' ').FirstOrDefault(t => t is "بند" or "خشک" or "پوچ" or "شانه");
        }

        // تاریخچه از قدیم به جدید است. فقط پاسخ‌های مشخصاتیِ متوالی را به موضوع خرید وصل کن.
        public static string ResolveQuestion(string message, IEnumerable<string> previousUserMessages)
        {
            if (!IsProductDetail(message)) return message;
            var turns = new List<string> { message };
            foreach (var previous in previousUserMessages.Reverse())
            {
                turns.Add(previous);
                if (IsProductDetail(previous)) continue;
                if (new PastilAiProductSearch(previous).Term == null) return message;
                turns.Reverse();
                return string.Join("\n", turns);
            }
            return message;
        }

        public static bool RequestsForm(string message) =>
            Regex.IsMatch(ProductRelationEngine.Normalize(message),
                @"^فرم (?:درخواست (?:این )?محصول )?(?:رو |را )?(?:بده|بفرست|باز کن)$");

        private static bool IsProductDetail(string value)
        {
            var text = ProductRelationEngine.Normalize(value);
            return text is "بالغ" or "توله" or "سالمند" or "نژاد کوچک" or "نژاد متوسط" or "نژاد بزرگ" ||
                Regex.IsMatch(text, @"^(?:(?:وزنش|حدود|تقریبا|سگم|گربم) )*\d+(?: \d+)?\s*(?:کیلو(?:گرم)?|گرم|ماهه?|ساله?|kg)(?:ی|ه| هست| است| داره| وزنشه)?$") ||
                Regex.IsMatch(text, @"^(?:نژادش|برند مدنظرم) [\p{L} ]{1,40}$") ||
                RequestsForm(value);
        }

        // پیام‌های قدیمی ممکن است وعدهٔ فرم داشته باشند ولی پیش‌نویس همراهشان ذخیره نشده باشد.
        public static bool MentionsPreparedForm(string answer) =>
            answer?.Contains("فرم") == true && Regex.IsMatch(ProductRelationEngine.Normalize(answer),
                @"فرم درخواست (?:این )?محصول.{0,100}?آماده (?:کردم|کرده ?ام|شده|است)");

        // اگر مدل شناسه نداد، فقط وقتی تک‌تک مشخصات خود سؤال در دادهٔ محصول هستند کارت بده.
        public bool CoversQueryWords(ProductCandidate product)
        {
            if (Term == null || queryWords.Length == 0 || queryWords.Any(w => w.Any(char.IsDigit))) return false;
            var text = ProductRelationEngine.Normalize($"{product.Name} {product.SecondName} {product.LeafName} {product.ParentName}");
            var words = Regex.Replace(text, @"\b(?:خوراک|غذای)\b", "غذا").Split(' ').ToHashSet();
            return queryWords.All(words.Contains);
        }

        public int MatchScore(ProductCandidate product, bool allowMissingCatalogDetails = false)
        {
            var actual = ProductRelationEngine.Profile(product);
            if (requested.Species != PetSpecies.None && (actual.Species & requested.Species) != requested.Species &&
                !(allowMissingCatalogDetails && actual.Species == PetSpecies.None))
                return -1;

            var kind = actual.Kind;
            if (kind == "food")
                kind = ProductRelationEngine.KindOfText(product.LeafName) switch
                {
                    "dry_food" => "dry_food",
                    "wet_food" => "wet_food",
                    _ => kind
                };
            var compatibleFood = (requested.Kind == "food" || allowMissingCatalogDetails) &&
                ProductRelationEngine.KindsCompatible(requested.Kind, kind);
            if (requested.Kind != null && requested.Kind != kind && !compatibleFood && !(allowMissingCatalogDetails && kind == null))
                return -1;
            var stage = actual.Stage == LifeStage.None ? ProductRelationEngine.StageOf(product.LeafName) : actual.Stage;
            if (requested.Stage != LifeStage.None && requested.Stage != stage)
            {
                var label = ProductRelationEngine.Normalize($"{product.Name} {product.SecondName} {product.LeafName}");
                var food = kind is "dry_food" or "wet_food" or "food" or "milk" or "treat";
                if (stage != LifeStage.None || (!allowMissingCatalogDetails && food &&
                    !(label.Contains("تمام سنین") || label.Contains("همه سنین") || label.Contains("all life stages"))))
                    return -1;
            }
            return actual.Tokens.Count(requested.Tokens.Contains);
        }
    }
}
