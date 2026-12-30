using Application.Services.PastilAISrv.Dto;
using Application.Services.PastilAISrv.Provider;
using Application.Services.ProductSrvs.ProductSrv;
using Entities.Entities.PastilAIField;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Application.Services.PastilAISrv;

public partial class PastilAiChatService
{
    private sealed record ProductHealthContext(bool Sensitive, bool PersonalUse, bool Dose, bool MentionsAge, string Concern);

    private static ProductHealthContext ProductHealth(string question, string previous)
    {
        var current = ProductRelationEngine.Normalize(question);
        var dose = Regex.IsMatch(current, @"\b(?:دوز(?:ش|اژ)?|مقدار (?:مصرف )?دارو|dosage|dose)\b");
        var use = Regex.IsMatch(current,
            @"مناسب|قابل استفاده|قابل مصرف|ضرر|خطر|بی ضرر|مشکلی|اشکال|مجاز|بدم|بدهم|بخوره|بخورد|می خوره|میخوره|میتون|می تون|خوبه|سازگار|مصرف کن|استفاده کن|تداخل|براش|چطور|چقدر");
        // Only carry health details into a follow-up about use of the same product.
        var context = use && !Regex.IsMatch(current, @"\b(?:نداره|ندارد|نداشته|نداشت|سالمه|سالم است)\b")
            ? current + " " + ProductRelationEngine.Normalize(previous) : current;
        context = Regex.Replace(context, @"\b(?:مشکل معده|مشکل گوارشی|حساسیت|آلرژی|بیماری|دارو)(?: خاصی)? ن(?:دار(?:ه|د|م)|داشت(?:ه)?)\b", "");
        var concern = Regex.Match(context,
            @"\b(?:مشکل(?:ات)? (?:معده|گوارشی|کلیوی|کبدی|قلبی|ادراری)|معده حساس|گوارش حساس|حساسیت غذایی|حساسیت|آلرژی|دیابت|پانکراتیت|نارسایی کلیه|استفراغ|اسهال|بارداری|شیردهی)\b");
        var sensitive = dose || concern.Success || PastilAiNutrition.HasHealthRisk(context) ||
            ContainsMedicalCareIntent(context.Replace("به درد", "")) ||
            ContainsAny(context, new[] { "دارو", "باردار", "مسموم", "درمان", "بیماری", "تداخل", "مشکل گوارش", "مشکل معده" });
        var age = Regex.IsMatch(current, @"\bسن(?:ش)?\b|(?:\d|یک|دو|سه|چهار|پنج|شش|هفت|هشت|نه|ده) *(?:سال|ماه|هفته)");
        var history = concern.Success && Regex.IsMatch(context, @"\b(?:سابقه|داشته|داشت|قبلا|پیشتر)\b");
        return new ProductHealthContext(sensitive, sensitive && use, dose, age,
            history ? "سابقهٔ " + concern.Value : concern.Value);
    }

    private static void ApplyProductHealthAnswer(PastilAiMessage assistant, ProductQuestionContext product,
        PastilAiProviderResponse response, string answer)
    {
        assistant.Scope = PastilAiScope.PetMedical;
        var health = product.Health;
        if (health.Dose)
        {
            assistant.Content = "دوز این محصول را باید دامپزشک بر اساس وضعیت پت تعیین کند.";
            return;
        }

        // A cited label can establish a product fact, never individual clearance or a treatment plan.
        var fact = ProductAnswerIssue(product, response, answer) == null &&
            response.Evidence.All(e => product.Sources[(int)e.SourceId - 1].PublicQuestion == null) &&
            IsProductLabelFact(answer);
        var references = fact ? ProductReferences(product, response) : new List<PastilAiProductSourceDto>();
        var title = ProductRelationEngine.Normalize(product.Identity.Name + " " + product.Identity.SecondName);
        var treat = Regex.IsMatch(title, @"\b(?:تشویقی|treats?)\b");
        var item = treat ? "این تشویقی" : "این محصول";
        var condition = string.IsNullOrEmpty(health.Concern) ? "وضعیت سلامتی پت" : health.Concern;
        var caution = $"با توجه به {condition}، پیش از مصرف {item} نظر دامپزشک را بپرسید.";
        if (treat && ProductRelationEngine.SpeciesOf(title) == PetSpecies.Dog)
        {
            // This guide covers choosing treats with a health condition, not this particular brand.
            references.Add(new PastilAiProductSourceDto
            {
                Name = "راهنمای WSAVA",
                Url = "https://wsava.org/wp-content/uploads/2024/06/Feeding-treats-to-your-dog-v2.pdf#page=2"
            });
            caution = $"با توجه به {condition}، پیش از دادن این تشویقی به سگتان، ترکیباتش را با دامپزشک بررسی کنید.";
        }
        var context = fact ? answer.Trim().TrimEnd('.') + ". " :
            health.MentionsAge ? $"سن به‌تنهایی برای تأیید مصرف {item} کافی نیست. " : "";
        assistant.Content = context + caution;
        if (references.Count != 0)
            assistant.MetadataJson = JsonSerializer.Serialize(new PastilAiRecommendationMetadata { ProductSources = references });
    }

    private static bool IsProductLabelFact(string answer)
    {
        var text = ProductRelationEngine.Normalize(answer);
        return answer.Length <= 160 && !Regex.IsMatch(answer, @"[؟?!؛;]|[.]\s") &&
            Regex.IsMatch(text, @"ترکیب|حاوی|ماده|مواد|چربی|پروتئین|کالری|فاقد|سال|ماه|بالغ|گروه سنی|وزن بسته|سازنده") &&
            !Regex.IsMatch(text, @"\b(?:بله|خیر|آره|نه|حتما|هر|روزانه|بار|دوز|درمان|ایمن|مجاز|مناسب|بی خطر|ضرر|تجویز|پیشنهاد|توصیه|بدهید|بده|بدید|بخورد|بخوره|کنید|کنین|مصرف|شما|سگتان|گربه تان|دامپزشک|خطر|تداخل|عوارض|پرهیز|استفاده|دارو|بهبود|مقدار|بیماری|لازم|کافی|سالم)\b");
    }
}
