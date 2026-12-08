using Application.Services.PastilClubSrvs.PetProfileSrv.Iface;
using Entities.Entities;
using System;
using System.Collections.Generic;

namespace Application.Services.PastilClubSrvs.PetProfileSrv
{
    public class ClubPetProfileCompletionService : IClubPetProfileCompletionService
    {
        public bool IsComplete(UserPet userPet) =>
            userPet != null && !userPet.Deleted && userPet.Active && MissingFields(userPet).Count == 0;

        public IReadOnlyList<string> MissingFields(UserPet userPet)
        {
            var missing = new List<string>();
            if (userPet == null)
                return missing;
            if (string.IsNullOrWhiteSpace(userPet.Name))
                missing.Add(PetProfileFields.Name);
            if (userPet.PetId <= 0)
                missing.Add(PetProfileFields.PetType);
            if (!userPet.PictureId.HasValue)
                missing.Add(PetProfileFields.Picture);
            if (!userPet.PetBreedId.HasValue)
                missing.Add(PetProfileFields.Breed);
            if (userPet.Birthday == default || userPet.Birthday.Date > DateTime.Today)
                missing.Add(PetProfileFields.Birthday);
            return missing;
        }
    }

    public static class PetProfileFields
    {
        public const string Name = "name";
        public const string PetType = "petType";
        public const string Picture = "picture";
        public const string Breed = "breed";
        public const string Birthday = "birthday";
    }
}
