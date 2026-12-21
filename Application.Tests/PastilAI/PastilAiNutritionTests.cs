using Application.Services.PastilAISrv;
using Application.Services.ProductSrvs.ProductSrv;
using Xunit;

namespace Application.Tests.PastilAi;

public class PastilAiNutritionTests
{
    private const string AdultCat = "برای گربه بالغ چه غذای خشکی بخرم؟";
    private const string Complete = "یک وعده کامل و متعادل برای گربه بالغ";

    private static ProductCandidate Food(string name, string second = "") =>
        new() { Name = name, SecondName = second, LeafName = "غذای خشک گربه", ParentName = "گربه" };

    [Fact]
    public void Rejects_conflicting_english_title_even_if_category_and_persian_name_match()
    {
        var query = new PastilAiProductSearch("غذای خشک بچه گربه ۹ ماهه");
        var candidate = Food("غذای خشک بچه گربه کیتن", "Kitten Dry Food For Dogs");
        Assert.True(query.MatchScore(candidate) < 0);
    }

    [Theory]
    [InlineData("غذای خشک گربه بالغ", "غذای کامل", "", true)]
    [InlineData("غذای خشک گربه بالغ", "غذای کامل", "این محصول مکمل غذایی است", false)]
    [InlineData("غذای خشک گربه بالغ", "همراه با ویتامین", "", false)]
    [InlineData("غذای خشک گربه بالغ", "غذای کمکی است و جایگزین غذای کامل نیست", "", false)]
    [InlineData("غذای خشک گربه بالغ مدل رنال", "غذای کامل", "", false)]
    [InlineData("غذای خشک گربه بالغ", "غذای کامل مخصوص سگ بالغ", "", false)]
    [InlineData("غذای خشک توله سگ", "غذای کامل", "", false)]
    [InlineData("غذای خشک بچه گربه", "غذای کامل", "", false)]
    public void Checks_species_stage_and_label_before_ranking_for_display(string name, string description, string usage, bool expected)
    {
        var rule = new PastilAiNutrition(new PastilAiProductSearch(AdultCat), AdultCat);
        Assert.Equal(expected, rule.Accepts(Food(name), description, "گربه بالغ", ["بالای یکسال"], usage));
    }

    [Fact]
    public void Four_month_old_kitten_must_match_the_actual_age_band()
    {
        const string question = "برای گربم ۴ ماهه چه غذایی بگیرم؟";
        var search = new PastilAiProductSearch(question);
        var rule = new PastilAiNutrition(search, question);
        Assert.True(search.IsFood);
        Assert.Equal(LifeStage.Junior, rule.Stage);
        var kitten = Food("غذای خشک بچه گربه");
        Assert.True(rule.Accepts(kitten, "غذای کامل", "گربه نابالغ", ["دو تا هشت ماه"], ""));
        Assert.False(rule.Accepts(kitten, "غذای کامل", "گربه نابالغ", ["هشت تا دوازده ماه"], ""));
        Assert.False(rule.Accepts(Food("غذای خشک گربه بالغ"), Complete, "", ["همه سنین"], ""));
    }

    [Theory]
    [InlineData("غذای گربه", "گربه", null, false)]
    [InlineData("غذای سگ بالغ", "گربه", 30, false)]
    [InlineData("غذای گربه بالغ", "گربه", 5, false)]
    [InlineData("غذای گربه بالغ", "گربه", 36, true)]
    [InlineData("غذای گربه بالغ که به مرغ حساسیت داره", "گربه", 24, false)]
    public void Insufficient_or_conflicting_evidence_prevents_food_cards(string question, string species, int? months, bool medical)
    {
        var rule = new PastilAiNutrition(new PastilAiProductSearch(question, species), question, months, medicalHistory: medical);
        Assert.NotNull(rule.HoldReason);
        Assert.False(rule.Accepts(Food("غذای خشک گربه بالغ"), Complete, "", [], ""));
    }

    [Fact]
    public void Follow_up_keeps_the_product_and_checks_prior_allergies_without_mixing_pets()
    {
        const string message = "کرج هستم از کجا تهیه کنم";
        Assert.True(PastilAiProductSearch.AsksAboutDelivery(message));
        Assert.True(PastilAiProductSearch.AsksAboutDelivery("شیراز هستم، از پت‌شاپ تهران می‌تونم خرید کنم؟"));
        Assert.Contains(AdultCat, PastilAiProductSearch.ResolveQuestion(message, [AdultCat]));
        Assert.Contains("گربم", PastilAiProductSearch.ResolveQuestion("چه غذایی بخرم؟", ["گربم ۴ ماهشه"]));
        Assert.Equal("غذای سگ بالغ", PastilAiProductSearch.ResolveQuestion("غذای سگ بالغ", ["گربم ۴ ماهشه"]));
        Assert.False(PastilAiProductSearch.AsksAboutDelivery("پیگیری ارسال سفارشم"));
        Assert.False(PastilAiProductSearch.AsksAboutDelivery("ارسال عکس"));
        Assert.True(PastilAiNutrition.RecentHealthRisk(["گربم به مرغ حساسیت داره"], PetSpecies.Cat));
        Assert.False(PastilAiNutrition.RecentHealthRisk(["سگم به مرغ حساسیت داره"], PetSpecies.Cat));
    }
}
