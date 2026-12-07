using Application.Common.Enumerable.Code;
using Application.Services.ReservationCancellationSrv;
using Application.Services.ReservationReviewSrv;
using Entities.Entities;
using Microsoft.EntityFrameworkCore;
using Xunit;
using static Application.Tests.Clinic.ClinicReserveTestKit;

namespace Application.Tests.Clinic;

public class ReservationNoShowTests(ClinicLocalDbFixture fixture) : IClassFixture<ClinicLocalDbFixture>
{
    [Theory]
    [InlineData(false, false, true)]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    public async Task NoShowKeepsPaymentAndClosesTheReservationSilently(bool future, bool pendingRefund, bool allowed)
    {
        Assert.True(fixture.Available, "LocalDB required");
        var world = await BuildWorldAsync(fixture);
        var created = await NewReserveService(fixture).CreateAsync(Input(world, Tomorrow(13)), world.BookerId);
        Assert.True(created.IsSuccess);
        var reserve = await PayAsync(fixture, created.Data.Id);
        Assert.True((await NewApprovalService(fixture).ApproveAsync(reserve.Id, world.Seed.OwnerUserId)).IsSuccess);

        using var db = fixture.NewContext();
        if (!future)
        {
            var start = DateTime.UtcNow.AddDays(-1);
            await db.ClinicReserves.Where(r => r.Id == reserve.Id).ExecuteUpdateAsync(s => s
                .SetProperty(r => r.DoDate, start).SetProperty(r => r.EndDate, start.AddHours(1)));
        }
        var request = new ReservationCancellationRequest
        {
            Kind = "clinic", ReserveId = reserve.Id, SourceVenueId = world.ClinicId,
            ProviderUserId = world.Seed.OwnerUserId, Reason = "درخواست مرکز", CreatedAt = DateTime.Now
        };
        db.ReservationCancellationRequests.Add(request);
        await db.SaveChangesAsync();
        if (pendingRefund)
            Assert.True(await new ReservationRefundService(db).QueueAsync("clinic", reserve.Id, world.BookerId, 100,
                $"ClinicPackageRefund:{reserve.Id}:1", "بازپرداخت بسته"));

        var priorWalletCount = await db.Wallets.CountAsync(w => w.UserId == world.BookerId);
        var priorPushCount = await db.PushNotifications.CountAsync();
        var priorSmsCount = await db.Smses.CountAsync();
        var service = new ReservationCancellationService(db, null!, null!, null!, null!, null!, null!, null!);
        var result = await service.CancelForNoShowAsync("clinic", reserve.Id, world.Seed.OtherUserId, "مشتری مراجعه نکرد", default);
        Assert.Equal(allowed, result.IsSuccess);
        if (allowed)
            Assert.True((await service.CancelForNoShowAsync("clinic", reserve.Id, world.Seed.OtherUserId, "تلاش مجدد", default)).IsSuccess);

        var stored = await db.ClinicReserves.AsNoTracking().SingleAsync(r => r.Id == reserve.Id);
        Assert.Equal(allowed, stored.IsCancel);
        Assert.Equal(reserve.PaymentPrice, stored.PaymentPrice);
        Assert.Equal(priorWalletCount, await db.Wallets.CountAsync(w => w.UserId == world.BookerId));
        Assert.Equal(priorPushCount, await db.PushNotifications.CountAsync());
        Assert.Equal(priorSmsCount, await db.Smses.CountAsync());
        Assert.Equal(pendingRefund ? 1 : 0, await db.ReservationRefundRequests.CountAsync(r => r.Kind == "clinic" && r.ReserveId == reserve.Id));
        var decision = await db.Set<ReservationNoShow>().SingleOrDefaultAsync(r => r.Kind == "clinic" && r.ReserveId == reserve.Id);
        var cancellation = await db.ReservationCancellationRequests.AsNoTracking().SingleAsync(r => r.Id == request.Id);
        Assert.Equal(allowed ? "cancelled" : "pending", cancellation.Status);
        if (allowed)
        {
            Assert.NotNull(decision);
            Assert.Equal(world.Seed.OtherUserId, decision.AdminUserId);
            Assert.Equal("مشتری مراجعه نکرد", decision.Reason);
            Assert.Equal(stored.PaymentPrice, decision.RetainedAmount);
            Assert.Equal(decision.RetainedAmount, stored.SiteShare);
            Assert.Equal(0d, stored.ProviderShare);
        }
        else Assert.Null(decision);
    }
}
