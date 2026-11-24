using Application.Common.Interface;
using Application.Services.Dto;
using Application.Services.CommonSrv.PushNotificationSrv.Iface;
using Application.Services.Order.RebateSrv.Iface;
using Application.Services.ProductSrvs.WalletSrv.Dto;
using Application.Services.ProductSrvs.WalletSrv.IFace;
using Application.Services.SchoolSrvs.SchoolCourseSrv;
using Application.Services.SchoolSrvs.SchoolReserveSrv;
using Application.Services.SchoolSrvs.SchoolReserveSrv.Dto;
using Application.Services.TripSrv.TripSrv.Iface;
using Entities.Entities;
using Entities.Entities.SchoolField;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Application.Tests.Coach;

/// <summary>ثبت‌نام مدرسه: جای نگه‌داشته‌شده‌ی پرداخت‌نشده، برگشت وجه لغو، و دسترسی به فایل درس.</summary>
public class SchoolReserveFixTests : IClassFixture<CoachLocalDbFixture>
{
    private readonly CoachLocalDbFixture _fixture;

    public SchoolReserveFixTests(CoachLocalDbFixture fixture) => _fixture = fixture;

    private sealed class Wallets
    {
        public readonly List<WalletDto> Credits = new();
    }

    private SchoolReserveService NewService(long userId, bool admin, Wallets wallets)
    {
        var serviceContext = _fixture.NewContext();
        var user = new CurrentUserDto { UserId = userId, RoleEnum = admin ? "Admin" : "User" };
        var currentUser = FakeProxy<ICurrentUserHelper>.Create((m, _) => m.Name == "get_CurrentUser" ? user : null).Instance;
        var walletFake = FakeProxy<IWalletService>.Create((m, args) =>
        {
            if (m.Name != nameof(IWalletService.InsertAsyncDto))
                return null;
            var dto = (WalletDto)args![0]!;
            wallets.Credits.Add(dto);
            // مثل WalletService واقعی روی همان DbContext (و همان تراکنش) سرویس می‌نویسد
            serviceContext.Wallets.Add(new Wallet { Name = dto.Name, Amount = dto.Amount, IsIncrease = dto.IsIncrease, UserId = dto.UserId, CreateDate = DateTime.Now });
            serviceContext.SaveChanges();
            return Task.FromResult(new Application.Common.Dto.Result.BaseResultDto<WalletDto>(true, dto));
        }).Instance;
        return new SchoolReserveService(serviceContext, _fixture.Mapper, currentUser,
            FakeProxy<IPushNotificationService>.Create().Instance, FakeProxy<IRebateService>.Create().Instance, walletFake,
            NullLogger<SchoolReserveService>.Instance, FakeProxy<ITripService>.Create().Instance,
            FakeProxy<Application.Services.PastilClubSrvs.PointEventSrv.Iface.IClubPointIntegrationService>.Create().Instance);
    }

    private async Task<(CoachLocalDbFixture.SeedData Seed, long CourseId, long ProviderId)> BuildCourseAsync(int? capacity)
    {
        var seed = _fixture.Seed();
        using var context = _fixture.NewContext();

        var school = new School { Name = "School", ProviderId = seed.ProviderId, Active = true, StateId = seed.StateId, CityId = seed.CityId, AddressValue = "a" };
        context.Schools.Add(school);
        await context.SaveChangesAsync();
        var course = new SchoolCourse { Name = "Course", SchoolId = school.Id, CourseTypeId = 1, Price = 100_000, Capacity = capacity, Active = true };
        context.SchoolCourses.Add(course);
        await context.SaveChangesAsync();
        return (seed, course.Id, seed.ProviderId);
    }

    private async Task<long> AddPetAsync(long userId, long petId)
    {
        using var context = _fixture.NewContext();
        var pet = new UserPet { Name = "P" + Guid.NewGuid().ToString("N")[..4], PetId = petId, UserId = userId, Size = "Small" };
        context.UserPets.Add(pet);
        await context.SaveChangesAsync();
        return pet.Id;
    }

    private async Task<long> AddReserveAsync(long courseId, long bookerId, long petId, bool paid, DateTime created, double price = 100_000)
    {
        using var context = _fixture.NewContext();
        var reserve = new SchoolReserve
        {
            ReserveCode = "R" + Guid.NewGuid().ToString("N")[..10], SchoolCourseId = courseId, BookerId = bookerId, UserPetId = petId,
            Price = price, PaymentPrice = price, IsReserved = paid, CreateDate = created,
            StatusId = paid ? (int)Application.Common.Enumerable.Code.SchoolReserveStatusEnum.Paid : (int)Application.Common.Enumerable.Code.SchoolReserveStatusEnum.Registered,
            SiteShare = paid ? 10_000 : 0, ProviderShare = paid ? 90_000 : 0,
        };
        context.SchoolReserves.Add(reserve);
        await context.SaveChangesAsync();
        return reserve.Id;
    }

    [Fact]
    public async Task UnpaidEnrollment_HoldsASeatOnlyBriefly()
    {
        if (!_fixture.Available) return;
        var (seed, courseId, _) = await BuildCourseAsync(capacity: 1);
        var pet1 = await AddPetAsync(seed.OwnerUserId, seed.PetId);
        var pet2 = await AddPetAsync(seed.OtherUserId, seed.PetId);
        var service = NewService(seed.OtherUserId, false, new Wallets());

        // ثبت‌نام پرداخت‌نشده‌ی کهنه (۳۰ دقیقه پیش) جایی نگه نمی‌دارد
        await AddReserveAsync(courseId, seed.OwnerUserId, pet1, paid: false, DateTime.Now.AddMinutes(-30));
        Assert.Equal(1, await service.GetRemainingCapacityAsync(courseId));
        var enrolled = await service.InsertAsyncDto(new SchoolReserveDto { SchoolCourseId = courseId, UserPetId = pet2, BookerId = seed.OtherUserId });
        Assert.True(enrolled.IsSuccess);

        // ثبت‌نام تازه‌ی پرداخت‌نشده جا نگه می‌دارد؛ نفر بعد پر می‌بیند
        Assert.Equal(0, await service.GetRemainingCapacityAsync(courseId));
        var third = _fixture.Seed();
        var pet3 = await AddPetAsync(third.OwnerUserId, third.PetId);
        var blocked = await NewService(third.OwnerUserId, false, new Wallets())
            .InsertAsyncDto(new SchoolReserveDto { SchoolCourseId = courseId, UserPetId = pet3, BookerId = third.OwnerUserId });
        Assert.False(blocked.IsSuccess);
    }

    [Fact]
    public async Task Cancel_QueuesPaidAmountOnce_WithoutWalletCredit_AndZeroesUnsettledShares()
    {
        if (!_fixture.Available) return;
        var (seed, courseId, _) = await BuildCourseAsync(capacity: null);
        var pet = await AddPetAsync(seed.OwnerUserId, seed.PetId);
        var reserveId = await AddReserveAsync(courseId, seed.OwnerUserId, pet, paid: true, DateTime.Now);
        var wallets = new Wallets();
        var service = NewService(seed.OwnerUserId, false, wallets);

        // دلیل لازم است
        Assert.False((await service.UpdateCancelDto(new SchoolReserveCancelDto { Id = reserveId, IsCancel = true })).IsSuccess);
        Assert.Empty(wallets.Credits);

        var cancelled = await service.UpdateCancelDto(new SchoolReserveCancelDto { Id = reserveId, IsCancel = true, CancelDetail = "x" });
        Assert.True(cancelled.IsSuccess);
        Assert.Empty(wallets.Credits);
        using var context = _fixture.NewContext();
        var credit = Assert.Single(await context.ReservationRefundRequests.Where(r => r.Kind == "school" && r.ReserveId == reserveId).ToListAsync());
        Assert.Equal(100_000, credit.Amount);
        Assert.Equal("pending", credit.Status);
        Assert.Null(credit.WalletId);
        Assert.Equal($"SchoolReserveRefund:{reserveId}", credit.SourceKey);
        Assert.False(await context.Wallets.AnyAsync(w => w.Name == credit.SourceKey));

        var row = await context.SchoolReserves.AsNoTracking().FirstAsync(r => r.Id == reserveId);
        Assert.True(row.IsCancel);
        Assert.Equal(0, row.SiteShare);
        Assert.Equal(0, row.ProviderShare);

        // لغو دوباره پولی برنمی‌گرداند
        Assert.False((await NewService(seed.OwnerUserId, false, wallets).UpdateCancelDto(new SchoolReserveCancelDto { Id = reserveId, IsCancel = true, CancelDetail = "x" })).IsSuccess);
        Assert.Empty(wallets.Credits);
        Assert.Equal(1, await context.ReservationRefundRequests.CountAsync(r => r.Kind == "school" && r.ReserveId == reserveId));
    }

    [Fact]
    public async Task Cancel_UsesTheConfirmedIndividualStartForEligibilityAndRefundPercentage()
    {
        Assert.True(_fixture.Available, "LocalDB required");
        var (seed, courseId, _) = await BuildCourseAsync(capacity: null);
        var pet = await AddPetAsync(seed.OwnerUserId, seed.PetId);
        var futureId = await AddReserveAsync(courseId, seed.OwnerUserId, pet, paid: true, DateTime.Now);
        var secondPet = await AddPetAsync(seed.OwnerUserId, seed.PetId);
        var pastId = await AddReserveAsync(courseId, seed.OwnerUserId, secondPet, paid: true, DateTime.Now);
        var confirmedStart = DateTime.Today.AddDays(3).AddHours(10);
        using var db = _fixture.NewContext();
        await db.SchoolCourses.Where(c => c.Id == courseId)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.FullRefundHoursBeforeStart, 96).SetProperty(c => c.LateCancelRefundPercent, 40));
        db.SchoolCourseSessions.Add(new SchoolCourseSession { SchoolCourseId = courseId, SessionDate = DateTime.Today.AddDays(-2),
            StartTime = "10:00", EndTime = "11:00", Active = true });
        await db.SaveChangesAsync();
        await db.SchoolReserves.Where(r => r.Id == futureId).ExecuteUpdateAsync(s => s.SetProperty(r => r.ScheduledAt, confirmedStart));
        await db.SchoolReserves.Where(r => r.Id == pastId).ExecuteUpdateAsync(s => s.SetProperty(r => r.ScheduledAt, DateTime.Today.AddDays(-1)));

        var service = NewService(seed.OwnerUserId, false, new Wallets());
        Assert.True((await service.UpdateCancelDto(new SchoolReserveCancelDto { Id = futureId, IsCancel = true, CancelDetail = "x" })).IsSuccess);
        var refund = await db.ReservationRefundRequests.SingleAsync(x => x.Kind == "school" && x.ReserveId == futureId);
        Assert.Equal(40_000, refund.Amount);
        Assert.Equal(confirmedStart, refund.DueAt);
        Assert.False((await service.UpdateCancelDto(new SchoolReserveCancelDto { Id = pastId, IsCancel = true, CancelDetail = "x" })).IsSuccess);
    }

    [Fact]
    public async Task Started_BlocksCustomerCancel_AdminCanStillCancel_AndCanComplete()
    {
        if (!_fixture.Available) return;
        var (seed, courseId, _) = await BuildCourseAsync(capacity: null);
        var pet = await AddPetAsync(seed.OwnerUserId, seed.PetId);
        var pet2 = await AddPetAsync(seed.OwnerUserId, seed.PetId);
        var reserveId = await AddReserveAsync(courseId, seed.OwnerUserId, pet, paid: true, DateTime.Now);
        var secondId = await AddReserveAsync(courseId, seed.OwnerUserId, pet2, paid: true, DateTime.Now);
        long schoolId;
        using (var context = _fixture.NewContext())
            schoolId = await context.SchoolCourses.Where(c => c.Id == courseId).Select(c => c.SchoolId).FirstAsync();
        var wallets = new Wallets();

        // مدرسه‌ی دیگر نمی‌تواند شروع کند
        Assert.False((await NewService(seed.OwnerUserId, false, wallets).StartByProviderAsync(reserveId, schoolId + 1000)).IsSuccess);
        Assert.True((await NewService(seed.OwnerUserId, false, wallets).StartByProviderAsync(reserveId, schoolId)).IsSuccess);
        Assert.False((await NewService(seed.OwnerUserId, false, wallets).StartByProviderAsync(reserveId, schoolId)).IsSuccess);

        var denied = await NewService(seed.OwnerUserId, false, wallets).UpdateCancelDto(new SchoolReserveCancelDto { Id = reserveId, IsCancel = true, CancelDetail = "late" });
        Assert.False(denied.IsSuccess);
        Assert.Empty(wallets.Credits);

        Assert.True((await NewService(seed.OwnerUserId, true, wallets).UpdateCancelDto(new SchoolReserveCancelDto { Id = reserveId, IsCancel = true, CancelDetail = "ops" })).IsSuccess);
        Assert.Empty(wallets.Credits);
        using (var verify = _fixture.NewContext())
            Assert.True(await verify.ReservationRefundRequests.AnyAsync(r => r.Kind == "school" && r.ReserveId == reserveId && r.Status == "pending"));

        Assert.True((await NewService(seed.OwnerUserId, false, wallets).StartByProviderAsync(secondId, schoolId)).IsSuccess);
        Assert.True((await NewService(seed.OwnerUserId, false, wallets).CompleteByProviderAsync(secondId, schoolId)).IsSuccess);
    }

    [Fact]
    public async Task Cancel_AfterSettlement_KeepsShares_AndStrangerCannotCancel()
    {
        if (!_fixture.Available) return;
        var (seed, courseId, _) = await BuildCourseAsync(capacity: null);
        var pet = await AddPetAsync(seed.OwnerUserId, seed.PetId);
        var reserveId = await AddReserveAsync(courseId, seed.OwnerUserId, pet, paid: true, DateTime.Now);
        using (var ctx = _fixture.NewContext())
            await ctx.SchoolReserves.Where(r => r.Id == reserveId).ExecuteUpdateAsync(s => s.SetProperty(r => r.Permitted, true));

        var wallets = new Wallets();
        Assert.False((await NewService(seed.OtherUserId, false, wallets).UpdateCancelDto(new SchoolReserveCancelDto { Id = reserveId, IsCancel = true, CancelDetail = "x" })).IsSuccess);
        Assert.Empty(wallets.Credits);

        Assert.True((await NewService(seed.OwnerUserId, false, wallets).UpdateCancelDto(new SchoolReserveCancelDto { Id = reserveId, IsCancel = true, CancelDetail = "x" })).IsSuccess);
        using var context = _fixture.NewContext();
        var row = await context.SchoolReserves.AsNoTracking().FirstAsync(r => r.Id == reserveId);
        Assert.Equal(90_000, row.ProviderShare); // قبلاً به نماینده پرداخت شده؛ برای پیگیری مالی می‌ماند
    }

    [Fact]
    public async Task LessonFile_IsReadableOnlyByPayingStudentOwnerOrAdmin()
    {
        if (!_fixture.Available) return;
        var (seed, courseId, providerId) = await BuildCourseAsync(capacity: null);
        long fileId;
        using (var ctx = _fixture.NewContext())
        {
            var file = new Entities.Entities.File { Name = "f", Url = "u", OrginalName = "f.mp4", Extension = ".mp4", ContentType = "video/mp4", CreateDate = DateTime.Now };
            ctx.Files.Add(file);
            await ctx.SaveChangesAsync();
            fileId = file.Id;
            ctx.SchoolCourseVideos.Add(new SchoolCourseVideo { Name = "v", SchoolCourseId = courseId, FileId = fileId, Active = true });
            await ctx.SaveChangesAsync();
        }
        var paying = _fixture.Seed();
        var unpaid = _fixture.Seed();
        var payingPet = await AddPetAsync(paying.OwnerUserId, paying.PetId);
        var unpaidPet = await AddPetAsync(unpaid.OwnerUserId, unpaid.PetId);
        await AddReserveAsync(courseId, paying.OwnerUserId, payingPet, paid: true, DateTime.Now);
        await AddReserveAsync(courseId, unpaid.OwnerUserId, unpaidPet, paid: false, DateTime.Now);

        var courses = new SchoolCourseService(_fixture.NewContext(), _fixture.Mapper);
        Assert.True(await courses.CanReadLessonFileAsync(fileId, paying.OwnerUserId, false));
        Assert.False(await courses.CanReadLessonFileAsync(fileId, unpaid.OwnerUserId, false));
        Assert.False(await courses.CanReadLessonFileAsync(fileId, seed.OtherUserId, false));
        Assert.True(await courses.CanReadLessonFileAsync(fileId, seed.OwnerUserId, false));
        Assert.True(await courses.CanReadLessonFileAsync(fileId, seed.OtherUserId, true));
        Assert.True(await courses.CanReadLessonFileAsync(fileId + 12345, seed.OtherUserId, false)); // فایل غیردرسی
    }
}
