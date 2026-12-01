using Application.Services.PastilAISrv;
using Application.Services.ProductSrvs.ProductSrv;
using Xunit;

namespace Application.Tests;

public class PastilAiProductSearchTests
{
    private const string DogFood = "بهترین غذای خشک برای سگ بالغ چیست؟";

    [Theory]
    [InlineData("غذای پوچ گربه بالغ وینستون", "غذای سگ", false)]
    [InlineData("غذای خشک گربه بالغ", "غذای خشک سگ", false)]
    [InlineData("کنسرو غذای سگ بالغ", "غذای خشک سگ", false)]
    [InlineData("غذای خشک توله سگ", "غذای خشک سگ", false)]
    [InlineData("غذای خشک سگ بالغ", "غذای سگ", true)]
    [InlineData("Mini Adult", "غذای خشک سگ", true)]
    public void Adult_dog_dry_food_requires_compatible_catalog_evidence(string name, string category, bool expected)
    {
        var search = new PastilAiProductSearch(DogFood);
        var candidate = new ProductCandidate { Name = name, LeafName = category };
        Assert.Equal(expected, search.MatchScore(candidate) >= 0);
    }

    [Fact]
    public void Weight_reply_keeps_the_product_and_latest_detail_for_the_request_form()
    {
        var question = PastilAiProductSearch.ResolveQuestion("۱۰ کیلو", [DogFood]);
        Assert.Contains(DogFood, question);
        Assert.Contains("۱۰ کیلو", question);
        Assert.Equal("غذای خشک", new PastilAiProductSearch(question).TitleTerm);
    }

    [Theory]
    [InlineData("۱۰ کیلو", "کلینیک نزدیک کجاست؟")]
    [InlineData("کلینیک نزدیک کجاست؟", DogFood)]
    [InlineData("پوچ گربه می‌خوام", DogFood)]
    public void A_different_subject_starts_a_fresh_lookup(string current, string previous)
    {
        Assert.Equal(current, PastilAiProductSearch.ResolveQuestion(current, [previous]));
    }

    [Theory]
    [InlineData("فرم درخواست محصول زیر را بر اساس وزن و جثه سگت آماده کرده‌ام تا بتوانی ثبت کنی.", true)]
    [InlineData("اگر غذا را پیدا نکردی می‌توانی فرم درخواست محصول را پر کنی.", false)]
    public void Existing_messages_can_recover_a_promised_form(string answer, bool promised)
    {
        Assert.Equal(promised, PastilAiProductSearch.MentionsPreparedForm(answer));
    }

    [Fact]
    public void Omitted_provider_ids_only_fall_back_to_products_covering_the_question()
    {
        var candidate = new ProductCandidate { Name = "غذای خشک سگ بالغ برند رفلکس" };
        Assert.True(new PastilAiProductSearch(DogFood).CoversQueryWords(candidate));
        Assert.False(new PastilAiProductSearch("غذای خشک سگ بالغ رویال کنین میخوام").CoversQueryWords(candidate));
    }
}
