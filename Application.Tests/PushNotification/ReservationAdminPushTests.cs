using Application.Common.Enumerable;
using Application.Common.Enumerable.Code;
using Application.Common.Interface;
using Application.Services.ClinicSrvs;
using Application.Services.CoachSrvs;
using Application.Services.CommonSrv.PushNotificationSrv;
using Application.Services.CommonSrv.PushNotificationSrv.Iface;
using Application.Services.CommonSrv.PushSubscriptionSrv.Dto;
using Application.Common.PostCommit;
using Application.Services.GroomerSrvs;
using Application.Services.Order.RebateSrv.Iface;
using Application.Services.PastilClubSrvs.PointEventSrv.Iface;
using Application.Services.ProductSrvs.WalletSrv.IFace;
using Application.Services.SchoolSrvs.SchoolReserveSrv;
using Application.Services.Setting.MessageSenderSrv.Iface;
using Application.Common.Enumerable.Message;
using Application.Services.Setting.NoticeSrv.Iface;
using Application.Services.Setting.NoticeSrv.Dto;
using Application.Common.Dto.Result;
using Application.Services.TripSrv.TripSrv.Iface;
using Application.Tests.Coach;
using Entities.Entities;
using Entities.Entities.ClinicField;
using Entities.Entities.CoachField;
using Entities.Entities.GroomerField;
using Entities.Entities.SchoolField;
using Entities.Entities.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Persistence.Context;
using Xunit;

namespace Application.Tests.PushNotification;

public class ReservationAdminPushTests : IClassFixture<CoachLocalDbFixture>
{
    private readonly CoachLocalDbFixture _db;
    public ReservationAdminPushTests(CoachLocalDbFixture db) => _db = db;

    private async Task<(DataBaseContext Context, CoachLocalDbFixture.SeedData Seed, long[] AdminIds)> PrepareAsync()
    {
        Assert.True(_db.Available, "LocalDB is required to exercise admin recipient selection and reservation persistence.");
        var seed = _db.Seed();
        var context = _db.NewContext();
        await context.Users.Where(u => u.RoleId == (long)RoleEnum.Admin)
            .ExecuteUpdateAsync(s => s.SetProperty(u => u.Locked, true));
        User Admin(bool locked = false, bool deleted = false) => new()
        {
            FirstName = "ادمین", LastName = "تست", Mobile = "091" + Random.Shared.NextInt64(10_000_000, 100_000_000),
            RoleId = (long)RoleEnum.Admin, Locked = locked, Deleted = deleted
        };
        var first = Admin();
        var second = Admin();
        context.Users.AddRange(first, second, Admin(locked: true), Admin(deleted: true));
        await context.SaveChangesAsync();
        return (context, seed, new[] { first.Id, second.Id });
    }

    [Theory]
    [InlineData(null)]
    [InlineData("/customer-icon.png")]
    public async Task Delivery_UsesUploadedImageForAdmin_AndPreservesCustomerIcon(string? patternIcon)
    {
        var (context, seed, admins) = await PrepareAsync();
        using (context)
        {
            var type = new PushType { Name = "تست تصویر", Label = "BrandingTest" + Guid.NewGuid().ToString("N") };
            var pattern = new PushPattern
            {
                PushType = type, Title = "اعلان", Body = "پیام تست", Url = "/", Icon = patternIcon, IsActive = true
            };
            context.PushPatterns.Add(pattern);
            await context.SaveChangesAsync();
            var delivered = new Dictionary<long, string>();
            var signalR = FakeProxy<ISignalRPushSender>.Create((_, args) =>
            {
                delivered[(long)args![0]!] = (string)args[4]!;
                return Task.CompletedTask;
            }).Instance;
            var service = new PushNotificationService(context, Options.Create(new VapidKeysOption()),
                FakeProxy<IFcmSender>.Create().Instance, signalR, NullLogger<PushNotificationService>.Instance,
                FakeProxy<IPostCommitQueue>.Create().Instance);

            await service.SendPushAsync(type.Label, admins[0]);
            await service.SendPushAsync(type.Label, seed.OtherUserId);

            Assert.Equal(AdminPushBranding.IconUrl, delivered[admins[0]]);
            Assert.Equal(patternIcon ?? "/icon-192x192.png", delivered[seed.OtherUserId]);
            var saved = await context.PushNotifications.AsNoTracking()
                .SingleAsync(n => n.UserId == admins[0] && n.PushPatternId == pattern.Id);
            Assert.Equal(AdminPushBranding.IconUrl, saved.Icon);
        }
    }

    [Theory]
    [InlineData(PushTypeEnum.PushRegisterReserveAdmin)]
    [InlineData(PushTypeEnum.PushRegisterPansionAdmin)]
    public async Task Registration_ReachesEveryActiveAdmin_WithoutSendingToCustomersOrDisabledAdmins(PushTypeEnum type)
    {
        var (context, _, admins) = await PrepareAsync();
        using (context)
        {
            var push = new RecordingPush();
            await ReservationAdminPush.SendAsync(context, push, NullLogger.Instance, type, 42,
                "خدمت", "مشتری", "مرکز");

            Assert.Equal(admins.Order(), push.Calls.Select(c => c.UserId).Order());
            Assert.All(push.Calls, c =>
            {
                Assert.Equal(type, c.Type);
                Assert.Equal("خدمت", c.ServiceName);
                Assert.Equal("مشتری", c.BookerName);
                Assert.Equal("مرکز", c.VenueName);
                Assert.Equal("42", c.ReserveId);
            });
        }
    }

    [Fact]
    public async Task FailedRecipient_DoesNotPreventSendingToOtherAdmins()
    {
        var (context, _, admins) = await PrepareAsync();
        using (context)
        {
            var push = new RecordingPush { FailNext = true };
            await ReservationAdminPush.SendAsync(context, push, NullLogger.Instance,
                PushTypeEnum.PushRegisterReserveAdmin, 42, "خدمت", "مشتری", "مرکز");

            Assert.Equal(admins.Order(), push.Calls.Select(c => c.UserId).Order());
            Assert.Single(push.Successful);
        }
    }

    [Theory]
    [InlineData("Coach")]
    [InlineData("Clinic")]
    [InlineData("Groomer")]
    public async Task PaidVenueReservation_SendsAdminPush_EvenWhenPanelNoticeFails(string kind)
    {
        var (context, seed, admins) = await PrepareAsync();
        using (context)
        {
            var pet = new UserPet { Name = "پت", UserId = seed.OtherUserId, PetId = seed.PetId, Active = true };
            var assistance = new Assistance { Name = "خدمت", Active = true };
            context.UserPets.Add(pet);
            context.Assistances.Add(assistance);
            await context.SaveChangesAsync();
            var doDate = DateTime.Today.AddDays(2).AddHours(12);
            var push = new RecordingPush();
            var sms = FakeProxy<IMessageSenderService>.Create().Instance;
            var adminSmsType = new MessageType { Name = "تست", Label = "AdminNew" + kind + "Reserve" };
            context.SmsSettings.Add(new SmsSetting { SmsNumberId = 1, SmsType = adminSmsType });
            await context.SaveChangesAsync();
            var notices = FakeProxy<INoticeEventService>.Create((_, _) => throw new InvalidOperationException("Panel notice unavailable")).Instance;
            long reserveId;

            switch (kind)
            {
                case "Coach":
                    var coach = new Entities.Entities.CoachField.Coach { Name = "مرکز", OwnerId = seed.OwnerUserId, CityId = seed.CityId, CreateDate = DateTime.Now };
                    var coachReserve = new CoachReserve
                    {
                        Coach = coach, CoachService = new CoachService { Coach = coach, AssistanceId = assistance.Id },
                        BookerId = seed.OtherUserId, UserPetId = pet.Id, IsReserved = true,
                        DoDate = doDate, EndDate = doDate.AddHours(1), CreateDate = DateTime.Now
                    };
                    context.CoachReserves.Add(coachReserve);
                    await context.SaveChangesAsync();
                    reserveId = coachReserve.Id;
                    await new CoachNotifier(context, push, sms, NullLogger<CoachNotifier>.Instance, notices).ReservePaidAsync(reserveId);
                    break;
                case "Clinic":
                    var clinic = new Entities.Entities.ClinicField.Clinic { Name = "مرکز", OwnerId = seed.OwnerUserId, CityId = seed.CityId, CreateDate = DateTime.Now };
                    var clinicReserve = new ClinicReserve
                    {
                        Clinic = clinic, ClinicService = new ClinicService { Clinic = clinic, AssistanceId = assistance.Id },
                        BookerId = seed.OtherUserId, UserPetId = pet.Id, IsReserved = true,
                        DoDate = doDate, EndDate = doDate.AddHours(1), CreateDate = DateTime.Now
                    };
                    context.ClinicReserves.Add(clinicReserve);
                    await context.SaveChangesAsync();
                    reserveId = clinicReserve.Id;
                    await new ClinicNotifier(context, push, sms, NullLogger<ClinicNotifier>.Instance, notices).ReservePaidAsync(reserveId);
                    break;
                default:
                    var groomer = new Entities.Entities.GroomerField.Groomer { Name = "مرکز", OwnerId = seed.OwnerUserId, CityId = seed.CityId, CreateDate = DateTime.Now };
                    var groomerReserve = new GroomerReserve
                    {
                        Groomer = groomer, BookerId = seed.OtherUserId, UserPetId = pet.Id, IsReserved = true,
                        DoDate = doDate, EndDate = doDate.AddHours(1), CreateDate = DateTime.Now
                    };
                    context.GroomerReserves.Add(groomerReserve);
                    await context.SaveChangesAsync();
                    reserveId = groomerReserve.Id;
                    await new GroomerNotifier(context, push, sms, NullLogger<GroomerNotifier>.Instance, notices).ReservePaidAsync(reserveId);
                    break;
            }

            var adminPushes = push.Calls.Where(c => c.Type == PushTypeEnum.PushRegisterReserveAdmin).ToList();
            Assert.Equal(admins.Order(), adminPushes.Select(c => c.UserId).Order());
            Assert.All(adminPushes, c => Assert.Equal(reserveId.ToString(), c.ReserveId));
            Assert.Contains(push.Calls, c => c.UserId == seed.OwnerUserId);
            var adminSms = await context.Smses.Where(s => s.SmsTypeId == adminSmsType.Id && s.Token1 == reserveId.ToString()).ToListAsync();
            var adminMobiles = await context.Users.Where(u => admins.Contains(u.Id)).Select(u => u.Mobile).ToListAsync();
            Assert.Equal(adminMobiles.Order(), adminSms.Select(s => s.Receptor).Order());
            Assert.All(adminSms, sms =>
            {
                Assert.Equal("Other_Two", sms.Token2);
                Assert.Equal("مرکز", sms.Token3);
            });
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SchoolPayment_SendsAdminPushOnce_AndCancelledPaymentsSendNothing(bool cancelled)
    {
        var (context, seed, admins) = await PrepareAsync();
        using (context)
        {
            var reserve = new SchoolReserve
            {
                BookerId = seed.OtherUserId, ReserveCode = Guid.NewGuid().ToString("N"), CreateDate = DateTime.Now,
                IsCancel = cancelled, Price = 100_000, PaymentPrice = 100_000,
                SchoolCourse = new SchoolCourse
                {
                    Name = "دوره", School = new School { Name = "مدرسه", CityId = seed.CityId, StateId = seed.StateId }
                }
            };
            context.SchoolReserves.Add(reserve);
            await context.SaveChangesAsync();
            var push = new RecordingPush();
            var notices = new List<NoticeCreateDto>();
            var noticeService = FakeProxy<INoticeEventService>.Create((_, args) =>
            {
                notices.Add((NoticeCreateDto)args![0]!);
                return Task.FromResult(new BaseResultDto<NoticeDto>(true, (NoticeDto)null!));
            }).Instance;
            var service = new SchoolReserveService(context, _db.Mapper,
                FakeProxy<ICurrentUserHelper>.Create().Instance, push,
                FakeProxy<IRebateService>.Create().Instance, FakeProxy<IWalletService>.Create().Instance,
                NullLogger<SchoolReserveService>.Instance, FakeProxy<ITripService>.Create().Instance,
                FakeProxy<IClubPointIntegrationService>.Create().Instance, noticeService);

            if (!await context.SmsSettings.AnyAsync(s => s.SmsType.Label == nameof(MessageTypeEnum.AdminNewSchoolReserve)))
            {
                context.SmsSettings.Add(new SmsSetting { SmsNumberId = 1, SmsType = new MessageType { Name = "مدرسه", Label = nameof(MessageTypeEnum.AdminNewSchoolReserve) } });
                await context.SaveChangesAsync();
            }

            var first = await service.SchoolReservePaymentCallback(reserve.Id);
            var second = await service.SchoolReservePaymentCallback(reserve.Id);

            Assert.Equal(!cancelled, first.IsSuccess);
            Assert.Equal(!cancelled, second.IsSuccess);
            Assert.Equal(cancelled ? 0 : admins.Length, await context.Smses.CountAsync(s => s.SmsType.Label == nameof(MessageTypeEnum.AdminNewSchoolReserve) && s.Token1 == reserve.ReserveCode));
            if (cancelled)
            {
                Assert.Empty(push.Calls);
                Assert.Empty(notices);
            }
            else
            {
                var notice = Assert.Single(notices);
                Assert.Equal("SchoolReserve.Registered", notice.Label);
                Assert.Equal(reserve.Id, notice.ReferenceId);
                Assert.Equal("مدرسه", notice.Metadata["venueName"]);
                Assert.Equal(admins.Order(), push.Calls.Select(c => c.UserId).Order());
                Assert.All(push.Calls, c =>
                {
                    Assert.Equal(PushTypeEnum.PushRegisterReserveAdmin, c.Type);
                    Assert.Equal("دوره", c.ServiceName);
                    Assert.Equal("مدرسه", c.VenueName);
                    Assert.Equal(reserve.Id.ToString(), c.ReserveId);
                });
            }
        }
    }

    private sealed record SentPush(PushTypeEnum Type, long UserId, string? ServiceName, string? BookerName, string? VenueName, string? ReserveId);

    private sealed class RecordingPush : IPushNotificationService
    {
        public List<SentPush> Calls { get; } = new();
        public List<SentPush> Successful { get; } = new();
        public bool FailNext { get; set; }

        public Task SendPushAsync(PushTypeEnum pushType, long userId, string? token1 = null, string? token2 = null,
            string? token3 = null, string? token4 = null, string? token5 = null, DateTime? sendDate = null)
        {
            var call = new SentPush(pushType, userId, token1, token2, token3, token4);
            Calls.Add(call);
            if (FailNext)
            {
                FailNext = false;
                throw new InvalidOperationException("Push unavailable for this recipient");
            }
            Successful.Add(call);
            return Task.CompletedTask;
        }

        public Task SendPushAsync(string pushPatternLabel, long userId, string? token1 = null, string? token2 = null,
            string? token3 = null, string? token4 = null, string? token5 = null, DateTime? sendDate = null)
        {
            if (!Enum.TryParse<PushTypeEnum>(pushPatternLabel, out var logicalType)
                || Enum.GetName(typeof(PushTypeEnum), logicalType) != pushPatternLabel)
                throw new InvalidOperationException("Unexpected push label: " + pushPatternLabel);
            return SendPushAsync(logicalType, userId, token1, token2, token3, token4, token5, sendDate);
        }

        public Task DeliverAsync(long pushNotificationId) => Task.CompletedTask;
        public Task SendPushGroupAsync(int pageSize = 100) => Task.CompletedTask;
    }
}
