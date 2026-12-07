using Application.Services.Setting.NoticeSrv;
using Xunit;

namespace Application.Tests.Notice;

public class NoticeDisplayTextTests
{
    [Fact]
    public void OrderUsesTheOrderCodeAndActualStoreNames()
    {
        var metadata = new Dictionary<string, string>
        {
            ["orderId"] = "73914", ["orderCode"] = "ORD-1234", ["storeNames"] = "پت‌شاپ باران"
        };

        Assert.Equal("سفارش جدید شماره ORD-1234 از فروشگاه «پت‌شاپ باران» ثبت شد.",
            NoticeDisplayText.RenderMessage(NoticeTypeLabels.ProductOrderRegistered, "سفارش {orderId}", metadata));
    }

    [Theory]
    [InlineData(NoticeTypeLabels.ClinicReserveRegistered, "venueName", "کلینیک")]
    [InlineData(NoticeTypeLabels.CoachReserveRegistered, "venueName", "مربی")]
    [InlineData(NoticeTypeLabels.GroomerReserveRegistered, "venueName", "آرایشگاه")]
    [InlineData(NoticeTypeLabels.PansionReserveRegistered, "pansionName", "پانسیون")]
    [InlineData("SchoolReserve.Registered", "venueName", "مدرسه")]
    public void ReservationUsesThePublicCodeAndVenueName(string label, string nameKey, string venue)
    {
        var metadata = new Dictionary<string, string> { ["referenceId"] = "73914", [nameKey] = "باران" };

        Assert.Equal($"رزرو جدید شماره RES-1234 از {venue} «باران» ثبت شد.",
            NoticeDisplayText.RenderMessage(label, "رزرو {referenceId}", metadata, "RES-1234"));
        Assert.Equal($"رزرو جدید از {venue} «باران» ثبت شد.",
            NoticeDisplayText.RenderMessage(label, "رزرو {referenceId}", metadata));
    }

    [Fact]
    public void BankCardChangeNamesTheProvider()
    {
        var metadata = new Dictionary<string, string> { ["referenceId"] = "73914" };

        Assert.Equal("ارائه‌دهنده «سارا احمدی» اطلاعات کارت بانکی‌اش را تغییر داد.", NoticeDisplayText.RenderMessage(
            NoticeTypeLabels.UserBankCardUpdated, "شناسه {referenceId}", metadata, actorName: "سارا احمدی", isProvider: true));
    }

    [Fact]
    public void UserFacingTemplatesDoNotUseInternalIdentifiersOrNavigationUrls()
    {
        var metadata = new Dictionary<string, string>
        {
            ["referenceId"] = "73914", ["userPetId"] = "59632", ["url"] = "/admin/detail-73914",
            ["elapsed"] = "۳ ساعت گذشته است. ", ["reason"] = "متن ثبت‌شده"
        };

        Assert.Equal("۳ ساعت گذشته است. رزرو #RES-1234 متن ثبت‌شده",
            NoticeDisplayText.Render("{elapsed}رزرو #{referenceId} {reason}", metadata, "RES-1234"));
        Assert.Equal("متن ثبت‌شده", NoticeDisplayText.Render("#{referenceId}{userPetId}{url}{reason}", metadata));
    }
}
