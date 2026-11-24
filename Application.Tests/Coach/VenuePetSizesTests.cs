using Application.Common.Helpers;
using Application.Services.CoachSrvs.CoachCatalogSrv;
using Application.Services.CoachSrvs.CoachCatalogSrv.Dto;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;
using static Application.Tests.Coach.CoachReserveTestKit;

namespace Application.Tests.Coach;

public class VenuePetSizesTests
{
    [Theory]
    [InlineData("xs", "XS")]
    [InlineData(" Small ", "S")]
    [InlineData("کوچک", "S")]
    [InlineData("متوسط", "M")]
    [InlineData("بزرگ", "L")]
    [InlineData("xl", "XL")]
    [InlineData(" Giant ", "G")]
    [InlineData("G", "G")]
    [InlineData("Huge", null)]
    public void One_reads_pet_sizes_and_legacy_values(string input, string? expected) =>
        Assert.Equal(expected, VenuePetSizes.One(input));

    [Theory]
    [InlineData(null, null, true, null)]
    [InlineData("", null, true, null)]
    [InlineData("small", null, true, "S")]
    [InlineData("Large,small", null, true, "S,L")]
    [InlineData(" large ,SMALL,medium", null, true, null)]
    [InlineData("S,M,L", null, true, "S,M,L")]
    [InlineData("L,Small,Medium", null, true, "S,M,L")]
    [InlineData("g,xs,XL,s,M,l", null, true, null)]
    [InlineData("Giant,کوچک،XL,S", null, true, "S,XL,G")]
    [InlineData("Small,Small", null, true, "S")]
    [InlineData("Tiny", null, false, null)]
    [InlineData("ignored", "Medium|Large", true, "M,L")]
    [InlineData(null, "Small|Medium|Large", true, null)]
    [InlineData(null, "Small|Huge", false, null)]
    [InlineData(",", null, false, null)]
    [InlineData("S,,XL", null, false, null)]
    [InlineData(null, "S| ", false, null)]
    public void TryNormalizeSet(string? csv, string? list, bool ok, string? expected)
    {
        var items = list?.Split('|').ToList();
        Assert.Equal(ok, VenuePetSizes.TryNormalizeSet(csv, items, out var normalized));
        if (ok)
            Assert.Equal(expected, normalized);
    }

    [Theory]
    [InlineData(null, "Small", true)]
    [InlineData(null, null, true)]
    [InlineData("Small,Medium", "medium", true)]
    [InlineData("Small,Medium", "Large", false)]
    [InlineData("Small", null, false)]
    [InlineData("XS", "S", false)]
    [InlineData("XL", "Large", false)]
    [InlineData("Large", "G", false)]
    [InlineData("XS, XL", "xs", true)]
    [InlineData("G", "Giant", true)]
    [InlineData("Large,Small,Medium", "G", true)]
    [InlineData("S,M,L", "XS", false)]
    [InlineData("بزرگ", "L", true)]
    [InlineData("Huge", "S", false)]
    [InlineData("XL,Huge", "XL", false)]
    [InlineData(",", "G", false)]
    public void Matches(string? stored, string? petSize, bool expected) =>
        Assert.Equal(expected, VenuePetSizes.Matches(stored, petSize));

    [Fact]
    public void Read_fields_preserve_corrupt_restrictions_and_canonicalize_legacy_packages()
    {
        Assert.Null(VenuePetSizes.ForRead("Small,Medium,Large"));
        Assert.Empty(VenuePetSizes.Split("XS,S,M,L,XL,G"));
        Assert.Equal("S,XL", VenuePetSizes.ForRead(" XL,small "));
        Assert.Equal(new[] { "S", "XL" }, VenuePetSizes.Split(" XL,small "));
        Assert.Equal("XL,Huge", VenuePetSizes.ForRead("XL,Huge"));
        Assert.Equal(new[] { "XL,Huge" }, VenuePetSizes.Split("XL,Huge"));
    }
}

public class VenuePetSizesServiceTests : IClassFixture<CoachLocalDbFixture>
{
    private readonly CoachLocalDbFixture _fixture;

    public VenuePetSizesServiceTests(CoachLocalDbFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task MultiSizePackage_SavedFilteredAndBookable()
    {
        if (!_fixture.Available) return;
        var world = await BuildWorldAsync(_fixture, petSize: "Medium");
        using var context = _fixture.NewContext();
        var catalog = new CoachCatalogService(context, _fixture.Mapper, NullLogger<CoachCatalogService>.Instance);

        var package = await catalog.AddPackageAsync(new CoachServicePackageInputDto
        {
            CoachServiceId = world.ServiceId, Name = "SmallMedium", Price = 100_000, PetSizes = new List<string> { "medium", "Small" },
        }, null);
        Assert.True(package.IsSuccess);
        Assert.Equal("S,M", package.Data.PetSize);
        Assert.Equal(new[] { "S", "M" }, package.Data.PetSizes);

        Assert.False((await catalog.AddPackageAsync(new CoachServicePackageInputDto
        {
            CoachServiceId = world.ServiceId, Name = "Bad", Price = 100_000, PetSizes = new List<string> { "Huge" },
        }, null)).IsSuccess);

        await context.CoachServicePackages.Where(p => p.Id == package.Data.Id)
            .ExecuteUpdateAsync(u => u.SetProperty(p => p.PetSize, " Medium ,کوچک"));
        var forMedium = await catalog.ListPublicAsync(world.CoachId, "Medium");
        var historical = forMedium.Data.SelectMany(s => s.Packages).Single(p => p.Id == package.Data.Id);
        Assert.Equal("S,M", historical.PetSize);
        Assert.Equal(new[] { "S", "M" }, historical.PetSizes);
        var forLarge = await catalog.ListPublicAsync(world.CoachId, "Large");
        Assert.DoesNotContain(forLarge.Data.SelectMany(s => s.Packages), p => p.Id == package.Data.Id);

        // رزرو برای پت متوسط پذیرفته می‌شود
        var input = Input(world, Tomorrow(10));
        input.CoachServicePackageId = package.Data.Id;
        Assert.True((await NewReserveService(_fixture).CreateAsync(input, world.BookerId)).IsSuccess);

        // پنل قدیمی با انتخاب هر سه نام انگلیسی یک بسته برای همهٔ سایزها می‌ساخت.
        Assert.True((await catalog.UpdatePackageAsync(new CoachServicePackageInputDto
        {
            Id = package.Data.Id, Name = "All", Price = 100_000, PetSizes = new List<string> { "Small", "Medium", "Large" },
        }, null)).IsSuccess);
        var all = (await catalog.ListPublicAsync(world.CoachId, "XS")).Data.SelectMany(s => s.Packages).Single(p => p.Id == package.Data.Id);
        Assert.Null(all.PetSize);
        Assert.Empty(all.PetSizes);
    }
}
