using Application.Services.ReservationReviewSrv;
using Microsoft.EntityFrameworkCore;
using Xunit;
using static Application.Tests.Clinic.ClinicReserveTestKit;

namespace Application.Tests.Clinic;

public class ReservationDeadlineExtensionTests : IClassFixture<ClinicLocalDbFixture>
{
    private readonly ClinicLocalDbFixture _fixture;
    public ReservationDeadlineExtensionTests(ClinicLocalDbFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task RecoveryPreservesPaymentAndSchedule_ArchivesRefund_AndAllowsFutureRefund()
    {
        Assert.True(_fixture.Available, "LocalDB required");
        var world = await BuildWorldAsync(_fixture, capacity: 5);
        var created = (await NewReserveService(_fixture).CreateAsync(Input(world, Tomorrow(10)), world.BookerId)).Data;
        await PayAsync(_fixture, created.Id);
        using var context = _fixture.NewContext();
        var reserve = await context.ClinicReserves.SingleAsync(r => r.Id == created.Id);
        var appointment = reserve.DoDate;
        var payment = reserve.PaymentPrice;
        reserve.IsCancel = true;
        reserve.OwnerDecision = 4;
        reserve.OwnerApprovalDeadline = DateTime.Now.AddMinutes(-10);
        reserve.CancelDate = DateTime.Now;
        await context.SaveChangesAsync();
        var service = new ReservationRefundService(context);
        var key = "ClinicReserveRefund:" + reserve.Id;
        Assert.True(await service.QueueAsync("clinic", reserve.Id, world.BookerId, payment, key, "expired"));
        context.ChangeTracker.Clear();
        var result = await service.ExtendDeadlineAsync("clinic", reserve.Id,
            new ReservationDeadlineExtensionDto { Minutes = 1440, Reason = "provider needs more time" }, world.Seed.OtherUserId);
        Assert.True(result.IsSuccess);
        context.ChangeTracker.Clear();
        var restored = await context.ClinicReserves.SingleAsync(r => r.Id == reserve.Id);
        Assert.False(restored.IsCancel);
        Assert.Equal(1, restored.OwnerDecision);
        Assert.Equal(appointment, restored.DoDate);
        Assert.Equal(payment, restored.PaymentPrice);
        Assert.True(restored.OwnerApprovalDeadline > DateTime.Now.AddHours(23));
        var archived = await context.ReservationRefundRequests.SingleAsync(r => r.Kind == "clinic" && r.ReserveId == reserve.Id);
        Assert.Equal("withdrawn", archived.Status);
        Assert.False((await service.DecideAsync(archived.Id, world.Seed.OtherUserId, true, "stale approval")).IsSuccess);
        Assert.False(await context.Wallets.AnyAsync(w => w.Name == key));
        Assert.True(await service.QueueAsync("clinic", reserve.Id, world.BookerId, payment, key, "expired again"));
        Assert.Equal(2, await context.ReservationRefundRequests.CountAsync(r => r.Kind == "clinic" && r.ReserveId == reserve.Id));
        Assert.True(await context.ReservationTimeChanges.AnyAsync(c => c.ReserveId == reserve.Id && c.Kind == "clinic" && c.Status == ReservationRefundService.DeadlineExtended));
    }

    [Fact]
    public async Task CompletedRefundPreventsRecoveryWithoutChangingCancellation()
    {
        Assert.True(_fixture.Available, "LocalDB required");
        var world = await BuildWorldAsync(_fixture, capacity: 5);
        var created = (await NewReserveService(_fixture).CreateAsync(Input(world, Tomorrow(10)), world.BookerId)).Data;
        await PayAsync(_fixture, created.Id);
        using var context = _fixture.NewContext();
        var reserve = await context.ClinicReserves.SingleAsync(r => r.Id == created.Id);
        reserve.IsCancel = true;
        reserve.OwnerDecision = 4;
        await context.SaveChangesAsync();
        var service = new ReservationRefundService(context);
        var key = "ClinicReserveRefund:" + reserve.Id;
        Assert.True(await service.QueueAsync("clinic", reserve.Id, world.BookerId, reserve.PaymentPrice, key, "expired"));
        var refund = await context.ReservationRefundRequests.SingleAsync(r => r.SourceKey == key);
        Assert.True((await service.DecideAsync(refund.Id, world.Seed.OtherUserId, true, "approved")).IsSuccess);
        context.ChangeTracker.Clear();
        Assert.False((await service.ExtendDeadlineAsync("clinic", reserve.Id,
            new ReservationDeadlineExtensionDto { Minutes = 60, Reason = "late" }, world.Seed.OtherUserId)).IsSuccess);
        context.ChangeTracker.Clear();
        Assert.True((await context.ClinicReserves.SingleAsync(r => r.Id == reserve.Id)).IsCancel);
    }
}
