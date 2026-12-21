using Application.Services.ProductSrvs.ProductSrv;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Application.Services.PastilAISrv;

/// <summary>Eligibility for a food suggestion, independent of model output or popularity.</summary>
public sealed class PastilAiNutrition
{
    private static readonly string[] Numbers =
        { "صفر", "یک", "دو", "سه", "چهار", "پنج", "شش", "هفت", "هشت", "نه", "ده", "یازده", "دوازده" };
    private const string Clinical = @"\b(?:رژیم درمانی|درمانی|نسخه ای|رینال|رنال|کلیه|کلیوی|ادراری|یورینری|دیابت|دیابتی|گوارش حساس|هیپوآلرژن|ضد حساسیت|ریکاوری|renal|urinary|prescription|hypoallergenic|veterinary|diabetic|recovery|gastrointestinal|hepatic)\b";
    private const string SpecialCare = @"\b(?:حساسیت|حساسه|حساس است|آلرژی|الرژی|بیمار|بیماری|دارو|داروی|استفراغ|اسهال|خارش|نارسایی|کبدی|قلبی|سنگ مثانه|پانکراتیت|باردار|بارداری|شیرده|شیردهی|مسمومیت|بی اشتها|غذا نمیخوره|غذا نمی خوره|بالا میاره|اضافه وزن|کاهش وزن|چاقی|سوء تغذیه)\b";
    private const string Complementary = @"\b(?:غذا(?:ی)? (?:مکمل|کمکی|تکمیلی)|خوراک (?:مکمل|کمکی)|مکمل غذایی|جایگزین (?:غذای|وعده|جیره)|کنار (?:غذا|غذای|جیره)|تشویقی|غذای کامل نیست|کامل محسوب نمی|complementary|supplemental|intermittent|treats?|snack)\b";
    private const string CompleteMeal = @"\b(?:(?:غذای?|جیره|وعده|خوراک) (?:خشک |مرطوب |تر )?کامل|کامل و متعادل|complete (?:and balanced|(?:dry |wet )?(?:cat |dog |pet )?food|diet|feed))\b";
    private const string Sterile = @"\b(?:عقیم|عقیمشده|استریلایز|استریل|sterilised|sterilized|neutered)\b";

    public PetSpecies Species { get; }
    public LifeStage Stage { get; }
    public int? AgeMonths { get; }
    public string HoldReason { get; }
    private readonly bool sterile;
    private readonly bool wantsSterile;

    public PastilAiNutrition(PastilAiProductSearch search, string question, int? profileMonths = null,
        bool? isSterile = null, bool medicalHistory = false)
    {
        Species = search.Species;
        var text = ProductRelationEngine.Normalize(question);
        var age = ReadMonths(text);
        AgeMonths = age ?? profileMonths;
        var inferred = Species == PetSpecies.Cat ? AgeMonths switch
        {
            null => LifeStage.None,
            < 12 => LifeStage.Junior,
            >= 132 => LifeStage.Senior,
            _ => LifeStage.Adult
        } : LifeStage.None; // Canine maturity varies with size and breed.
        Stage = search.Stage == LifeStage.None ? inferred : search.Stage;
        wantsSterile = Regex.IsMatch(text, Sterile) && !text.Contains("عقیم نشده") && !text.Contains("عقیم نیست");
        sterile = wantsSterile || isSterile == true;

        if (search.SpeciesConflict || Species is not (PetSpecies.Cat or PetSpecies.Dog))
            HoldReason = "برای اینکه غذای گونهٔ اشتباه پیشنهاد نشه، بگو غذا دقیقاً برای کدوم حیوانه و چند سال یا چند ماهشه؟";
        else if (medicalHistory || HasHealthRisk(text))
            HoldReason = "با این سابقه یا علائم، انتخاب غذا یا تغییر رژیم باید با دامپزشک هماهنگ بشه. نمی‌تونم یک محصول مشخص رو برای درمان پیشنهاد کنم.";
        else if (Regex.IsMatch(text, @"\b(?:هفته|هفته ای|روزه|هفتگی|شیرخوار|شیرخوره)\b") && Stage == LifeStage.Junior)
            HoldReason = "برای حیوان خیلی کم‌سن، قبل از انتخاب غذا باید سن دقیق و وضعیت از شیر گرفتنش رو با دامپزشک بررسی کنی.";
        else if ((age.HasValue && profileMonths.HasValue && (age.Value > profileMonths.Value + 1 ||
                     profileMonths.Value - age.Value > (text.Contains("سال") ? 11 : 1)))
            || (inferred != LifeStage.None && Stage != inferred) || (isSterile == false && wantsSterile)
            || (isSterile == true && (text.Contains("عقیم نشده") || text.Contains("عقیم نیست"))))
            HoldReason = "مشخصات پت و درخواست غذا با هم سازگار نیستند. لطفاً سن و وضعیت عقیم‌سازی حیوانی رو که براش غذا می‌خوای تأیید کن.";
        else if (AgeMonths is < 2 || (AgeMonths is < 12 && (Stage is LifeStage.Adult or LifeStage.Senior)))
            HoldReason = "برای این سن بدون بررسی مرحلهٔ رشد و از شیر گرفتن، غذای مشخصی پیشنهاد نمی‌دم. لطفاً با دامپزشک هماهنگ کن.";
        else if (Stage == LifeStage.Junior && !AgeMonths.HasValue)
            HoldReason = "چند ماهشه و از شیر گرفته شده؟ برای انتخاب غذای دوران رشد باید این دو مورد رو بدونیم.";
        else if (Stage == LifeStage.None)
            HoldReason = Species == PetSpecies.Cat
                ? "برای انتخاب غذای گربه، سنش رو به ماه یا سال می‌گی؟ اگر حساسیت، بیماری یا رژیم خاصی داره، اون رو هم بگو."
                : "سگت توله، بالغ یا سالمنده؟ اندازهٔ نژاد و هر حساسیت یا رژیم خاصش رو هم بگو.";
    }

    public static bool HasHealthRisk(string text)
    {
        text = ProductRelationEngine.Normalize(text);
        text = Regex.Replace(text, @"\b(?:بیماری|حساسیت|آلرژی|دارو)(?: خاصی)? ندار(?:ه|د)\b", "");
        return Regex.IsMatch(text, Clinical) || Regex.IsMatch(text, SpecialCare);
    }

    public static bool RecentHealthRisk(IEnumerable<string> previous, PetSpecies species)
    {
        foreach (var message in previous.Reverse())
        {
            var pet = new PastilAiProductSearch(message).Species;
            if (pet != PetSpecies.None && species != PetSpecies.None && pet != species) break;
            if (HasHealthRisk(message)) return true;
        }
        return false;
    }

    public bool Accepts(ProductCandidate product, string description, string suitableFor,
        IEnumerable<string> ageBands, string usage)
    {
        if (HoldReason != null) return false;
        var actual = ProductRelationEngine.Profile(product);
        if (actual.Species != Species || PastilAiProductSearch.HasConflictingSpecies(product, Species))
            return false;
        var label = ProductRelationEngine.Normalize($"{product.Name} {product.SecondName} {product.LeafName} {suitableFor}");
        if (PastilAiProductSearch.HasConflictingSpecies(new ProductCandidate { Name = suitableFor }, Species)
            || Regex.IsMatch(label, Clinical) || Regex.IsMatch(label, @"\b(?:mother|babycat|مادر|شیرده|استارتر|starter|بیمار)\b"))
            return false;

        var sterileFood = Regex.IsMatch(label, Sterile);
        if ((sterileFood && !sterile) || (!sterileFood && wantsSterile)) return false;
        var stages = new[] { product.Name, product.SecondName, product.LeafName, suitableFor }
            .Select(ProductRelationEngine.StageOf).Where(s => s != LifeStage.None).Distinct().ToList();
        if (stages.Any(s => s != Stage) ||
            (Stage != LifeStage.Adult && Regex.IsMatch(label, @"\b(?:بالغ|ادالت|adult)\b")) ||
            (Stage != LifeStage.Junior && Regex.IsMatch(label, @"\b(?:کیتن|توله|نابالغ|kitten|puppy|junior)\b")) ||
            (Stage != LifeStage.Senior && Regex.IsMatch(label, @"\b(?:سنیور|سالمند|senior)\b")) ||
            (stages.Count == 0 && !Regex.IsMatch(label, @"\b(?:(?:همه|تمام) سنین|all life stages)\b")))
            return false;
        if (ageBands.Any(b => !MatchesAge(b))) return false;

        var evidence = ProductRelationEngine.Normalize($"{label} {description} {usage}");
        if (PastilAiProductSearch.HasConflictingSpecies(new ProductCandidate { Name = evidence }, Species)
            || Regex.IsMatch(evidence, @"\b(?:رژیم درمانی|غذای درمانی|تحت نظر دامپزشک|کامل نیست|not (?:a )?complete)\b"))
            return false;
        if (actual.Kind == "treat") return true;
        return PastilAiProductSearch.IsMeal(actual.Kind) && Regex.IsMatch(evidence, CompleteMeal)
            && !Regex.IsMatch(evidence, Complementary);
    }

    private static string WithDigits(string text) =>
        Regex.Replace(text.Replace("یکسال", "یک سال"), @"\b[آ-ی]+\b", m =>
        {
            int index = Array.IndexOf(Numbers, m.Value);
            return index < 0 ? m.Value : index.ToString();
        });

    private static int? ReadMonths(string text)
    {
        var match = Regex.Match(WithDigits(text), @"\b([0-9]{1,3})\s*(ماه|سال)(?:ش|شه|ه|هست|هشه|ست)?\b");
        if (!match.Success) return null;
        int count = int.Parse(match.Groups[1].Value);
        return match.Groups[2].Value == "سال" ? count * 12 : count;
    }

    private bool MatchesAge(string band)
    {
        var text = WithDigits(ProductRelationEngine.Normalize(band));
        if (text is "همه سنین" or "تمام سنین") return true;
        var range = Regex.Match(text, @"^(?:([0-9]{1,3}) تا |(بالای|تا|زیر) )([0-9]{1,3}) (ماه|سال)$");
        if (!range.Success) return false;
        int unit = range.Groups[4].Value == "سال" ? 12 : 1;
        int limit = int.Parse(range.Groups[3].Value) * unit;
        if (range.Groups[1].Success)
            return AgeMonths.HasValue && AgeMonths >= int.Parse(range.Groups[1].Value) * unit && AgeMonths <= limit;
        if (!AgeMonths.HasValue)
            return range.Groups[2].Value == "بالای" && limit <= 12 && (Stage is LifeStage.Adult or LifeStage.Senior);
        return range.Groups[2].Value switch
        {
            "بالای" => AgeMonths >= limit,
            "زیر" => AgeMonths < limit,
            _ => AgeMonths <= limit
        };
    }
}
