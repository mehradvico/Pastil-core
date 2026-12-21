using Application.Services.PastilAISrv.Provider;
using Application.Services.ProductSrvs.ProductSrv;
using Entities.Entities.PastilAIField;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Application.Services.PastilAISrv;

public partial class PastilAiChatService
{
    private const string MissingFoodEvidence =
        "فعلاً در پاستیل غذایی پیدا نکردم که مطمئن باشم برای پتت مناسبه. اگر عکس واضح نام محصول، ترکیبات و قسمت «مناسب برای» روی بسته رو بفرستی، می‌تونیم دقیق‌تر بررسی کنیم.";
    private const string LocalNotice =
        "خدمات حضوری و در محل و جابه‌جایی حیوان با پت‌رسان فعلاً فقط در شهر تهران ارائه می‌شن.";

    private static string ComposeAnswer(PastilAiContext context, PastilAiProviderResponse response,
        PastilAiRecommendationMetadata recommendations)
    {
        if (response.IsEmergency || response.Scope == PastilAiScope.OutOfScope || recommendations.SupportTicket)
            return response.Answer;

        var answer = response.Answer;
        var sections = new List<string>();
        var delivery = context.DeliveryQuestion;
        var shippingAnswer = context.ProductQuestion.Contains("کرج")
            ? "بله، به کرج هم ارسال داریم. " + DeliveryNotice
            : DeliveryNotice;
        var coach = context.VenueKinds.Any(k => k is VenueCoach or OnlineCoachKind or HomeCoachKind or InPersonCoachKind);
        var food = context.Nutrition;
        var foodPurchase = food != null && (context.FoodPurchase || delivery || response.ProductIds.Count > 0);
        var medical = response.Scope == PastilAiScope.PetMedical || PastilAiNutrition.HasHealthRisk(context.ProductQuestion);
        var wrongCoverage = Regex.IsMatch(NormalizePersian(answer),
            @"(?:همه|تمام|کلیه).{0,28}خدمات.{0,65}فقط.{0,18}تهران|(?:خرید|ارسال|فروش|مربی آنلاین).{0,52}فقط.{0,18}تهران|(?:ارسال|خرید).{0,45}(?:امکان پذیر نیست|نداریم|ممکن نیست)|فقط در استان تهران");
        var localUnavailable = response.IsOutsideServiceArea && context.VenueKinds.Any(k => k != OnlineCoachKind && k != VenuePetShop);

        // Do not repeat an obsolete provincial restriction from earlier turns.
        if ((wrongCoverage || (response.IsOutsideServiceArea && !localUnavailable)) &&
            (delivery || coach || context.OfferProductRequest || foodPurchase || localUnavailable))
        {
            if (response.Scope != PastilAiScope.PetMedical) answer = string.Empty;
            delivery |= context.OfferProductRequest || foodPurchase;
        }
        if (delivery && !answer.Contains("تیپاکس", StringComparison.Ordinal))
            sections.Add(shippingAnswer);
        if (coach && (wrongCoverage || response.IsOutsideServiceArea || context.OnlineCoach && !answer.Contains("آنلاین")))
            sections.Add(CoachNotice);
        if (localUnavailable && string.IsNullOrWhiteSpace(answer) && !coach)
            sections.Add(LocalNotice);

        // For a straightforward purchase the server renders the exact validated names.
        // Preserve medical guidance and unrelated answers in multi-part conversations.
        if (foodPurchase && !context.HasAdditionalQuestion && context.VenueKinds.Count == 0 && !medical &&
            (!response.NeedsProductClarification || food.HoldReason != null))
        {
            answer = string.Empty;
            if (delivery && !sections.Contains(shippingAnswer)) sections.Add(shippingAnswer);
        }
        if (!string.IsNullOrWhiteSpace(answer)) sections.Add(answer);
        if (food == null) return sections.Count > 0 ? string.Join("\n\n", sections) : response.Answer;

        if (food.HoldReason != null && (sections.Count == 0 || string.IsNullOrWhiteSpace(answer)))
            sections.Add(food.HoldReason);
        else if (recommendations.Products.Count > 0)
        {
            var pet = food.Species == PetSpecies.Cat ? "گربه" : "سگ";
            var stage = food.Stage switch
            {
                LifeStage.Junior => pet == "گربه" ? "بچه‌گربه" : "توله‌سگ",
                LifeStage.Senior => $"{pet} سالمند",
                _ => $"{pet} بالغ"
            };
            var names = string.Join("\n", recommendations.Products.Select(p => $"• {p.Name}، از {p.Price:N0} تومان"));
            var label = context.Search.IsTreat ? "تشویقی جای غذای اصلی رو نمی‌گیره." :
                "قبل از خرید روی بسته عبارت «غذای کامل»، گروه سنی و ترکیبات رو بررسی کن. اگر پتت بیماری، حساسیت یا رژیم خاص داره، اول با دامپزشک هماهنگ کن.";
            sections.Add($"برای {stage} می‌تونی این گزینه‌ها رو در پاستیل بررسی کنی\n{names}\n{label}");
        }
        else if (food.HoldReason == null && foodPurchase && !medical && !response.NeedsProductClarification)
            sections.Add(MissingFoodEvidence);

        return sections.Count == 0 ? MissingFoodEvidence : string.Join("\n\n", sections);
    }
}
