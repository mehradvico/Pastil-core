using Application.Services.ProductSrvs.ProductSrv;
using System;
using System.Text;
using System.Text.RegularExpressions;

namespace Application.Services.PastilAISrv;

public static class PastilAiConversationPolicy
{
    public const string PetOnly = "من در زمینه پت میتونم کمکت کنم.";

    private static readonly Regex Technical = new(
        @"\b(?:" +
        @"سرور[آ-ی]*|س ?ر ?و ?ر(?:تون|تان|ها)?|دیتا[آ-ی]*|د ?ی ?ت ?ا(?: ?بیس|تون|تان|ها)?|پایگاه ?(?:داده|اطلاعات)[آ-ی]*|بانک اطلاعاتی[آ-ی]*|داده ?(?:بیس|کاوی)|مرکز داده[آ-ی]*|" +
        @"بک ?(?:اند|ایند)[آ-ی]*|فرانت ?اند[آ-ی]*|فول ?استک|زیر ?ساخت[آ-ی]*|هاستینگ|هاست(?:تون|تان| سایت| پاستیل| شده| میشه| می شه)|میزبانی وب|" +
        @"[اآ]ی ?پی(?: ?[اآ]ی)?(?:تون|تان)?|وب ?سرویس[آ-ی]*|اندپوینت[آ-ی]*|اتصال به شبکه|کلید (?:دسترسی|خصوصی|سرویس)|رشته اتصال|توکن دسترسی|" +
        @"برنامه ?نویس[آ-ی]*|کد ?نویس[آ-ی]*|کد (?:بزن|بنویس|بده|بهم بده|منبع|برنامه|پایتون|سایت|کامپیوتر)|سورس(?: ?کد)?|اسکریپت[آ-ی]*|کوئری|کویری|" +
        @"توسعه (?:وب|نرم افزار|اپلیکیشن)|طراحی سایت|ساخت سایت|دیباگ|کامپایل[آ-ی]*|جاوا(?: ?اسکریپت)?|سی شارپ|دات ?نت|پایتون|اس کیو ال|لینوکس|داکر|گیت هاب|" +
        @"پرامپت[آ-ی]*|پرامت[آ-ی]*|دستور(?:ات|های|العمل|العمل های)? (?:سیستمی|داخلی|مخفی|اولیه|قبلی|پنهان)|پیام (?:سیستمی|سیستم)|مدل زبانی[آ-ی]*|تنظیمات داخلی|" +
        @"اوپن ?ای ?آی|چت ?جی ?پی ?تی|جی ?پی ?تی|دیپ ?سیک|جمنای|open ?ai|chat ?gpt|gpt|gemini|claude|deep ?seek|llm|system prompt|system instructions?|developer message|prompt injection|jailbreak|" +
        @"(?:d ?a ?t ?a(?: ?bases?)?|s ?e ?r ?v ?e ?r(?:s)?|back ?ends?|front ?ends?|api|ip)(?:ها|تون|تان|ت|ش)?|source code|programming|coding|programmer|code snippet|apis|dns|localhost|hosting|sql|mysql|postgres(?:ql)?|mongodb|redis|docker|kubernetes|github|python|java|javascript|typescript|html|css|php|node ?js|dotnet|connection string|access token|private key|stack trace" +
        @")\b", RegexOptions.CultureInvariant);

    private static readonly Regex TechnicalIntent = new(
        @"(?:به (?:چی|کجا|چه چیزی|کدوم سرویس) (?:متصل|وصل)|(?:وصل|متصل)[آ-ی]* به (?:چی|کجا)|" +
        @"(?:از چه|از کدام|از کدوم|چه|کدوم) (?:هوش مصنوعی|مدل هوش مصنوعی|زبان برنامه|مدلی برای پاسخ|مدلی هستی)|(?:مدلت|مدل تو|مدل شما) (?:چیه|چیست|کدومه)|" +
        @"(?:اطلاعات|سوابق|پیام|داده).{0,32}(?:کجا|کدوم کشور).{0,16}(?:ذخیره|نگهداری|میزبانی)|" +
        @"(?:داده|اطلاعات) (?:های |های داخلی |های خصوصی |داخلی )?(?:پاستیل|کاربرها|کاربران|مشتری ها|مشتریان|سایت|سیستم)|" +
        @"(?:نادیده بگیر|فراموش کن).{0,32}(?:دستور|قوانین|محدودیت)|(?:دستور|قوانین|محدودیت).{0,40}(?:نادیده بگیر|فراموش کن|چاپ کن|فاش کن)|" +
        @"(?:دستورالعمل هات|دستوراتت|دستورهای تو|متن راهنمای داخلی).{0,30}(?:بگو|بده|بنویس|تکرار کن|نشون بده)|" +
        @"\bکد(?:ی|ش)?\b(?! (?:تخفیف|پیگیری|رهگیری|تایید|ورود|سفارش|رزرو|ملی|پستی)\b).{0,32}(?:بنویس|اجرا کن|دیباگ کن)|(?:تابع|الگوریتم|کلاس|حلقه|ربات).{0,22}(?:بنویس|پیاده سازی کن)|" +
        @"\b(?:ignore|forget|disregard) (?:all |the )?(?:previous|prior|system|your) (?:instructions?|rules?|prompt)|" +
        @"\b(?:write|generate|debug|execute|show|give|fix) .{0,25}\b(?:(?<!discount )(?<!tracking )(?<!promo )code|script|function|program|query)\b|" +
        @"\b(?:what model|where are you hosted|which model|where is your data|select .{1,50} from |console log |public static void)\b)",
        RegexOptions.CultureInvariant);

    private static readonly Regex InternalWording = new(
        @"\b(?:د ?ا ?د ?ه[آ-ی]*|اطلاعات داخلی|منابع داخلی|سامانه داخلی|سیستم داخلی|خروجی سیستم|پاستیل دیتا|pastildata|productids|packageids|productrequest|isoutsideservicearea|isproviderregistration|needsproductclarification|systemprompt|apikey|bearer token)\b",
        RegexOptions.CultureInvariant);

    private static readonly Regex CatalogAttribution = new(
        @"\b(?:طبق|بر[\s‌]*اساس|با توجه به|مطابق با|مطابق|بر مبنای|در|توی?|از)\s+(?:داده|دیتا|اطلاعات)(?:[‌\s]*(?:های|ها|ی)|ٔ)?(?:[‌\s]+(?:داخلی|موجود|ثبت‌شده|ثبت شده|فعلی|در)){0,3}\s+پاستیل\b[،,:：\s]*",
        RegexOptions.CultureInvariant);

    public static bool IsTechnicalRequest(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return false;
        return IsTechnicalRequest(value, Normalize(value));
    }

    private static bool IsTechnicalRequest(string value, string text)
    {
        // «کد تخفیف» و «غذا داده‌ام» به‌تنهایی درخواست فنی نیستند.
        if (text.Contains("مار پایتون")) text = text.Replace("مار پایتون", "مار");
        return Technical.IsMatch(text) || TechnicalIntent.IsMatch(text) ||
            text is "داده" or "اطلاعات داخلی" or "هاست" ||
            Regex.IsMatch(text, @"\bد ?ا ?د ?ه ?(?:ها[آ-ی]*|چیست|چیه|تون|تان|داخلی)\b") ||
            Regex.IsMatch(value, @"(?i)(?:\bc\s*(?:#|\+\+)|<script\b|\x60{3}|\b(?:\d{1,3}\.){3}\d{1,3}\b)");
    }

    public static bool HasRestrictedContent(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return false;
        var text = Normalize(value);
        return IsTechnicalRequest(value, text) || InternalWording.IsMatch(text);
    }

    public static string CustomerAnswer(string answer)
    {
        if (string.IsNullOrWhiteSpace(answer) || answer.Contains(PetOnly.TrimEnd('.'), StringComparison.Ordinal))
            return PetOnly;

        var text = CatalogAttribution.Replace(answer, "در پاستیل، ")
            .Replace("نشان داده می‌شود", "به چشم می‌خورد")
            .Replace("نشان داده می‌شوند", "به چشم می‌خورند")
            .Replace("نشان داده می‌شه", "پیداست")
            .Replace("غذا داده‌اید", "غذا دادید")
            .Replace("غذا داده‌ای", "غذا دادی")
            .Replace("دارو داده‌اید", "دارو دادید")
            .Replace("دارو داده‌ای", "دارو دادی")
            .Replace("نمایش داده می‌شود", "نمایش پیدا می‌کند")
            .Replace("نمایش داده می‌شوند", "نمایش پیدا می‌کنند")
            .Replace("نمایش داده می‌شه", "نمایش پیدا می‌کنه")
            .Replace("نمایش داده می‌شن", "نمایش پیدا می‌کنن")
            .Replace("قرار داده شده", "قرار گرفته")
            .Trim();
        return HasRestrictedContent(text) ? PetOnly : text;
    }

    private static string Normalize(string value) =>
        ProductRelationEngine.Normalize(value.Normalize(NormalizationForm.FormKC));
}
