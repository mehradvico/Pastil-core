using Application.Services.Content.DeliverySrv;
using Application.Services.Order.DeliverySrv;
using Application.Services.Order.DeliverySrv.Dto;
using Application.Services.Setting.BaseDetailSrv.Iface;
using Application.Tests.Clinic;
using Entities.Entities;
using Entities.Entities.LocationField;
using Microsoft.EntityFrameworkCore;
using NetTopologySuite.Geometries;
using Entities.Entities.ShippingField;
using System.Reflection;
using Xunit;

namespace Application.Tests;

// تیپاکس، ماهکس و الوپیک: قیمت و پس‌کرایه با فروشگاه؛ الوپیک فقط تهران؛ پست از گزینه‌های فعال حذف شده است.
public class StorePricedShippingTests : IClassFixture<ClinicLocalDbFixture>
{
    private readonly ClinicLocalDbFixture _fixture;
    public StorePricedShippingTests(ClinicLocalDbFixture fixture) => _fixture = fixture;

    [Theory]
    [InlineData("تهران", true)]
    [InlineData(" تهران ", true)]
    [InlineData("تهران", true)]
    [InlineData("کرج", false)]
    [InlineData("شهرتهران", false)]
    [InlineData(null, false)]
    public void IsTehran_matches_only_the_city(string name, bool expected) =>
        Assert.Equal(expected, StoreShippingRules.IsTehran(name));

    [Fact]
    public void Store_priced_labels()
    {
        Assert.True(StoreShippingRules.IsStorePriced("DeliveryType_Mahex"));
        Assert.False(StoreShippingRules.IsStorePriced("DeliveryType_Miare"));
    }

    private DeliveryService Svc() => new(_fixture.NewContext(), _fixture.Mapper,
        DispatchProxy.Create<IBaseDetailService, StoreCommentVisibilityTests.NullProxy>());

    private record World(long Aloy, long Tipax, long Tehran, long Karaj, long State, long StoreId);

    private World Seed()
    {
        using var c = _fixture.NewContext();
        var tag = Random.Shared.NextInt64(1_000_000, 9_999_999).ToString();
        var alo = new Code { Name = "alo" + tag, Label = "DeliveryType_AloPeyk", Active = true };
        var tipax = new Code { Name = "tip" + tag, Label = "DeliveryType_Tipax", Active = true };
        var storeType = new Code { Name = "st" + tag, Label = "StoreType_Test", Active = true };
        c.Codes.AddRange(alo, tipax, storeType);
        var state = new State { Name = "تهران" };
        c.States.Add(state);
        c.SaveChanges();
        var tehran = new City { Name = "تهران", StateId = state.Id };
        var karaj = new City { Name = "کرج", StateId = state.Id };
        c.Cities.AddRange(tehran, karaj);
        var store = new Store { Name = "s" + tag, ReferralCode = Guid.NewGuid().ToString("N")[..8], Active = true, TypeId = storeType.Id };
        c.Stores.Add(store);
        c.SaveChanges();
        return new World(alo.Id, tipax.Id, tehran.Id, karaj.Id, state.Id, store.Id);
    }

    private static DeliveryDto Dto(long type, long price, bool afterRent = false, long? cityId = null) => new()
    {
        DeliveryTypeId = type, BasePrice = price, AfterRent = afterRent, AllowPrepaid = !afterRent, AllowReceiverPay = afterRent,
        CityId = cityId, Active = true
    };

    [Fact]
    public async Task Manual_prices_and_online_tipax_accept_only_their_own_provider_and_payment_modes()
    {
        if (!_fixture.Available) return;
        var w = Seed();
        // بدون قیمت و بدون پس‌کرایه
        Assert.False((await Svc().InsertForStoreAsync(Dto(w.Tipax, 0), w.StoreId)).IsSuccess);
        // قیمت لحظه‌ای/ارائه‌دهنده برای روش‌های قیمت‌گذاری فروشگاهی ممنوع
        var live = Dto(w.Tipax, 50_000); live.LivePricing = true; live.ShippingProvider = Entities.Entities.ShippingField.ShippingProviderEnum.AloPeyk;
        Assert.False((await Svc().InsertForStoreAsync(live, w.StoreId)).IsSuccess);
        // با قیمت ثابت OK؛ پس‌کرایه بدون قیمت هم OK
        Assert.True((await Svc().InsertForStoreAsync(Dto(w.Tipax, 50_000), w.StoreId)).IsSuccess);
        var after = await Svc().InsertForStoreAsync(Dto(w.Tipax, 0, afterRent: true), w.StoreId);
        Assert.True(after.IsSuccess);

        var online = Dto(w.Tipax, 0);
        online.LivePricing = true;
        online.ShippingProvider = ShippingProviderEnum.Tipax;
        online.AllowReceiverPay = true;
        Assert.True((await Svc().InsertForStoreAsync(online, w.StoreId)).IsSuccess);
        online.AllowPrepaid = online.AllowReceiverPay = false;
        Assert.False((await Svc().InsertForStoreAsync(online, w.StoreId)).IsSuccess);
        online.AllowPrepaid = true;
        online.LivePricing = false;
        Assert.False((await Svc().InsertForStoreAsync(online, w.StoreId)).IsSuccess);
        online.LivePricing = true;
        online.DeliveryTypeId = w.Aloy;
        Assert.False((await Svc().InsertForStoreAsync(online, w.StoreId)).IsSuccess);
    }

    [Fact]
    public async Task AloPeyk_can_only_be_defined_for_tehran()
    {
        if (!_fixture.Available) return;
        var w = Seed();
        Assert.False((await Svc().InsertForStoreAsync(Dto(w.Aloy, 80_000, cityId: w.Karaj), w.StoreId)).IsSuccess);
        Assert.True((await Svc().InsertForStoreAsync(Dto(w.Aloy, 80_000, cityId: w.Tehran), w.StoreId)).IsSuccess);
    }

    [Fact]
    public void Active_methods_coexist_in_tehran_and_follow_their_own_coverage()
    {
        Delivery Method(long id, string label) => new()
        {
            Id = id, StoreId = 1, Active = true, DeliveryType = new Code { Label = label, Active = true }
        };
        var courier = Method(1, "DeliveryType_Miare");
        var pickup = Method(2, "DeliveryType_InStore");
        var tipax = Method(3, StoreShippingRules.TipaxLabel);
        var alo = Method(4, StoreShippingRules.AloPeykLabel);
        var localMahex = Method(5, StoreShippingRules.MahexLabel);
        localMahex.CityId = 10;
        var otherStore = Method(6, StoreShippingRules.TipaxLabel);
        otherStore.StoreId = 2;
        var inactive = Method(7, "DeliveryType_Courier");
        inactive.Active = false;
        var deleted = Method(8, StoreShippingRules.MahexLabel);
        deleted.Deleted = true;
        var retiredPost = Method(9, StoreShippingRules.PostLabel);
        var pausedMethod = Method(10, StoreShippingRules.MahexLabel);
        pausedMethod.DeliveryType.Active = false;
        var deliveries = new[] { courier, pickup, tipax, alo, localMahex, otherStore, inactive, deleted, retiredPost, pausedMethod }.AsQueryable();
        var cartStore = new CartStore { StoreId = 1, Store = new Store { CityId = 10, Location = new Point(51.4, 35.7) } };
        var tehran = new Address { CityId = 10, City = new City { Name = "تهران" }, Location = new Point(51.41, 35.71) };
        var karaj = new Address { CityId = 11, City = new City { Name = "کرج" }, Location = new Point(50.97, 35.84) };

        Assert.Equal(new long[] { 1, 2, 3, 4, 5 }, deliveries.AvailableForStore(cartStore, tehran).Select(d => d.Id));
        Assert.Equal(new long[] { 2, 3 }, deliveries.AvailableForStore(cartStore, karaj).Select(d => d.Id));
        Assert.Equal(new long[] { 2 }, deliveries.AvailableForStore(cartStore, null).Select(d => d.Id));

        cartStore.Store.CityId = karaj.CityId;
        Assert.Equal(new long[] { 2, 3, 4, 5 }, deliveries.AvailableForStore(cartStore, tehran).Select(d => d.Id));

        courier.ShippingProvider = ShippingProviderEnum.Miare;
        courier.DeliveryType.Label = "DeliveryType_Courier";
        Assert.DoesNotContain(courier, deliveries.AvailableForStore(cartStore, karaj));
    }

    [Fact]
    public void Courier_checks_both_pins_when_the_city_has_a_boundary()
    {
        var inside = new Point(51.4, 35.7);
        var outside = new Point(51.6, 35.7);
        var city = new City
        {
            Name = "تهران",
            Boundary = inside.Factory.ToGeometry(new Envelope(51.3, 51.5, 35.6, 35.8))
        };
        var store = new Store { CityId = 10, Location = inside };
        var address = new Address { CityId = 10, City = city, Location = inside };
        Assert.True(StoreShippingRules.PastilCourierCovers(store, address));
        store.Location = outside;
        Assert.False(StoreShippingRules.PastilCourierCovers(store, address));
        store.Location = inside;
        address.Location = outside;
        Assert.False(StoreShippingRules.PastilCourierCovers(store, address));
    }

}
