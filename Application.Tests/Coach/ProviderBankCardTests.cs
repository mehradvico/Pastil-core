using Application.Common.Interface;
using Application.Services.Dto;
using Application.Services.FinanceSrvs.UserBankCardSrv;
using Application.Services.FinanceSrvs.UserBankCardSrv.Dto;
using Application.Services.Setting.NoticeSrv.Iface;
using Entities.Entities;
using Microsoft.EntityFrameworkCore;
using Persistence.Context;
using Xunit;

namespace Application.Tests.Coach;

public class ProviderBankCardTests(CoachLocalDbFixture fixture) : IClassFixture<CoachLocalDbFixture>
{
    [Fact]
    public async Task OwnerCanResubmitAnEditedCardAndApprovalAppliesOnlyToTheReviewedDetails()
    {
        var seed = fixture.Seed();
        using var db = fixture.NewContext();
        var issuer = new BankCard { BankName = "Test", CardPrefix = "999999" };
        var card = new UserBankCard
        {
            UserId = seed.OwnerUserId, BankCard = issuer, CardHolderName = "Owner",
            CardNumber = "9999990000000001", CreateDate = DateTime.Today.AddDays(-7),
            LastUpdateDate = DateTime.Today.AddDays(-1), Approved = false, AdminDetail = "Previous review"
        };
        db.UserBankCards.Add(card);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var owner = Service(db, seed.OwnerUserId);
        var admin = Service(db, seed.OtherUserId, "Admin");
        var edit = new UserBankCardDto { Id = card.Id, CardHolderName = "Edited owner", CardNumber = card.CardNumber };
        var reviewed = new UserBankCardApproveDto { Id = card.Id, Approved = true, LastUpdateDate = card.LastUpdateDate };
        Assert.True((await owner.FindAsyncVDto(card.Id)).Data.CanEdit);
        Assert.False(Service(db, seed.OtherUserId).UpdateDto(edit).IsSuccess);
        Assert.True(owner.UpdateDto(edit).IsSuccess);
        var firstEdit = (await owner.FindAsyncVDto(card.Id)).Data;
        Assert.True(firstEdit.CanEdit);
        Assert.False(firstEdit.Approved);
        Assert.Null(firstEdit.AdminDetail);
        Assert.False((await admin.UpdateUserBankCardApproveAsyncDto(reviewed)).IsSuccess);
        reviewed.LastUpdateDate = firstEdit.LastUpdateDate;
        Assert.True((await admin.UpdateUserBankCardApproveAsyncDto(reviewed)).IsSuccess);
        Assert.True((await owner.FindAsyncVDto(card.Id)).Data.Approved);

        db.ChangeTracker.Clear();
        edit.CardHolderName = "Latest owner";
        Assert.True(owner.UpdateDto(edit).IsSuccess);
        var latest = (await owner.FindAsyncVDto(card.Id)).Data;
        Assert.Equal(edit.CardHolderName, latest.CardHolderName);
        Assert.False(latest.Approved);
        Assert.True(latest.CanEdit);
        Assert.False((await admin.UpdateUserBankCardApproveAsyncDto(reviewed)).IsSuccess);
    }

    [Fact]
    public async Task ReviewSavesAndApprovesExactlyTheVersionThatWasOpened()
    {
        var seed = fixture.Seed();
        using var db = fixture.NewContext();
        var version = DateTime.Today.AddDays(-1);
        var card = new UserBankCard
        {
            UserId = seed.OwnerUserId,
            BankCard = new BankCard { BankName = "Test", CardPrefix = "999998" },
            CardHolderName = "Original owner", CardNumber = "9999980000000001",
            CreateDate = version, LastUpdateDate = version, Approved = false, AdminDetail = "Previous review"
        };
        db.UserBankCards.Add(card);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var reviewer = Service(db, seed.OtherUserId, "FinanceReviewer");
        var review = new UserBankCardApproveDto
        {
            Id = card.Id, Approved = true, LastUpdateDate = version.AddDays(-1),
            CardDetails = new UserBankCardReviewDetailsDto
            {
                CardHolderName = "Verified owner", CardNumber = card.CardNumber, ShebaNumber = "IR000000000000000000000001"
            }
        };

        Assert.False((await reviewer.UpdateUserBankCardApproveAsyncDto(review)).IsSuccess);
        var before = (await reviewer.FindAsyncVDto(card.Id)).Data;
        Assert.Equal("Original owner", before.CardHolderName);
        Assert.False(before.Approved);

        review.LastUpdateDate = version;
        Assert.True((await reviewer.UpdateUserBankCardApproveAsyncDto(review)).IsSuccess);
        var after = (await reviewer.FindAsyncVDto(card.Id)).Data;
        Assert.Equal(review.CardDetails.CardHolderName, after.CardHolderName);
        Assert.Equal(review.CardDetails.ShebaNumber, after.ShebaNumber);
        Assert.True(after.Approved);
        Assert.Null(after.AdminDetail);
        Assert.False((await reviewer.UpdateUserBankCardApproveAsyncDto(review)).IsSuccess);
    }

    private UserBankCardService Service(DataBaseContext db, long userId, string role = "User")
    {
        var user = new CurrentUserDto { UserId = userId, RoleEnum = role };
        var current = FakeProxy<ICurrentUserHelper>.Create((method, _) => method.Name == "get_CurrentUser" ? user : null).Instance;
        return new UserBankCardService(db, current, fixture.Mapper, FakeProxy<INoticeService>.Create().Instance);
    }
}
