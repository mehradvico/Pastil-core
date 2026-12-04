using Application.Common.Enumerable.Code;
using Application.Common.Enumerable.Message;
using Application.Services.ClinicSrvs.ClinicReserveItemSrv;
using Application.Services.ClinicSrvs.ClinicReserveSrv;
using Application.Services.ReservationTransferSrv;
using Entities.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using System.Text.Json;
using Xunit;
using static Application.Tests.Clinic.ClinicReserveTestKit;

namespace Application.Tests.Clinic;

public class ReservationTransferApprovalTests(ClinicLocalDbFixture fixture) : IClassFixture<ClinicLocalDbFixture>
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ApprovedClinicReservationNeedsANewDecisionFromItsDestinationOwner(bool destinationHasWorkingHours)
    {
        Assert.True(fixture.Available, "LocalDB required");
        var original = await BuildWorldAsync(fixture);
        var destination = await BuildWorldAsync(fixture);
        var input = Input(original, Tomorrow(13));
        var created = await NewReserveService(fixture).CreateAsync(input, original.BookerId);
        Assert.True(created.IsSuccess);
        var reserve = await PayAsync(fixture, created.Data.Id);
        Assert.True((await NewApprovalService(fixture).ApproveAsync(reserve.Id, original.Seed.OwnerUserId)).IsSuccess);

        using var db = fixture.NewContext();
        var service = await db.ClinicServices.SingleAsync(s => s.Id == destination.ServiceId);
        service.AssistanceId = original.AssistanceId;
        var pushLabel = nameof(PushTypeEnum.PushReservationTransferred);
        if (!await db.PushPatterns.AnyAsync(p => p.PushType.Label == pushLabel))
        {
            var type = await db.PushTypes.FirstOrDefaultAsync(t => t.Label == pushLabel) ?? new PushType { Label = pushLabel, Name = pushLabel };
            db.PushPatterns.Add(new PushPattern { PushType = type, IsActive = true });
        }
        var smsLabel = nameof(MessageTypeEnum.ServiceReserveForProvider);
        if (!await db.SmsSettings.AnyAsync(s => s.SmsType.Label == smsLabel))
        {
            var type = await db.MessageTypes.FirstOrDefaultAsync(t => t.Label == smsLabel) ?? new MessageType { Label = smsLabel, Name = smsLabel };
            db.SmsSettings.Add(new SmsSetting { SmsType = type, SmsNumberId = 1 });
        }
        await db.SaveChangesAsync();
        if (!destinationHasWorkingHours)
        {
            await db.ClinicTimes.Where(t => t.ClinicId == destination.ClinicId).ExecuteUpdateAsync(s => s.SetProperty(t => t.Active, false));
            var customerReservation = await NewReserveService(fixture).CreateAsync(Input(destination, Tomorrow(15)), destination.BookerId);
            Assert.False(customerReservation.IsSuccess);
        }

        var clinic = new ClinicReserveService(db, null, null, null, null, null, NullLogger<ClinicReserveService>.Instance);
        var transfers = new ReservationTransferService(db, clinic, null, null, null, NullLogger<ReservationTransferService>.Instance);
        var change = new ReservationTransferInput { VenueId = destination.ClinicId, PackageIds = new() { destination.PackageId },
            Start = Tomorrow(15), Reason = "تغییر مرکز" };
        var preview = await transfers.PreviewAsync("clinic", reserve.Id, change, default);
        Assert.True(preview.IsSuccess);
        change.PreviewToken = preview.Data.PreviewToken;
        var before = DateTime.Now;
        Assert.True((await transfers.CommitAsync("clinic", reserve.Id, change, original.Seed.OtherUserId, default)).IsSuccess);

        var moved = await db.ClinicReserves.AsNoTracking().Include(r => r.Items).SingleAsync(r => r.Id == reserve.Id);
        Assert.Equal(destination.ClinicId, moved.ClinicId);
        Assert.Equal(change.Start, moved.DoDate);
        if (!destinationHasWorkingHours) Assert.Null(moved.ClinicTimeId);
        Assert.Equal((int)ClinicReserveOwnerDecisionEnum.Pending, moved.OwnerDecision);
        Assert.Null(moved.OwnerDecisionDate);
        Assert.Null(moved.OwnerDecisionReason);
        Assert.InRange(moved.OwnerApprovalDeadline!.Value, ClinicReserveRules.Deadline(before, moved.DoDate), ClinicReserveRules.Deadline(DateTime.Now, moved.DoDate));
        Assert.Equal((int)ClinicReserveItemStatusEnum.Pending, Assert.Single(moved.Items).Status);
        var audit = await db.ReservationTransfers.SingleAsync(t => t.Kind == "clinic" && t.ReserveId == reserve.Id);
        using var source = JsonDocument.Parse(audit.SourceJson);
        using var target = JsonDocument.Parse(audit.DestinationJson);
        Assert.Equal((int)ClinicReserveOwnerDecisionEnum.Approved, source.RootElement.GetProperty("OwnerDecision").GetInt32());
        Assert.Equal((int)ClinicReserveOwnerDecisionEnum.Pending, target.RootElement.GetProperty("OwnerDecision").GetInt32());
        Assert.False((await NewApprovalService(fixture).ApproveAsync(reserve.Id, original.Seed.OwnerUserId)).IsSuccess);
        Assert.True((await NewApprovalService(fixture).ApproveAsync(reserve.Id, destination.Seed.OwnerUserId)).IsSuccess);
        Assert.Equal((int)ClinicReserveOwnerDecisionEnum.Approved,
            await db.ClinicReserves.AsNoTracking().Where(r => r.Id == reserve.Id).Select(r => r.OwnerDecision).SingleAsync());
    }
}
