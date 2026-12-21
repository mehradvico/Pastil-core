using Application.Common.Dto.LocationPoint;
using Application.Services.FinanceSrvs.SettlementSrv;
using Application.Services.PansionSrvs.PansionOwnershipSrv;
using Application.Services.PansionSrvs.PansionSrv;
using Application.Services.PansionSrvs.PansionSrv.Dto;
using Entities.Entities;
using Entities.Entities.PansionField;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Application.Tests.Coach;

/// <summary>
/// مالک پانسیون با Pansion.ProviderId از ارائه‌دهنده خوانده می‌شود.
/// </summary>
public class PansionOwnershipTests : IClassFixture<CoachLocalDbFixture>
{
    private readonly CoachLocalDbFixture _fixture;

    public PansionOwnershipTests(CoachLocalDbFixture fixture) => _fixture = fixture;

    private PansionOwnershipService NewOwnership() => new(_fixture.NewContext());

    private PansionService NewPansionService() => new(
        _fixture.NewContext(), _fixture.Mapper,
        FakeProxy<Application.Services.Setting.NoticeSrv.Iface.INoticeService>.Create().Instance,
        FakeProxy<Application.Services.CommonSrv.PushNotificationSrv.Iface.IPushNotificationService>.Create().Instance,
        Microsoft.Extensions.Logging.Abstractions.NullLogger<PansionService>.Instance);

    private async Task<long> AddPansionAsync(CoachLocalDbFixture.SeedData seed, long? providerId)
    {
        using var context = _fixture.NewContext();
        var pansion = new Pansion { Name = "Pansion " + Guid.NewGuid().ToString("N")[..4], ProviderId = providerId, Active = true, StateId = seed.StateId, CityId = seed.CityId, AddressValue = "a" };
        context.Pansions.Add(pansion);
        await context.SaveChangesAsync();
        return pansion.Id;
    }



    private async Task GrantPansionRoleAsync(long providerId)
    {
        using var context = _fixture.NewContext();
        var role = await context.ProviderRoles.FirstOrDefaultAsync(r => r.Label == Entities.Entities.ProviderField.ProviderRoleLabels.Pansion);
        if (role == null)
        {
            role = new Entities.Entities.ProviderField.ProviderRole { Name = "Pansion", Label = Entities.Entities.ProviderField.ProviderRoleLabels.Pansion, Active = true };
            context.ProviderRoles.Add(role);
            await context.SaveChangesAsync();
        }
        context.ProviderRoleAssignments.Add(new Entities.Entities.ProviderField.ProviderRoleAssignment { ProviderId = providerId, ProviderRoleId = role.Id, Approved = true });
        await context.SaveChangesAsync();
    }

    private static PansionDto NewRequest(CoachLocalDbFixture.SeedData seed, long? providerId) => new()
    {
        Name = "New pansion",
        IsDaycare = false,
        StateId = seed.StateId,
        CityId = seed.CityId,
        AddressValue = "addr",
        Location = new PointDto(51.4, 35.7),
        OpenHour = "08:00",
        CloseHour = "20:00",
        PansionPrice = 100000,
        ProviderId = providerId,
    };



    [Fact]
    public async Task ProviderWithPansionRole_OwnsPansions_WithProviderOwnership()
    {
        if (!_fixture.Available) return;
        var seed = _fixture.Seed();
        var ownership = NewOwnership();

        // بدون نقش و بدون نمایندگی: پیام روشن
        Assert.Equal(Resource.Notification.PansionNeedsProviderRole, (await ownership.ResolveOwnerForNewPansionAsync(seed.OwnerUserId)).Error);

        // ادمین: ارائه‌دهنده بدون نقش «پانسیون» پذیرفته نمی‌شود
        var rejected = await NewPansionService().InsertAsyncDto(NewRequest(seed, seed.ProviderId));
        Assert.False(rejected.IsSuccess);
        Assert.Contains(Resource.Notification.ProviderRoleRequired, rejected.Messages.Select(m => m.Item1));

        await GrantPansionRoleAsync(seed.ProviderId);
        var owner = await ownership.ResolveOwnerForNewPansionAsync(seed.OwnerUserId);
        Assert.True(owner.Ok);
        Assert.Equal(seed.ProviderId, owner.ProviderId);

        var created = await NewPansionService().InsertAsyncDto(NewRequest(seed, seed.ProviderId));
        Assert.True(created.IsSuccess);
        var pansionId = created.Data.Id;
        using (var ctx = _fixture.NewContext())
        {
            var row = await ctx.Pansions.AsNoTracking().SingleAsync(p => p.Id == pansionId);
            Assert.Equal(seed.ProviderId, row.ProviderId);
            Assert.False(row.Active); // درخواست تا تأیید ادمین غیرفعال است
        }

        Assert.Equal(pansionId, await ownership.PansionOfPansionAsync(pansionId, seed.OwnerUserId));
        Assert.Null(await ownership.PansionOfPansionAsync(pansionId, seed.OtherUserId, approvedOnly: false));
        Assert.Contains(pansionId, NewPansionService().Search(new PansionInputDto { OwnerUserId = seed.OwnerUserId, PageIndex = 1, PageSize = 50 }).List.Select(s => s.Id));
        Assert.DoesNotContain(pansionId, NewPansionService().Search(new PansionInputDto { OwnerUserId = seed.OtherUserId, PageIndex = 1, PageSize = 50 }).List.Select(s => s.Id));

        // ارائه‌دهنده‌ی غیرفعال: نوشتن بسته، خواندن مال خودش آزاد
        using (var ctx = _fixture.NewContext())
            await ctx.Providers.Where(p => p.Id == seed.ProviderId).ExecuteUpdateAsync(s => s.SetProperty(p => p.Active, false));
        Assert.Null(await ownership.PansionOfPansionAsync(pansionId, seed.OwnerUserId));
        Assert.Equal(pansionId, await ownership.PansionOfPansionAsync(pansionId, seed.OwnerUserId, approvedOnly: false));
    }

    [Fact]
    public async Task AllFourServices_ShareOneProfile()
    {
        if (!_fixture.Available) return;
        var seed = _fixture.Seed();
        await GrantPansionRoleAsync(seed.ProviderId);
        var request = NewRequest(seed, seed.ProviderId);
        request.OffersNormalBoarding = request.IsInfectious = request.IsNonInfectiousCare = true;
        request.OffersDaycare = true;
        request.SchoolPrice = 20000;
        request.InfectiousPrice = 200000;
        request.TherapeuticPrice = 300000;
        var created = await NewPansionService().InsertAsyncDto(request);
        Assert.True(created.IsSuccess);
        var boardingId = created.Data.Id;
        foreach (var filter in new[] {
            new PansionInputDto { IsDaycare = false, OffersNormalBoarding = true },
            new PansionInputDto { IsDaycare = false, IsInfectious = true },
            new PansionInputDto { IsDaycare = false, IsNonInfectiousCare = true },
            new PansionInputDto { IsDaycare = true } })
        {
            filter.OwnerUserId = seed.OwnerUserId;
            filter.PageIndex = 1;
            filter.PageSize = 10;
            Assert.Contains(boardingId, NewPansionService().Search(filter).List.Select(p => p.Id));
        }

        var edit = NewRequest(seed, seed.ProviderId);
        edit.Id = boardingId;
        edit.IsInfectious = edit.IsNonInfectiousCare = false;
        Assert.True((await NewPansionService().ResubmitAsyncDto(edit, seed.OwnerUserId)).IsSuccess);
        var profile = (await NewPansionService().FindAsyncVDto(boardingId)).Data;
        Assert.True(profile.OffersNormalBoarding && profile.IsInfectious && profile.IsNonInfectiousCare && profile.OffersDaycare);
        Assert.Null(profile.IsDaycare);
        Assert.Equal(20000d, profile.SchoolPrice);
        Assert.Equal(200000d, profile.InfectiousPrice);
        Assert.Equal(300000d, profile.TherapeuticPrice);

        edit.UpdateServices = true;
        edit.OffersDaycare = edit.OffersNormalBoarding = edit.IsInfectious = edit.IsNonInfectiousCare = false;
        Assert.False((await NewPansionService().ResubmitAsyncDto(edit, seed.OwnerUserId)).IsSuccess);
        edit.OffersDaycare = true;
        edit.SchoolPrice = 20000;
        Assert.True((await NewPansionService().ResubmitAsyncDto(edit, seed.OwnerUserId)).IsSuccess);
        Assert.True((await NewPansionService().FindAsyncVDto(boardingId)).Data.IsDaycare == true);
    }

    [Fact]
    public async Task PansionFinance_WorksByOwnership_WithProviderOwnership()
    {
        if (!_fixture.Available) return;
        var seed = _fixture.Seed();
        var pansionId = await AddPansionAsync(seed, providerId: seed.ProviderId);
        var finance = new Application.Services.FinanceSrvs.FinancePansionSrv.FinancePansionService(_fixture.NewContext());

        var mine = await finance.SearchPansionAsync(new() { }, seed.OwnerUserId);
        Assert.True(mine.IsSuccess);
        Assert.Contains(pansionId, mine.Data.Pansions.Select(p => p.Id));

        var other = await finance.SearchPansionAsync(new() { PansionId = pansionId }, seed.OtherUserId);
        Assert.False(other.IsSuccess);
        Assert.Contains(Resource.Notification.AccessDenied, other.Messages.Select(m => m.Item1));

        var admin = await finance.SearchPansionAsync(new() { PansionId = pansionId }, ownerUserId: null);
        Assert.True(admin.IsSuccess);
        Assert.Equal(pansionId, Assert.Single(admin.Data.Pansions).Id);

        Assert.False((await finance.SearchPansionAsync(new() { }, ownerUserId: null)).IsSuccess);
    }

    [Fact]
    public async Task AdminCreate_WithoutAnyOwner_IsRejected()
    {
        if (!_fixture.Available) return;
        var seed = _fixture.Seed();
        var result = await NewPansionService().InsertAsyncDto(NewRequest(seed, null));
        Assert.False(result.IsSuccess);
        Assert.Contains(Resource.Notification.PansionProviderRequired, result.Messages.Select(m => m.Item1));
    }

    [Fact]
    public void SettlementPools_SplitByProvider()
    {
        // استخر تسویه فقط رزروهای پانسیون همین ارائه‌دهنده را می‌شمارد.
        var options = new DbContextOptionsBuilder<Persistence.Context.DataBaseContext>()
            .UseSqlServer("Server=(local);Database=TranslationOnly;Integrated Security=true;TrustServerCertificate=true", sql => sql.UseNetTopologySuite())
            .Options;
        using var context = new Persistence.Context.DataBaseContext(options);

        var provider = SettlementSources.ProviderPansionReserves(context, 7).ToQueryString();

        Assert.Contains("[ProviderId] =", provider);
        Assert.Contains("StatusId", provider);
        Assert.Contains("OwnerDecision", provider);
    }
}
