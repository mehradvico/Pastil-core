using Api.Areas.Admin.Controllers;
using Application.Common.Dto.Result;
using Application.Maping;
using Application.Services.Accounting.DriverSrv.Dto;
using Application.Services.TripSrv.TripSrv;
using Application.Services.TripSrv.TripSrv.Dto;
using Application.Services.TripSrv.TripSrv.Iface;
using AutoMapper;
using Entities.Entities;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Persistence.Context;
using System.Reflection;
using Xunit;

namespace Application.Tests.Mapping;

public class TripDetailTests
{
    private readonly IMapper _mapper = new MapperConfiguration(
        cfg => cfg.AddProfile(new AllMap()), NullLoggerFactory.Instance).CreateMapper();

    [Fact]
    public async Task Admin_detail_uses_the_read_model_with_all_pets()
    {
        var service = DispatchProxy.Create<ITripService, TripServiceProxy>();
        var proxy = (TripServiceProxy)service;
        var controller = new TripController(service, null!);

        var action = Assert.IsType<OkObjectResult>(await controller.Get(89));
        var response = Assert.IsType<BaseResultDto<TripVDto>>(action.Value);

        Assert.True(response.IsSuccess);
        Assert.Equal(89, response.Data.Id);
        Assert.Equal(89L, proxy.RequestedId);
    }

    [Fact]
    public void Trip_mapping_preserves_all_pets_options_and_schedule_fields()
    {
        var primary = new UserPet { Id = 1, Name = "لوسی", Pet = new Pet { Name = "سگ" }, PetBreed = new PetBreed { Name = "پودل" } };
        var secondary = new UserPet { Id = 2, Name = "پیشی", Pet = new Pet { Name = "گربه" }, PetBreed = new PetBreed { Name = "پرشین" } };
        var trip = new Trip
        {
            Id = 89, UserPetId = 1, UserPet = primary,
            TripPets = new List<TripPet> { new() { UserPetId = 1, UserPet = primary }, new() { UserPetId = 2, UserPet = secondary } },
            TripOptions = new List<TripOption> { new() { Id = 3, Name = "باکس", Price = 50000 } },
            VehicleType = new Code { Name = "سواری" }, StopMinutes = 15,
            PetResanServiceScheduleId = 8, ScheduledDispatched = true,
            DriverReminderSentDate = new DateTime(2026, 11, 19, 12, 0, 0),
            ManualPayDate = new DateTime(2026, 11, 19, 11, 0, 0), PaidWithReserve = true
        };

        var result = _mapper.Map<TripVDto>(trip);

        Assert.Equal(new[] { "لوسی", "پیشی" }, result.UserPets.Select(p => p.Name));
        Assert.Equal(new[] { "پودل", "پرشین" }, result.UserPets.Select(p => p.PetBreed.Name));
        Assert.Equal("باکس", Assert.Single(result.TripOptions).Name);
        Assert.Equal("سواری", result.VehicleType.Name);
        Assert.Equal(15, result.StopMinutes);
        Assert.Equal(8, result.PetResanServiceScheduleId);
        Assert.True(result.ScheduledDispatched);
        Assert.True(result.PaidWithReserve);
        Assert.Equal(trip.ManualPayDate, result.ManualPayDate);
        Assert.Equal(trip.DriverReminderSentDate, result.DriverReminderSentDate);
    }

    [Fact]
    public void Detail_query_loads_breeds_for_primary_and_additional_pets()
    {
        var options = new DbContextOptionsBuilder<DataBaseContext>()
            .UseSqlServer("Server=(local);Database=TranslationOnly;Integrated Security=true;TrustServerCertificate=true", sql => sql.UseNetTopologySuite()).Options;
        using var context = new DataBaseContext(options);
        var query = TripDetailQueries.WithDetails(context.Trips).AsSingleQuery().Where(t => t.Id == 89);
        var sql = query.ToQueryString();

        Assert.Contains("PetBreeds", sql);
        Assert.Contains("TripPets", sql);
        Assert.Contains("TripOptions", sql);
        Assert.Contains("PetBreed2Id", sql);
        Assert.Contains("VehicleTypeId", sql);
        Assert.Contains(context.Model.FindEntityType(typeof(Rebate))!.GetTableName()!, sql);
        Assert.True(sql.Split("PetBreeds").Length >= 5, "Both breeds for the primary and additional pets must be loaded.");
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(-1, false)]
    [InlineData(null, null)]
    public void Driver_online_status_uses_server_expiry(int? hourOffset, bool? expected)
    {
        var driver = new Driver { OnlineExpiresAtUtc = hourOffset.HasValue ? DateTime.UtcNow.AddHours(hourOffset.Value) : null };
        var result = _mapper.Map<DriverVDto>(driver);

        Assert.Equal(driver.OnlineExpiresAtUtc, result.OnlineExpiresAtUtc);
        Assert.Equal(expected, result.IsOnline);
    }

    public class TripServiceProxy : DispatchProxy
    {
        public long RequestedId { get; private set; }
        protected override object? Invoke(MethodInfo? method, object?[]? args)
        {
            Assert.Equal(nameof(ITripService.FindAsyncVDto), method?.Name);
            RequestedId = (long)args![0]!;
            return Task.FromResult(new BaseResultDto<TripVDto>(true, new TripVDto { Id = RequestedId }));
        }
    }
}
