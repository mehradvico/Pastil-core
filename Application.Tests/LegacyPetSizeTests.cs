using Application.Services.Accounting.UserPetSrv.Dto;
using Application.Services.PansionSrvs.PansionPetSrv;
using Application.Services.PansionSrvs.PansionPetSrv.Dto;
using Application.Services.Setting.NoticeSrv.Iface;
using Application.Tests.Coach;
using Entities.Entities;
using Entities.Entities.PansionField;
using Xunit;

namespace Application.Tests;

public class LegacyPetSizeTests(CoachLocalDbFixture fixture) : IClassFixture<CoachLocalDbFixture>
{
    [Fact]
    public void ExistingProfilePackageAndRateReturnCanonicalSizes()
    {
        var pet = fixture.Mapper.Map<UserPetVDto>(new UserPet { Size = "کوچک" });
        var rate = fixture.Mapper.Map<PansionPetVDto>(new PansionPet { PetSize = "Large" });

        Assert.Equal("S", pet.Size);
        Assert.Equal("L", rate.PetSize);
    }



    [Fact]
    public async Task PansionRateCannotDuplicateAnOlderSpelling()
    {
        if (!fixture.Available) return;
        using var db = fixture.NewContext();
        db.PansionPets.Add(new PansionPet { PansionId = 77, PetId = 1, PetSize = "Large" });
        await db.SaveChangesAsync();
        var rates = new PansionPetService(db, fixture.Mapper);
        var duplicate = await rates.InsertAsyncDto(new PansionPetDto { PansionId = 77, PetId = 1, PetSize = "L" });
        Assert.False(duplicate.IsSuccess);
        var distinct = await rates.InsertAsyncDto(new PansionPetDto { PansionId = 77, PetId = 1, PetSize = "XL" });
        Assert.True(distinct.IsSuccess);
        Assert.Equal("XL", distinct.Data.PetSize);
    }
}
