using Application.Services.ReservationReviewSrv;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Application.Tests.Clinic;

public class ReservationRefundApprovalTests : IClassFixture<ClinicLocalDbFixture>
{
    private readonly ClinicLocalDbFixture _fixture;
    public ReservationRefundApprovalTests(ClinicLocalDbFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task LegacyPendingLedgerMustNotBeMistakenForACompletedRefund()
    {
        Assert.True(_fixture.Available, "LocalDB required");
        var seed = _fixture.Seed();
        using var context = _fixture.NewContext();
        var key = "PendingLegacyRefund:" + Guid.NewGuid();
        context.Wallets.Add(new Entities.Entities.Wallet { Name = key, UserId = seed.OtherUserId,
            Amount = 500000, IsIncrease = true, Painding = true, CreateDate = DateTime.Now });
        await context.SaveChangesAsync();
        Assert.False(await new ReservationRefundService(context).QueueAsync("clinic", 54, seed.OtherUserId, 500000, key, "retry"));
        Assert.False(await context.ReservationRefundRequests.AnyAsync(r => r.SourceKey == key));
    }

    [Fact]
    public async Task PreviouslyCreditedLegacySourceCannotCreateASecondRefund()
    {
        Assert.True(_fixture.Available, "LocalDB required");
        var seed = _fixture.Seed();
        using var context = _fixture.NewContext();
        var key = "LegacyRefund:" + Guid.NewGuid();
        context.Wallets.Add(new Entities.Entities.Wallet { Name = key, UserId = seed.OtherUserId,
            Amount = 500000, IsIncrease = true, CreateDate = DateTime.Now });
        await context.SaveChangesAsync();
        Assert.True(await new ReservationRefundService(context).QueueAsync("clinic", 54, seed.OtherUserId, 500000, key, "retry"));
        Assert.False(await context.ReservationRefundRequests.AnyAsync(r => r.SourceKey == key));
        Assert.Single(await context.Wallets.Where(w => w.Name == key).ToListAsync());
    }

    [Fact]
    public async Task NotificationRetriesFailedCreation_AndAcknowledgesOnlySuccessfulNotice()
    {
        Assert.True(_fixture.Available, "LocalDB required");
        var seed = _fixture.Seed();
        using var context = _fixture.NewContext();
        var key = "NoticeRefund:" + Guid.NewGuid();
        var service = new ReservationRefundService(context);
        Assert.True(await service.QueueAsync("coach", 987, seed.OtherUserId, 500000, key, "overdue", DateTime.Now.AddDays(-1)));
        // Isolate the job from other pending requests in this shared test fixture.
        await context.ReservationRefundRequests.Where(r => r.SourceKey != key && r.NoticeNotifiedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.NoticeNotifiedAt, DateTime.Now));
        var notices = new NoticeStub();
        var job = new ReservationRefundNoticeJob(context, notices, Microsoft.Extensions.Logging.Abstractions.NullLogger<ReservationRefundNoticeJob>.Instance);
        await job.RunAsync();
        Assert.Null((await context.ReservationRefundRequests.SingleAsync(r => r.SourceKey == key)).NoticeNotifiedAt);
        notices.Succeed = true;
        await job.RunAsync();
        await job.RunAsync();
        Assert.Equal(2, notices.Calls.Count);
        Assert.Equal("ReservationRefund.Pending", notices.Calls[1].Label);
        Assert.Equal(notices.Calls[0].DeduplicationKey, notices.Calls[1].DeduplicationKey);
        Assert.Equal("/admin/coachreserve/detail-987", notices.Calls[1].Metadata["url"]);
        Assert.NotNull((await context.ReservationRefundRequests.SingleAsync(r => r.SourceKey == key)).NoticeNotifiedAt);
        Assert.False(await context.Wallets.AnyAsync(w => w.Name == key));
    }

    private sealed class NoticeStub : Application.Services.Setting.NoticeSrv.Iface.INoticeEventService
    {
        public bool Succeed { get; set; }
        public List<Application.Services.Setting.NoticeSrv.Dto.NoticeCreateDto> Calls { get; } = new();
        public Task<Application.Common.Dto.Result.BaseResultDto<Application.Services.Setting.NoticeSrv.Dto.NoticeDto>> CreateAsync(
            Application.Services.Setting.NoticeSrv.Dto.NoticeCreateDto dto)
        {
            Calls.Add(dto);
            return Task.FromResult(new Application.Common.Dto.Result.BaseResultDto<Application.Services.Setting.NoticeSrv.Dto.NoticeDto>(Succeed,
                (Application.Services.Setting.NoticeSrv.Dto.NoticeDto)null!));
        }
    }

    [Fact]
    public async Task PendingDoesNotCredit_ApprovalCreditsExactlyOnce_AndKeepsAudit()
    {
        Assert.True(_fixture.Available, "LocalDB required");
        var seed = _fixture.Seed();
        using var context = _fixture.NewContext();
        var service = new ReservationRefundService(context);
        var key = "RefundTest:" + Guid.NewGuid();
        Assert.True(await service.QueueAsync("clinic", 54, seed.OtherUserId, 500000, key, "expired", DateTime.Now.AddDays(-1)));
        Assert.True(await service.QueueAsync("clinic", 54, seed.OtherUserId, 500000, key, "retry"));
        Assert.Empty(await context.Wallets.Where(w => w.Name == key).ToListAsync());
        var request = await context.ReservationRefundRequests.SingleAsync(r => r.SourceKey == key);
        Assert.Equal("pending", request.Status);
        Assert.True((await service.DecideAsync(request.Id, seed.OwnerUserId, true, "checked")).IsSuccess);
        Assert.True((await service.DecideAsync(request.Id, seed.OwnerUserId, true, "retry")).IsSuccess);
        Assert.False((await service.DecideAsync(request.Id, seed.OwnerUserId, false, "reverse")).IsSuccess);
        using var verify = _fixture.NewContext();
        var wallet = await verify.Wallets.SingleAsync(w => w.Name == key);
        Assert.False(wallet.Painding);
        Assert.True(wallet.IsIncrease);
        Assert.Equal(500000, wallet.Amount);
        var decided = await verify.ReservationRefundRequests.SingleAsync(r => r.Id == request.Id);
        Assert.Equal("approved", decided.Status);
        Assert.Equal(wallet.Id, decided.WalletId);
        Assert.Equal(seed.OwnerUserId, decided.DecidedByUserId);
    }

    [Fact]
    public async Task RejectionRequiresReason_ThenCannotBeApproved()
    {
        Assert.True(_fixture.Available, "LocalDB required");
        var seed = _fixture.Seed();
        using var context = _fixture.NewContext();
        var service = new ReservationRefundService(context);
        var key = "RefundTest:" + Guid.NewGuid();
        Assert.True(await service.QueueAsync("school", 2, seed.OtherUserId, 100, key, "cancel"));
        var id = await context.ReservationRefundRequests.Where(r => r.SourceKey == key).Select(r => r.Id).SingleAsync();
        Assert.False((await service.DecideAsync(id, seed.OwnerUserId, false, " ")).IsSuccess);
        Assert.True((await service.DecideAsync(id, seed.OwnerUserId, false, "retained per contract")).IsSuccess);
        Assert.False((await service.DecideAsync(id, seed.OwnerUserId, true, null)).IsSuccess);
        Assert.Empty(await context.Wallets.Where(w => w.Name == key).ToListAsync());
    }

    [Fact]
    public async Task ConcurrentApprovals_UseSeparateContexts_AndCreditOnlyOnce()
    {
        Assert.True(_fixture.Available, "LocalDB required");
        var seed = _fixture.Seed();
        var key = "ConcurrentRefund:" + Guid.NewGuid();
        long id;
        using (var setup = _fixture.NewContext())
        {
            Assert.True(await new ReservationRefundService(setup).QueueAsync("clinic", 73, seed.OtherUserId, 120000, key, "cancel"));
            id = await setup.ReservationRefundRequests.Where(r => r.SourceKey == key).Select(r => r.Id).SingleAsync();
        }
        using var first = _fixture.NewContext();
        using var second = _fixture.NewContext();
        var approvals = await Task.WhenAll(
            new ReservationRefundService(first).DecideAsync(id, seed.OwnerUserId, true, "first review"),
            new ReservationRefundService(second).DecideAsync(id, seed.OwnerUserId, true, "concurrent review"));
        Assert.All(approvals, result => Assert.True(result.IsSuccess));
        using var verify = _fixture.NewContext();
        var credit = Assert.Single(await verify.Wallets.Where(w => w.Name == key).ToListAsync());
        Assert.Equal(120000, credit.Amount);
        Assert.Equal(credit.Id, (await verify.ReservationRefundRequests.SingleAsync(r => r.Id == id)).WalletId);
    }

    [Fact]
    public async Task MultiplePackageApprovals_PreserveWalletFundedBookingDebit_WithoutUniqueReferenceCollision()
    {
        Assert.True(_fixture.Available, "LocalDB required");
        var world = await ClinicReserveTestKit.BuildWorldAsync(_fixture);
        var created = (await ClinicReserveTestKit.NewReserveService(_fixture).CreateAsync(
            ClinicReserveTestKit.Input(world, ClinicReserveTestKit.Tomorrow(10)), world.BookerId)).Data;
        await ClinicReserveTestKit.PayAsync(_fixture, created.Id);
        using var context = _fixture.NewContext();
        context.Wallets.Add(new Entities.Entities.Wallet { Name = "booking debit", UserId = world.BookerId,
            ClinicReserveId = created.Id, Amount = 200000, IsIncrease = false, CreateDate = DateTime.Now });
        var removedItems = Enumerable.Range(0, 2).Select(index => new Entities.Entities.ClinicField.ClinicReserveItem
        {
            ClinicReserveId = created.Id, ClinicServiceId = world.ServiceId, ClinicServicePackageId = world.PackageId,
            PackageName = "removed " + index, PackagePrice = 50000, OnlineAmount = 50000, Status = 3, CreateDate = DateTime.Now
        }).ToArray();
        context.ClinicReserveItems.AddRange(removedItems);
        await context.SaveChangesAsync();
        var service = new ReservationRefundService(context);
        var keys = removedItems.Select(item => "ClinicPackageRefund:" + item.Id).ToArray();
        foreach (var key in keys)
            Assert.True(await service.QueueAsync("clinic", created.Id, world.BookerId, 50000, key, "package removal"));
        var ids = await context.ReservationRefundRequests.Where(r => keys.Contains(r.SourceKey)).Select(r => r.Id).ToListAsync();
        Assert.Equal(2, ids.Count);
        foreach (var requestId in ids)
            Assert.True((await service.DecideAsync(requestId, world.Seed.OwnerUserId, true, "approved")).IsSuccess);
        using var verify = _fixture.NewContext();
        var credits = await verify.Wallets.Where(w => keys.Contains(w.Name)).ToListAsync();
        Assert.Equal(2, credits.Count);
        Assert.All(credits, credit => { Assert.True(credit.IsIncrease); Assert.Null(credit.ClinicReserveId); });
        var debit = await verify.Wallets.SingleAsync(w => w.ClinicReserveId == created.Id);
        Assert.False(debit.IsIncrease);
        Assert.Equal(200000, debit.Amount);
        var itemIds = removedItems.Select(item => item.Id).ToArray();
        Assert.Equal(2, await verify.ClinicReserveItems.CountAsync(item => itemIds.Contains(item.Id) && item.RefundDate != null));
    }
}
