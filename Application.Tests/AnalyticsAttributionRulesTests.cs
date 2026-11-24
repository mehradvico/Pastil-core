using Application.Common.Analytics;
using Xunit;

public class AnalyticsAttributionRulesTests
{
    private const string Link = "8aa0d2a0-a420-4b15-8b10-a858c06df441";
    [Fact] public void Only_the_actual_vendor_of_the_payment_can_be_attributed()
    {
        Assert.Null(AttributionRules.Select($"store:12:{Link}", "store", 123));
        Assert.Null(AttributionRules.Select($"clinic:12:{Link}", "store", 12));
        Assert.Equal(Guid.Parse(Link), AttributionRules.Select($"clinic:2:{Link},store:12:{Link}", "store", 12)?.LinkId);
    }
    [Theory]
    [InlineData("store:0:8aa0d2a0-a420-4b15-8b10-a858c06df441")]
    [InlineData("store:12:wrong")]
    [InlineData("store:12:8aa0d2a0-a420-4b15-8b10-a858c06df441,store:12:8aa0d2a0-a420-4b15-8b10-a858c06df441")]
    [InlineData("wallet:12:8aa0d2a0-a420-4b15-8b10-a858c06df441")]
    public void Malformed_and_ambiguous_claims_are_ignored(string header) => Assert.Null(AttributionRules.Select(header, "store", 12));
}
