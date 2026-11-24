using Application.Maping;
using Application.Services.Accounting.UserPetSrv.Dto;
using AutoMapper;
using Entities.Entities;
using Microsoft.Extensions.Logging.Abstractions;
using System.Text.Json;
using Xunit;

namespace Application.Tests.Mapping;

public class UserPetBreedMappingTests
{
    private readonly IMapper _mapper = new MapperConfiguration(
        cfg => cfg.AddProfile(new AllMap()), NullLoggerFactory.Instance).CreateMapper();

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Pet_responses_include_breed_names(bool isMixBreed)
    {
        var pet = new UserPet
        {
            Id = 1,
            Name = "لوسی",
            PetBreedId = 10,
            PetBreed = new PetBreed { Id = 10, Name = "پودل" },
            IsMixBreed = isMixBreed,
            PetBreed2Id = isMixBreed ? 20 : null,
            PetBreed2 = isMixBreed ? new PetBreed { Id = 20, Name = "مالتیز" } : null
        };

        var detail = _mapper.Map<UserPetVDto>(pet);
        var search = new UserPetSearchDto(new UserPetInputDto(), new[] { pet }.AsQueryable(), _mapper);

        foreach (var response in new[] { detail, Assert.Single(search.List) })
        {
            var json = JsonSerializer.SerializeToElement(response, new JsonSerializerOptions(JsonSerializerDefaults.Web));
            Assert.Equal("پودل", json.GetProperty("petBreed").GetProperty("name").GetString());
            Assert.Equal(isMixBreed, json.GetProperty("isMixBreed").GetBoolean());
            if (isMixBreed)
                Assert.Equal("مالتیز", json.GetProperty("petBreed2").GetProperty("name").GetString());
            else
                Assert.Equal(JsonValueKind.Null, json.GetProperty("petBreed2").ValueKind);
        }
    }

    [Fact]
    public void Pet_without_a_breed_keeps_null_breed_details()
    {
        var response = _mapper.Map<UserPetVDto>(new UserPet { Id = 1, Name = "لوسی" });

        Assert.Null(response.PetBreed);
        Assert.Null(response.PetBreed2);
    }
}
