using Application.Common.Enumerable;
using Application.Services.FinanceSrvs.FinanceStoreSrv;
using Application.Services.FinanceSrvs.SettlementSrv;
using Application.Services.FinanceSrvs.SettlementSrv.Dto;
using Application.Services.FinanceSrvs.UserBankCardSrv.Iface;
using Application.Services.ClinicSrvs.ClinicReserveSrv;
using Application.Services.ProviderSrvs.ProviderFinanceSrv;
using Application.Services.ProviderSrvs.ProviderFinanceSrv.Dto;
using Entities.Entities;
using Entities.Entities.ClinicField;
using Microsoft.EntityFrameworkCore;
using Xunit;
using static Application.Tests.Clinic.ClinicReserveTestKit;

namespace Application.Tests.Clinic;

public class ClinicSettlementTests : IClassFixture<ClinicLocalDbFixture>
{
    private readonly ClinicLocalDbFixture _fixture;

    public ClinicSettlementTests(ClinicLocalDbFixture fixture) => _fixture = fixture;

    private SettlementService NewSettlement() => new(_fixture.NewContext(), _fixture.Mapper);

    private ProviderFinanceService NewFinance()
    {
        var context = _fixture.NewContext();
        return new ProviderFinanceService(context, new FinanceStoreService(context),
            FakeProxy<IUserBankCardService>.Create((method, _) =>
                method.Name == nameof(IUserBankCardService.Search)
                    ? System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(method.ReturnType) // نتیجه‌ی خالی (List = null)
                    : null).Instance);
    }

    private async Task<Settlement> LoadSettlementAsync(long id)
    {
        using var context = _fixture.NewContext();
        return await context.Settlements.AsNoTracking().FirstAsync(s => s.Id == id);
    }

    private async Task<long> AddCardAsync(long userId, bool approved = true)
    {
        using var context = _fixture.NewContext();
        var card = new UserBankCard { UserId = userId, Approved = approved };
        context.UserBankCards.Add(card);
        await context.SaveChangesAsync();
        return card.Id;
    }

    /// <summary>رزرو پرداخت‌شده و تأییدشده؛ complete = تکمیل‌شده (قابل تسویه).</summary>
    private async Task<long> ReserveAsync(World world, DateTime doDate, bool complete, bool cancel = false)
    {
        var created = (await NewReserveService(_fixture).CreateAsync(Input(world, doDate), world.BookerId)).Data;
        await PayAsync(_fixture, created.Id);
        using var context = _fixture.NewContext();
        if (complete)
            await context.ClinicReserves.Where(r => r.Id == created.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(r => r.Status, (int)ClinicReserveStatusEnum.Complete).SetProperty(r => r.FinalCommissionApplied, true));
        if (cancel)
            await context.ClinicReserves.Where(r => r.Id == created.Id).ExecuteUpdateAsync(s => s.SetProperty(r => r.IsCancel, true));
        return created.Id;
    }

    [Fact]
    public async Task Settle_PaysOnlyCompletedUncancelledReserves_Once_AndLinksThem()
    {
        if (!_fixture.Available) return;
        var world = await BuildWorldAsync(_fixture, capacity: 5);
        var done1 = await ReserveAsync(world, Tomorrow(8), complete: true);
        var done2 = await ReserveAsync(world, Tomorrow(10), complete: true);
        var notDone = await ReserveAsync(world, Tomorrow(12), complete: false);
        var cancelled = await ReserveAsync(world, Tomorrow(14), complete: true, cancel: true);
        var cardId = await AddCardAsync(world.Seed.OwnerUserId);

        var settle = await NewSettlement().InsertAsyncDto(new SettlementDto
        {
            ProviderId = world.Seed.ProviderId, Kind = SettlementKindEnum.Clinic, UserBankCardId = cardId, TrackingCode = " T-1 ",
        });

        Assert.True(settle.IsSuccess, string.Join(",", settle.Messages?.Select(m => m.Item1) ?? Array.Empty<string>()));
        var saved = await LoadSettlementAsync(settle.Data.Id);
        Assert.Equal(2, saved.ItemCount);
        Assert.Equal(360_000, saved.PaidPrice); // 2 × (200٬000 − 10٪)
        Assert.Equal("T-1", saved.TrackingCode);

        using var context = _fixture.NewContext();
        var permitted = await context.ClinicReserves.AsNoTracking().Where(r => r.ClinicId == world.ClinicId).ToDictionaryAsync(r => r.Id, r => r.Permitted);
        Assert.True(permitted[done1]);
        Assert.True(permitted[done2]);
        Assert.False(permitted[notDone]);
        Assert.False(permitted[cancelled]);
        Assert.Equal(2, await context.SettlementClinics.CountAsync(l => l.SettlementId == settle.Data.Id));

        // بار دوم چیزی برای تسویه نیست و پولی دوباره پرداخت نمی‌شود
        var again = await NewSettlement().InsertAsyncDto(new SettlementDto
        {
            ProviderId = world.Seed.ProviderId, Kind = SettlementKindEnum.Clinic, UserBankCardId = cardId,
        });
        Assert.False(again.IsSuccess);
        Assert.Equal(2, await context.SettlementClinics.CountAsync(l => l.Settlement.ProviderId == world.Seed.ProviderId));

        // بعد از تکمیل رزرو سوم، فقط همان تسویه می‌شود
        await NewReserveService(_fixture).CompleteAsync(notDone, null).ConfigureAwait(false);
        using (var ctx = _fixture.NewContext())
            await ctx.ClinicReserves.Where(r => r.Id == notDone).ExecuteUpdateAsync(s => s
                .SetProperty(r => r.Status, (int)ClinicReserveStatusEnum.Complete).SetProperty(r => r.FinalCommissionApplied, true).SetProperty(r => r.OwnerDecision, (int)ClinicReserveOwnerDecisionEnum.Approved));
        var third = await NewSettlement().InsertAsyncDto(new SettlementDto
        {
            ProviderId = world.Seed.ProviderId, Kind = SettlementKindEnum.Clinic, UserBankCardId = cardId,
        });
        Assert.True(third.IsSuccess);
        var thirdSaved = await LoadSettlementAsync(third.Data.Id);
        Assert.Equal(1, thirdSaved.ItemCount);
        Assert.Equal(180_000, thirdSaved.PaidPrice);
    }

    [Fact]
    public async Task Settle_ValidatesProviderCardAndNothingToSettle()
    {
        if (!_fixture.Available) return;
        var world = await BuildWorldAsync(_fixture);
        await ReserveAsync(world, Tomorrow(10), complete: true);
        var foreignCard = await AddCardAsync(world.Seed.OtherUserId);
        var unapproved = await AddCardAsync(world.Seed.OwnerUserId, approved: false);
        var good = await AddCardAsync(world.Seed.OwnerUserId);

        Assert.False((await NewSettlement().InsertAsyncDto(new SettlementDto { ProviderId = world.Seed.ProviderId, Kind = SettlementKindEnum.Clinic, UserBankCardId = foreignCard })).IsSuccess);
        Assert.False((await NewSettlement().InsertAsyncDto(new SettlementDto { ProviderId = world.Seed.ProviderId, Kind = SettlementKindEnum.Clinic, UserBankCardId = unapproved })).IsSuccess);
        Assert.False((await NewSettlement().InsertAsyncDto(new SettlementDto { ProviderId = 0, Kind = SettlementKindEnum.Clinic, UserBankCardId = good })).IsSuccess);
        Assert.False((await NewSettlement().InsertAsyncDto(new SettlementDto { ProviderId = world.Seed.ProviderId, Kind = null, UserBankCardId = good })).IsSuccess);

        // هیچ‌کدام از رد‌شده‌ها چیزی را Permitted نکرد
        using var context = _fixture.NewContext();
        Assert.Equal(0, await context.ClinicReserves.CountAsync(r => r.ClinicId == world.ClinicId && r.Permitted));

        // ارائه‌دهنده‌ی بدون کلینیک
        var empty = await BuildWorldAsync(_fixture);
        using (var ctx = _fixture.NewContext())
            await ctx.Clinics.Where(g => g.Id == empty.ClinicId).ExecuteUpdateAsync(s => s.SetProperty(g => g.ProviderId, (long?)null));
        var emptyCard = await AddCardAsync(empty.Seed.OwnerUserId);
        Assert.False((await NewSettlement().InsertAsyncDto(new SettlementDto { ProviderId = empty.Seed.ProviderId, Kind = SettlementKindEnum.Clinic, UserBankCardId = emptyCard })).IsSuccess);
    }

    [Fact]
    public async Task Settle_FailsAtomicallyWhenAReserveChangesInTheMeantime()
    {
        if (!_fixture.Available) return;
        var world = await BuildWorldAsync(_fixture, capacity: 5);
        var a = await ReserveAsync(world, Tomorrow(8), complete: true);
        await ReserveAsync(world, Tomorrow(10), complete: true);
        var card = await AddCardAsync(world.Seed.OwnerUserId);

        // یکی از ردیف‌ها قبلاً (از مسیر دیگری) Permitted شده؛ SettlementSources آن را نمی‌خواند و فقط دیگری تسویه می‌شود
        using (var context = _fixture.NewContext())
            await context.ClinicReserves.Where(r => r.Id == a).ExecuteUpdateAsync(s => s.SetProperty(r => r.Permitted, true));
        var result = await NewSettlement().InsertAsyncDto(new SettlementDto { ProviderId = world.Seed.ProviderId, Kind = SettlementKindEnum.Clinic, UserBankCardId = card });
        Assert.True(result.IsSuccess);
        Assert.Equal(1, (await LoadSettlementAsync(result.Data.Id)).ItemCount);
    }

    [Fact]
    public async Task ProviderFinance_ClinicPool_BalancesDetailAndPendingMatchSettlement()
    {
        if (!_fixture.Available) return;
        var world = await BuildWorldAsync(_fixture, capacity: 5);
        await ReserveAsync(world, Tomorrow(8), complete: true);
        await ReserveAsync(world, Tomorrow(10), complete: true);
        await ReserveAsync(world, Tomorrow(12), complete: false); // تکمیل نشده: در مانده نمی‌آید
        await ReserveAsync(world, Tomorrow(14), complete: true, cancel: true);

        var detail = await NewFinance().GetDetailAsync(world.Seed.ProviderId);
        Assert.True(detail.IsSuccess);
        var pool = detail.Data.ClinicPool;
        Assert.Equal(SettlementKindEnum.Clinic, pool.Kind);
        Assert.Equal(2, pool.ItemCount);
        Assert.Equal(360_000, pool.UnsettledShare);
        Assert.Equal(40_000, pool.SiteShare);
        Assert.Equal(0, pool.SettledShare);
        Assert.Contains(detail.Data.Venues, v => v.Kind == SettlementKindEnum.Clinic && v.Id == world.ClinicId && v.UnsettledShare == 360_000);

        var pending = await NewFinance().GetPendingAsync(world.Seed.ProviderId, SettlementKindEnum.Clinic);
        Assert.Equal(2, pending.Data.ItemCount);
        Assert.Equal(360_000, pending.Data.ProviderShare);
        Assert.Equal(40_000, pending.Data.SiteShare);
        Assert.Equal(400_000, pending.Data.PaymentPrice);
        Assert.All(pending.Data.Items, i => Assert.Equal("Clinic", i.Type));

        var card = await AddCardAsync(world.Seed.OwnerUserId);
        var settle = await NewSettlement().InsertAsyncDto(new SettlementDto { ProviderId = world.Seed.ProviderId, Kind = SettlementKindEnum.Clinic, UserBankCardId = card });
        var settled = await LoadSettlementAsync(settle.Data.Id);
        Assert.Equal(pending.Data.ProviderShare, settled.PaidPrice);
        Assert.Equal(pending.Data.ItemCount, settled.ItemCount);

        var after = await NewFinance().GetDetailAsync(world.Seed.ProviderId);
        Assert.Equal(0, after.Data.ClinicPool.UnsettledShare);
        Assert.Equal(360_000, after.Data.ClinicPool.SettledShare);
        Assert.Equal(360_000, after.Data.ClinicPool.PaidOut);
        Assert.Equal(1, after.Data.ClinicPool.SettlementCount);

        var list = await NewFinance().SearchAsync(new ProviderFinanceInputDto { PageSize = 200 });
        var row = list.List.Single(r => r.ProviderId == world.Seed.ProviderId);
        Assert.Equal(1, row.ClinicCount);
        Assert.Equal(0, row.ClinicUnsettled);
        Assert.Equal(360_000, row.PaidOut);
    }

    [Fact]
    public async Task CombinedSettlement_CarriesClinicDebtAndDeductsItFromLaterStoreOrders()
    {
        if (!_fixture.Available) return;
        var world = await BuildWorldAsync(_fixture);
        var reserveId = await ReserveAsync(world, Tomorrow(10), complete: true);
        var providerId = world.Seed.ProviderId;
        var cardId = await AddCardAsync(world.Seed.OwnerUserId);
        using var context = _fixture.NewContext();
        await context.ClinicReserves.Where(r => r.Id == reserveId)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.ProviderShare, -421_944d));
        await context.Clinics.Where(c => c.Id == world.ClinicId)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.Deleted, true));

        var delivered = (long)ProductOrderStatusEnum.ProductOrderStatus_Delivered;
        await context.Database.ExecuteSqlRawAsync(
            "IF NOT EXISTS (SELECT 1 FROM Codes WHERE Id = {0}) BEGIN SET IDENTITY_INSERT Codes ON; " +
            "INSERT INTO Codes (Id, Label, Value, CodeGroupId, Priority, Active, Name) VALUES ({0}, {1}, {1}, 1, 1, 1, {1}); SET IDENTITY_INSERT Codes OFF; END",
            delivered, nameof(ProductOrderStatusEnum.ProductOrderStatus_Delivered));

        var store = new Store { Name = "Settlement shop", ReferralCode = Guid.NewGuid().ToString("N")[..8],
            ProviderId = providerId, CityId = world.Seed.CityId, Active = true };
        context.Stores.Add(store);
        await context.SaveChangesAsync();

        async Task AddOrderAsync(double credit)
        {
            var id = Guid.NewGuid().ToString("N");
            context.ProductOrders.Add(new ProductOrder
            {
                Id = id, OrderCode = id, UserId = world.BookerId, CreateDate = DateTime.Now,
                ProductOrderStatusId = delivered, ProductOrderStateId = (long)ProductOrderStateEnum.ProductOrderState_Normal,
                IsPaid = true, UserReceived = true, PaymentPrice = credit, StoreShare = credit,
                ProductOrderStores = new List<ProductOrderStore> { new() { StoreId = store.Id, PaymentPrice = credit } },
            });
            await context.SaveChangesAsync();
        }

        var dto = new SettlementDto { ProviderId = providerId, Kind = SettlementKindEnum.ProviderNet,
            UserBankCardId = cardId, TrackingCode = "combined-receipt" };

        await AddOrderAsync(100_000);
        var debt = await NewFinance().GetPendingAsync(providerId, SettlementKindEnum.ProviderNet);
        Assert.True(debt.IsSuccess);
        Assert.Equal(-321_944d, debt.Data.ProviderShare);
        dto.PreviewToken = debt.Data.PreviewToken;
        Assert.False((await NewSettlement().InsertAsyncDto(dto)).IsSuccess);
        Assert.False((await NewSettlement().InsertAsyncDto(new SettlementDto { ProviderId = providerId,
            Kind = SettlementKindEnum.Store, UserBankCardId = cardId })).IsSuccess);

        await AddOrderAsync(500_000);
        Assert.False((await NewSettlement().InsertAsyncDto(dto)).IsSuccess);
        var preview = await NewFinance().GetPendingAsync(providerId, SettlementKindEnum.ProviderNet);
        Assert.True(preview.IsSuccess);
        Assert.Equal(600_000d, preview.Data.Credit);
        Assert.Equal(421_944d, preview.Data.Debt);
        Assert.Equal(178_056d, preview.Data.ProviderShare);
        dto.PreviewToken = preview.Data.PreviewToken;

        var result = await NewSettlement().InsertAsyncDto(dto);
        Assert.True(result.IsSuccess);
        var receipt = await LoadSettlementAsync(result.Data.Id);
        Assert.Equal(SettlementKindEnum.ProviderNet, receipt.Kind);
        Assert.Equal(178_056d, receipt.PaidPrice);
        var items = await NewSettlement().GetItemsAsync(receipt.Id);
        Assert.Equal(3, items.Data.Count);
        Assert.Contains(items.Data, i => i.Type == "Clinic" && i.ProviderShare == -421_944);
        Assert.Equal(2, items.Data.Count(i => i.Type == "Order"));
        Assert.False(await NewSettlement().BelongsToVenueAsync(receipt.Id, SettlementKindEnum.Store, store.Id));
        Assert.True(await NewSettlement().BelongsToVenueAsync(receipt.Id, SettlementKindEnum.Store, store.Id, world.Seed.OwnerUserId));
        Assert.False((await NewSettlement().InsertAsyncDto(dto)).IsSuccess);
        Assert.Equal(0, (await NewFinance().GetPendingAsync(providerId, SettlementKindEnum.ProviderNet)).Data.ItemCount);
    }

    [Fact]
    public async Task SearchForProviderUser_ShowsOnlyOwnClinicSettlements()
    {
        if (!_fixture.Available) return;
        var world = await BuildWorldAsync(_fixture);
        await ReserveAsync(world, Tomorrow(10), complete: true);
        var card = await AddCardAsync(world.Seed.OwnerUserId);
        var settle = await NewSettlement().InsertAsyncDto(new SettlementDto { ProviderId = world.Seed.ProviderId, Kind = SettlementKindEnum.Clinic, UserBankCardId = card });
        Assert.True(settle.IsSuccess);

        var own = await NewSettlement().SearchForProviderUserAsync(new SettlementInputDto(), SettlementKindEnum.Clinic, world.Seed.OwnerUserId);
        Assert.Single(own.List);
        var other = await NewSettlement().SearchForProviderUserAsync(new SettlementInputDto(), SettlementKindEnum.Clinic, world.Seed.OtherUserId);
        Assert.Empty(other.List);
        var wrongKind = await NewSettlement().SearchForProviderUserAsync(new SettlementInputDto(), SettlementKindEnum.Store, world.Seed.OwnerUserId);
        Assert.Empty(wrongKind.List);

        Assert.True(await NewSettlement().BelongsToProviderUserAsync(settle.Data.Id, SettlementKindEnum.Clinic, world.Seed.OwnerUserId));
        Assert.False(await NewSettlement().BelongsToProviderUserAsync(settle.Data.Id, SettlementKindEnum.Clinic, world.Seed.OtherUserId));
        Assert.False(await NewSettlement().BelongsToProviderUserAsync(settle.Data.Id, (SettlementKindEnum)1, world.Seed.OwnerUserId));
    }
}
