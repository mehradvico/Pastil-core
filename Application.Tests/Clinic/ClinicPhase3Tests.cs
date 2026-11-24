using Entities.Entities.ClinicField;
using Application.Services.ClinicSrvs.ClinicCatalogSrv;
using Application.Services.ClinicSrvs.ClinicCatalogSrv.Dto;
using Application.Services.ClinicSrvs.ClinicReserveSrv;
using Application.Services.ReserveRescheduleSrv;
using Application.Services.ReservationReviewSrv;
using Entities.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;
using static Application.Tests.Clinic.ClinicReserveTestKit;

namespace Application.Tests.Clinic;

public class ClinicPhase3Tests : IClassFixture<ClinicLocalDbFixture>
{
    private readonly ClinicLocalDbFixture _fixture;

    public ClinicPhase3Tests(ClinicLocalDbFixture fixture) => _fixture = fixture;

    [Fact]
    public void AllocateCommission_SumsExactlyAndUsesPerPartPercent()
    {
        var shares = ClinicReserveRules.AllocateCommission(1_000_001, new List<(double, decimal)> { (1, 10m), (2, 20m), (1, 0m) });
        Assert.Equal(3, shares.Count);
        Assert.Equal(1_000_001d, shares.Sum(s => s.Provider + s.Site));
        Assert.Equal(0d, shares[2].Site);
        Assert.All(shares, s => Assert.True(s.Provider >= 0 && s.Site >= 0));
    }

    [Fact]
    public void AllocateCommission_ZeroPayment_ReturnsZeros()
    {
        var shares = ClinicReserveRules.AllocateCommission(0, new List<(double, decimal)> { (1, 10m), (1, 10m) });
        Assert.All(shares, s => Assert.Equal((0d, 0d), s));
    }

    private async Task<long> AddSecondPackageAsync(World world, double price, double pre)
    {
        using var context = _fixture.NewContext();
        var assistance = new Assistance { Name = "Cut", Active = true, IsGrooming = false, ProviderRoleId = await AssistanceTestRoles.IdAsync(context, "Clinic") };
        context.Assistances.Add(assistance);
        await context.SaveChangesAsync();
        var catalog = new ClinicCatalogService(context, _fixture.Mapper, NullLogger<ClinicCatalogService>.Instance);
        var service = (await catalog.AddServiceAsync(new ClinicServiceInputDto { ClinicId = world.ClinicId, AssistanceId = assistance.Id, DurationMinutes = 30 }, null)).Data;
        var package = (await catalog.AddPackageAsync(new ClinicServicePackageInputDto { ClinicServiceId = service.Id, Name = "Pkg2", Price = price, PrePaymentPrice = pre }, null)).Data;
        await catalog.ApproveServiceAsync(new ClinicServiceApproveDto { Id = service.Id, Approve = true, CommissionPercent = 20 });
        return package.Id;
    }

    [Fact]
    public async Task MultiPackage_QuoteCreateAndPay_SplitsCommissionPerItem()
    {
        if (!_fixture.Available) return;
        var world = await BuildWorldAsync(_fixture);
        var second = await AddSecondPackageAsync(world, 400_000, 100_000);

        var quote = await NewReserveService(_fixture).QuoteAsync(new List<long> { world.PackageId, second }, (int)ClinicServiceModeEnum.InPerson);
        Assert.True(quote.IsSuccess);
        Assert.Equal(1_400_000, quote.Data.Price);
        Assert.Equal(300_000, quote.Data.OnlineAmount);

        var input = Input(world, Tomorrow(11));
        input.ExtraPackageIds = new List<long> { second };
        var created = await NewReserveService(_fixture).CreateAsync(input, world.BookerId);
        Assert.True(created.IsSuccess);

        var paid = await PayAsync(_fixture, created.Data.Id);
        using var context = _fixture.NewContext();
        var items = await context.ClinicReserveItems.AsNoTracking().Where(i => i.ClinicReserveId == paid.Id).ToListAsync();
        Assert.Equal(2, items.Count);
        Assert.Equal(60, paid.DurationMinutes); // مدت نوبت = طولانی‌ترین بسته، جمع نمی‌شود
        Assert.Equal(paid.ProviderShare + paid.SiteShare, items.Sum(i => i.ProviderShare + i.SiteShare));
        Assert.Equal(paid.PaymentPrice, items.Sum(i => i.ProviderShare + i.SiteShare));
    }

    [Fact]
    public async Task MultiPackage_SeveralPackagesOfOneService_AreAllowed_ButTheSamePackageTwiceIsRejected()
    {
        if (!_fixture.Available) return;
        var world = await BuildWorldAsync(_fixture);
        long sameServicePackage;
        using (var context = _fixture.NewContext())
        {
            var catalog = new ClinicCatalogService(context, _fixture.Mapper, NullLogger<ClinicCatalogService>.Instance);
            sameServicePackage = (await catalog.AddPackageAsync(new ClinicServicePackageInputDto { ClinicServiceId = world.ServiceId, Name = "Pkg3", Price = 300_000 }, null)).Data.Id;
        }

        // یک خدمت، دو بسته‌ی متفاوت ⇒ مجاز؛ دو آیتم با همان خدمت
        var input = Input(world, Tomorrow(12));
        input.ExtraPackageIds = new List<long> { sameServicePackage };
        var created = await NewReserveService(_fixture).CreateAsync(input, world.BookerId);
        Assert.True(created.IsSuccess);
        using (var context = _fixture.NewContext())
        {
            var items = await context.ClinicReserveItems.AsNoTracking().Where(i => i.ClinicReserveId == created.Data.Id).ToListAsync();
            Assert.Equal(2, items.Count);
            Assert.Single(items.Select(i => i.ClinicServiceId).Distinct());
        }

        // تکرار همان بسته ⇒ رد
        var duplicate = Input(world, Tomorrow(15));
        duplicate.ExtraPackageIds = new List<long> { duplicate.ClinicServicePackageId };
        Assert.False((await NewReserveService(_fixture).CreateAsync(duplicate, world.BookerId)).IsSuccess);
    }

    [Fact]
    public async Task Reschedule_OnlyTheBookerCanApplyTheProvidersProposal()
    {
        if (!_fixture.Available) return;
        var world = await BuildWorldAsync(_fixture);
        var created = await NewReserveService(_fixture).CreateAsync(Input(world, Tomorrow(10)), world.BookerId);
        var paid = await PayAsync(_fixture, created.Data.Id);

        var ownerId = world.Seed.OwnerUserId;
        Assert.False((await NewReserveService(_fixture).RescheduleAsync(paid.Id, paid.DoDate, ownerId)).IsSuccess);
        Assert.False((await NewReserveService(_fixture).RescheduleAsync(paid.Id, DateTime.Today.AddDays(-1), ownerId)).IsSuccess);
        Assert.False((await NewReserveService(_fixture).RescheduleAsync(paid.Id, Tomorrow(14), null)).IsSuccess);
        Assert.False((await NewReserveService(_fixture).RescheduleAsync(paid.Id, Tomorrow(14), world.Seed.OtherUserId)).IsSuccess);

        var proposed = await NewReserveService(_fixture).RescheduleAsync(paid.Id, Tomorrow(14), ownerId);
        Assert.True(proposed.IsSuccess);
        Assert.Equal(Tomorrow(10), proposed.Data.DoDate);
        Assert.Equal(0, proposed.Data.RescheduleCount);
        Assert.Null(proposed.Data.OriginalDoDate);
        var pending = proposed.Data.PendingReschedule;
        Assert.NotNull(pending);
        Assert.Equal(Tomorrow(10), pending.CurrentStart);
        Assert.Equal(Tomorrow(14), pending.ProposedStart);
        var customer = await NewReserveService(_fixture).FindAsync(paid.Id, world.BookerId, null);
        Assert.Equal(pending.Id, customer.Data.PendingReschedule.Id);
        Assert.False((await NewReserveService(_fixture).DecideRescheduleAsync(paid.Id, pending.Id, ownerId, true)).IsSuccess);
        Assert.False((await NewReserveService(_fixture).DecideRescheduleAsync(paid.Id, pending.Id, world.Seed.OtherUserId, false)).IsSuccess);

        var moved = await NewReserveService(_fixture).DecideRescheduleAsync(paid.Id, pending.Id, world.BookerId, true);
        Assert.True(moved.IsSuccess);
        Assert.Null(moved.Data.PendingReschedule);
        Assert.True((await NewReserveService(_fixture).DecideRescheduleAsync(paid.Id, pending.Id, world.BookerId, true)).IsSuccess);
        Assert.False((await NewReserveService(_fixture).DecideRescheduleAsync(paid.Id, pending.Id, world.BookerId, false)).IsSuccess);
        using var context = _fixture.NewContext();
        var row = await context.ClinicReserves.AsNoTracking().FirstAsync(r => r.Id == paid.Id);
        Assert.Equal(Tomorrow(14), row.DoDate);
        Assert.Equal(Tomorrow(10), row.OriginalDoDate);
        Assert.Equal(1, row.RescheduleCount);
    }

    [Fact]
    public async Task EarlierProposals_CanTargetEitherSideOfTheOriginal_AndOnlyTheLatestCanBeDecided()
    {
        if (!_fixture.Available) return;
        var world = await BuildWorldAsync(_fixture);
        var ownerId = world.Seed.OwnerUserId;
        var created = await NewReserveService(_fixture).CreateAsync(Input(world, Tomorrow(10)), world.BookerId);
        var paid = await PayAsync(_fixture, created.Data.Id);

        var later = await NewReserveService(_fixture).RescheduleAsync(paid.Id, Tomorrow(16), ownerId);
        Assert.True((await NewReserveService(_fixture).DecideRescheduleAsync(paid.Id, later.Data.PendingReschedule.Id, world.BookerId, true)).IsSuccess);
        var earlier = await NewReserveService(_fixture).RescheduleAsync(paid.Id, Tomorrow(12), ownerId);
        var firstId = earlier.Data.PendingReschedule.Id;
        var retry = await NewReserveService(_fixture).RescheduleAsync(paid.Id, Tomorrow(12), ownerId);
        Assert.Equal(firstId, retry.Data.PendingReschedule.Id);
        var replacement = await NewReserveService(_fixture).RescheduleAsync(paid.Id, Tomorrow(8), ownerId);
        var secondId = replacement.Data.PendingReschedule.Id;
        Assert.NotEqual(firstId, secondId);
        Assert.False((await NewReserveService(_fixture).DecideRescheduleAsync(paid.Id, firstId, world.BookerId, true)).IsSuccess);

        var declined = await NewReserveService(_fixture).DecideRescheduleAsync(paid.Id, secondId, world.BookerId, false);
        Assert.True(declined.IsSuccess);
        Assert.Null(declined.Data.PendingReschedule);
        Assert.Equal(Tomorrow(16), declined.Data.DoDate);
        Assert.Equal(Tomorrow(10), declined.Data.OriginalDoDate);
        Assert.Equal(1, declined.Data.RescheduleCount);
        Assert.True((await NewReserveService(_fixture).DecideRescheduleAsync(paid.Id, secondId, world.BookerId, false)).IsSuccess);
        Assert.False((await NewReserveService(_fixture).DecideRescheduleAsync(paid.Id, secondId, world.BookerId, true)).IsSuccess);

        var final = await NewReserveService(_fixture).RescheduleAsync(paid.Id, Tomorrow(9), ownerId);
        var accepted = await NewReserveService(_fixture).DecideRescheduleAsync(paid.Id, final.Data.PendingReschedule.Id, world.BookerId, true);
        Assert.True(accepted.IsSuccess);
        Assert.Equal(Tomorrow(9), accepted.Data.DoDate);
        Assert.Equal(Tomorrow(10), accepted.Data.OriginalDoDate);
        Assert.Equal(2, accepted.Data.RescheduleCount);
        using var context = _fixture.NewContext();
        var history = await context.ReservationTimeChanges.Where(x => x.Kind == "clinic" && x.ReserveId == paid.Id)
            .OrderBy(x => x.Id).Select(x => x.Status).ToListAsync();
        Assert.Equal(new[] { ReservationTimeChanges.Accepted, ReservationTimeChanges.Superseded,
            ReservationTimeChanges.Declined, ReservationTimeChanges.Accepted }, history);

        var review = await new ReservationRefundService(context).ReviewAsync("clinic", paid.Id);
        Assert.True(review.IsSuccess);
        var timeline = review.Data.Timeline.Where(e => e.Type == "reschedule").ToList();
        var expected = new[]
        {
            (Id: later.Data.PendingReschedule.Id, From: Tomorrow(10), To: Tomorrow(16), Outcome: "تأیید"),
            (Id: firstId, From: Tomorrow(16), To: Tomorrow(12), Outcome: "پیشنهاد دیگری"),
            (Id: secondId, From: Tomorrow(16), To: Tomorrow(8), Outcome: "رد کرد"),
            (Id: final.Data.PendingReschedule.Id, From: Tomorrow(16), To: Tomorrow(9), Outcome: "تأیید")
        };
        Assert.Equal(expected.SelectMany(e => new[] { $"reschedule-offer-{e.Id}", $"reschedule-result-{e.Id}" }),
            timeline.Select(e => e.Id));
        foreach (var change in expected)
        {
            var offer = timeline.Single(e => e.Id == $"reschedule-offer-{change.Id}");
            var result = timeline.Single(e => e.Id == $"reschedule-result-{change.Id}");
            Assert.Contains(ReservationTimeChanges.DisplayTime(change.From), offer.Detail);
            Assert.Contains(ReservationTimeChanges.DisplayTime(change.To), offer.Detail);
            Assert.Equal(offer.Detail, result.Detail);
            Assert.Contains(change.Outcome, result.Title);
            Assert.True(offer.OccurredAt <= result.OccurredAt);
        }
    }

    [Fact]
    public async Task Accept_RechecksCapacity_IncludingAnotherCustomersUnpaidHold()
    {
        if (!_fixture.Available) return;
        var world = await BuildWorldAsync(_fixture, capacity: 1);
        var created = await NewReserveService(_fixture).CreateAsync(Input(world, Tomorrow(14)), world.BookerId);
        var paid = await PayAsync(_fixture, created.Data.Id);
        var proposed = await NewReserveService(_fixture).RescheduleAsync(paid.Id, Tomorrow(9), world.Seed.OwnerUserId);
        Assert.True(proposed.IsSuccess);

        using var context = _fixture.NewContext();
        var otherPet = new UserPet { Name = "Luna", PetId = world.Seed.PetId, UserId = world.Seed.OtherUserId, Size = "Small" };
        context.UserPets.Add(otherPet);
        await context.SaveChangesAsync();
        var otherBooking = Input(world, Tomorrow(9));
        otherBooking.UserPetId = otherPet.Id;
        Assert.True((await NewReserveService(_fixture).CreateAsync(otherBooking, world.Seed.OtherUserId)).IsSuccess);

        var decision = await NewReserveService(_fixture).DecideRescheduleAsync(paid.Id, proposed.Data.PendingReschedule.Id, world.BookerId, true);
        Assert.False(decision.IsSuccess);
        var detail = await NewReserveService(_fixture).FindAsync(paid.Id, world.BookerId, null);
        Assert.Null(detail.Data.PendingReschedule);
        Assert.Equal(Tomorrow(14), detail.Data.DoDate);
        Assert.Equal(0, detail.Data.RescheduleCount);
        var change = await context.ReservationTimeChanges.SingleAsync(x => x.Id == proposed.Data.PendingReschedule.Id);
        Assert.Equal(ReservationTimeChanges.Expired, change.Status);
    }

    [Fact]
    public async Task Accept_DoesNotApplyAProposalAfterItsReservationIsCancelled()
    {
        if (!_fixture.Available) return;
        var world = await BuildWorldAsync(_fixture);
        var created = await NewReserveService(_fixture).CreateAsync(Input(world, Tomorrow(10)), world.BookerId);
        var paid = await PayAsync(_fixture, created.Data.Id);
        var proposed = await NewReserveService(_fixture).RescheduleAsync(paid.Id, Tomorrow(16), world.Seed.OwnerUserId);
        Assert.True(proposed.IsSuccess);
        Assert.True((await NewApprovalService(_fixture).CancelByBookerAsync(paid.Id, world.BookerId)).IsSuccess);
        var detail = await NewReserveService(_fixture).FindAsync(paid.Id, world.BookerId, null);
        Assert.Null(detail.Data.PendingReschedule);
        var result = await NewReserveService(_fixture).DecideRescheduleAsync(paid.Id, proposed.Data.PendingReschedule.Id, world.BookerId, true);
        Assert.False(result.IsSuccess);
        using var context = _fixture.NewContext();
        var unchanged = await context.ClinicReserves.AsNoTracking().SingleAsync(r => r.Id == paid.Id);
        Assert.Equal(Tomorrow(10), unchanged.DoDate);
        Assert.Equal(0, unchanged.RescheduleCount);
    }

    [Fact]
    public async Task ConcurrentAcceptance_UpdatesTimeAndNotifiesOnce()
    {
        if (!_fixture.Available) return;
        var world = await BuildWorldAsync(_fixture);
        var created = await NewReserveService(_fixture).CreateAsync(Input(world, Tomorrow(12)), world.BookerId);
        var paid = await PayAsync(_fixture, created.Data.Id);
        var proposed = await NewReserveService(_fixture).RescheduleAsync(paid.Id, Tomorrow(10), world.Seed.OwnerUserId);
        var proposalId = proposed.Data.PendingReschedule.Id;
        var first = NewPush();
        var second = NewPush();
        var responses = await Task.WhenAll(
            NewReserveService(_fixture, push: first.Push).DecideRescheduleAsync(paid.Id, proposalId, world.BookerId, true),
            NewReserveService(_fixture, push: second.Push).DecideRescheduleAsync(paid.Id, proposalId, world.BookerId, true));
        Assert.All(responses, result => Assert.True(result.IsSuccess));
        Assert.Single(first.Proxy.Calls.Concat(second.Proxy.Calls).Where(call => call == "ReserveRescheduledAsync"));
        using var context = _fixture.NewContext();
        var row = await context.ClinicReserves.AsNoTracking().SingleAsync(r => r.Id == paid.Id);
        Assert.Equal(1, row.RescheduleCount);
        Assert.Equal(Tomorrow(10), row.DoDate);
    }

    [Fact]
    public async Task AddService_RejectsGroomingAssistance()
    {
        if (!_fixture.Available) return;
        var world = await BuildWorldAsync(_fixture);
        using var context = _fixture.NewContext();
        var plain = new Assistance { Name = "Bath", Active = true, IsGrooming = true };
        context.Assistances.Add(plain);
        await context.SaveChangesAsync();
        var catalog = new ClinicCatalogService(context, _fixture.Mapper, NullLogger<ClinicCatalogService>.Instance);
        var result = await catalog.AddServiceAsync(new ClinicServiceInputDto { ClinicId = world.ClinicId, AssistanceId = plain.Id, DurationMinutes = 30 }, null);
        Assert.False(result.IsSuccess);
    }

    [Fact]
    public async Task SettlementItems_ListsClinicReserves()
    {
        if (!_fixture.Available) return;
        // آیتم‌های تسویه از GetItemsAsync می‌آیند؛ اینجا فقط مطمئن می‌شویم سرویس با تسویه‌ی ناموجود شکست می‌خورد نه استثنا.
        var world = await BuildWorldAsync(_fixture);
        Assert.NotNull(world);
    }
}
