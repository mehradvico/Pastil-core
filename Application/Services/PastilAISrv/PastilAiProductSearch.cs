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
        public PetSpecies Species => requested.Species;
        public LifeStage Stage => requested.Stage;
        public bool IsFood => IsMeal(requested.Kind);
        public bool IsTreat => requested.Kind == "treat";
        public bool SpeciesConflict { get; }
        public bool IsHealthProduct => requested.Kind is "medicine" or "supplement" or "flea" or "milk";

        public static bool IsMeal(string kind) => kind is "food" or "dry_food" or "wet_food";
        public string TitleTerm => requested.Kind switch
        {
            "dry_food" => "غذای خشک",
            "food" => "غذا",
            _ => Term
        };

        public PastilAiProductSearch(string question, string selectedSpecies = null)
        {
            var text = ProductRelationEngine.Normalize(question);
            text = Regex.Replace(text, @"\b(سگ|گربه|خرگوش|همستر|پرنده)(?:م|ت|ش|مون|تون|شون|ها)\b", "$1");
            text = Regex.Replace(text, @"\bگرب(?:م|ت|ش|مون|تون|شون)\b", "گربه");
            text = text.Replace("بچهگربه", "بچه گربه");
            text = Regex.Replace(text, @"\b(?:غذاش|غذاشو|غذایی|غذاییش|غذاهای|غذاها|food)\b", "غذا");
            text = Regex.Replace(text, @"\bdry غذا\b", "غذا خشک");
            text = Regex.Replace(text, @"\bwet غذا\b", "غذا مرطوب");
            text = Regex.Replace(text, @"\b(می|کمک|مصرف|پیشنهاد|استفاده|اذیت) کنه\b", "$1 کند");
            text = Regex.Replace(text, @"\b(?:خوراک|غذای)\b", "غذا");
            text = Regex.Replace(text, @"\b(خشک|مرطوب)ی\b", "$1");
            queryWords = text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(t => !ShoppingWords.Contains(t)).ToArray();
            requested = ProductRelationEngine.Profile(new ProductCandidate { Name = text, ParentName = selectedSpecies });
            var selected = ProductRelationEngine.Profile(new ProductCandidate { Name = selectedSpecies }).Species;
            SpeciesConflict = selected != PetSpecies.None && requested.Species != PetSpecies.None && selected != requested.Species;
            Term = ProductRelationEngine.IdentifyKind(text).Term
                ?? text.Split(' ').FirstOrDefault(t => t is "بند" or "خشک" or "پوچ" or "شانه");
        }

        public static string ResolveQuestion(string message, IEnumerable<string> previousUserMessages)
        {
            if (!IsProductDetail(message) && !IsShoppingFollowUp(message))
            {
                var current = new PastilAiProductSearch(message);
                if (!current.IsFood && !current.IsTreat) return message;
                // Preserve a recent explicit pet description, never the previous product or brand.
                foreach (var prior in previousUserMessages.TakeLast(3).Reverse())
                {
                    var profile = new PastilAiProductSearch(prior);
                    if (profile.Species == PetSpecies.None) continue;
                    if (profile.Term != null || (current.Species != PetSpecies.None && current.Species != profile.Species))
                        break;
                    if (IsProductDetail(prior) || Regex.IsMatch(ProductRelationEngine.Normalize(prior), @"^(?:من )?(?:گربه|سگ|گربم|سگم|گربه ام|بچه گربه|توله سگ)\b.{0,30}\b(?:دارم|ماهه|ماهشه|ساله|سالشه|بالغ)\b"))
                        return prior + "\n" + message;
                    break;
                }
                return message;
            }
            var turns = new List<string> { message };
            foreach (var previous in previousUserMessages.Reverse())
            {
                turns.Add(previous);
                if (IsProductDetail(previous) || IsShoppingFollowUp(previous)) continue;
                if (new PastilAiProductSearch(previous).Term == null) return message;
                turns.Reverse();
                return string.Join("\n", turns);
            }
            return message;
        }

        public static bool AsksAboutDelivery(string value)
        {
            var text = ProductRelationEngine.Normalize(value);
            if (Regex.IsMatch(text, @"\b(?:پیگیری|مرجوع|نرسیده|تاخیر|شماره سفارش|کد رهگیری|لغو|پشتیبانی|ارسال (?:کد|تصویر|عکس|فایل|پیام|رزومه|مدارک))\b"))
                return false;
            if (Regex.IsMatch(text, @"\b(?:پت رسان|پترسان|ارسال (?:سگ|گربه|حیوان|پت))\b") &&
                !Regex.IsMatch(text, @"\b(?:تیپاکس|خرید|غذا|غذای|محصول|کالا)\b"))
                return false;
            return Regex.IsMatch(text, @"\b(?:تیپاکس|ارسال|میفرستین|میفرستید|می فرستین|می فرستید|میفرستیدش|ارسالش|کجا بخرم|کجا تهیه|کجا سفارش|چطور سفارش|چجوری سفارش|به دستم|خرید اینترنتی|خرید آنلاین)\b")
                || (Regex.IsMatch(text, @"\b(?:پت شاپ|پتشاپ|پاستیل)\b") && Regex.IsMatch(text, @"\b(?:خرید|بخرم|بخریم|تهیه|سفارش بدم)\b"));
        }

        private static bool IsShoppingFollowUp(string value) =>
            AsksAboutDelivery(value) && new PastilAiProductSearch(value).Term == null &&
            !Regex.IsMatch(ProductRelationEngine.Normalize(value), @"\b(?:کلینیک|مربی|پانسیون|پت رسان|دامپزشک)\b");

        public static bool RequestsForm(string message) =>
            Regex.IsMatch(ProductRelationEngine.Normalize(message),
                @"^فرم (?:درخواست (?:این )?محصول )?(?:رو |را )?(?:بده|بفرست|باز کن)$");

        private static bool IsProductDetail(string value)
        {
            var text = ProductRelationEngine.Normalize(value);
            return text is "بالغ" or "توله" or "سالمند" or "بچه گربه" or "کیتن" or "نژاد کوچک" or "نژاد متوسط" or "نژاد بزرگ" ||
                (text.Length < 100 && Regex.IsMatch(text, @"^(?:سنش|وزنش|عقیم شده|عقیم نشده|سالمه|حساسیت داره|بیماری نداره|(?:گربه ام|گربم|گربه م|گربه|سگم|سگ) (?:بالغ|سالم|\d)|(?:\d+|یک|دو|سه|چهار|پنج|شش|هفت|هشت|نه|ده)\s*(?:ماه|سال))") &&
                    new PastilAiProductSearch(value).Term == null) ||
                Regex.IsMatch(text, @"^(?:(?:وزنش|حدود|تقریبا|سگم|گربم) )*\d+(?: \d+)?\s*(?:کیلو(?:گرم)?|گرم|ماهه?|ساله?|kg)(?:ی|ه| هست| است| داره| وزنشه)?$") ||
                Regex.IsMatch(text, @"^(?:نژادش|برند مدنظرم) [\p{L} ]{1,40}$") ||
                RequestsForm(value);
        }

        public static bool MentionsPreparedForm(string answer) =>
            answer?.Contains("فرم") == true && Regex.IsMatch(ProductRelationEngine.Normalize(answer),
                @"فرم درخواست (?:این )?محصول.{0,100}?آماده (?:کردم|کرده ?ام|شده|است)");

        public bool CoversQueryWords(ProductCandidate product)
        {
            if (Term == null || queryWords.Length == 0 || queryWords.Any(w => w.Any(char.IsDigit))) return false;
            var text = ProductRelationEngine.Normalize($"{product.Name} {product.SecondName} {product.LeafName} {product.ParentName}");
            var words = Regex.Replace(text, @"\b(?:خوراک|غذای)\b", "غذا").Split(' ').ToHashSet();
            return queryWords.All(words.Contains);
        }

        public int MatchScore(ProductCandidate product, bool allowMissingCatalogDetails = false, bool checkLabelStageLater = false)
        {
            var actual = ProductRelationEngine.Profile(product);
            if (SpeciesConflict) return -1;
            if (IsMeal(actual.Kind) || actual.Kind == "treat")
            {
                // A bilingual name or a conflicting category can name both dog and cat.
                // A bitmask containing the requested pet is not sufficient evidence for food.
                if ((Species is PetSpecies.Cat or PetSpecies.Dog) &&
                    (actual.Species != Species && !(allowMissingCatalogDetails && actual.Species == PetSpecies.None)
                     || HasConflictingSpecies(product, Species)))
                    return -1;
            }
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
                if (stage != LifeStage.None || (!allowMissingCatalogDetails && !checkLabelStageLater && food &&
                    !(label.Contains("تمام سنین") || label.Contains("همه سنین") || label.Contains("all life stages"))))
                    return -1;
            }
            return actual.Tokens.Count(requested.Tokens.Contains);
        }

        internal static bool HasConflictingSpecies(ProductCandidate product, PetSpecies species)
        {
            var labels = ProductRelationEngine.Normalize($"{product.Name} {product.SecondName} {product.LeafName} {product.ParentName}");
            return species switch
            {
                PetSpecies.Cat => Regex.IsMatch(labels, @"\b(?:سگ|سگها|سگان|پاپی|puppy|puppies|dog|dogs|canine)\b"),
                PetSpecies.Dog => Regex.IsMatch(labels, @"\b(?:گربه|گربهها|کیتن|kitten|kittens|cat|cats|feline)\b"),
                _ => false
            };
        }
    }
}
