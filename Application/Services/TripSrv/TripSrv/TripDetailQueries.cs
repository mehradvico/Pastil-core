using Entities.Entities;
using Microsoft.EntityFrameworkCore;
using System.Linq;

namespace Application.Services.TripSrv.TripSrv
{
    public static class TripDetailQueries
    {
        public static IQueryable<Trip> WithDetails(IQueryable<Trip> trips) => trips
            .Include(t => t.FromCity)
            .Include(t => t.TripStop)
            .Include(t => t.TripOptions)
            .Include(t => t.User)
            .Include(t => t.UserPet).ThenInclude(p => p.Pet)
            .Include(t => t.UserPet).ThenInclude(p => p.User)
            .Include(t => t.UserPet).ThenInclude(p => p.PetBreed)
            .Include(t => t.UserPet).ThenInclude(p => p.PetBreed2)
            .Include(t => t.UserPet).ThenInclude(p => p.Picture)
            .Include(t => t.TripPets).ThenInclude(p => p.UserPet).ThenInclude(p => p.Pet)
            .Include(t => t.TripPets).ThenInclude(p => p.UserPet).ThenInclude(p => p.PetBreed)
            .Include(t => t.TripPets).ThenInclude(p => p.UserPet).ThenInclude(p => p.PetBreed2)
            .Include(t => t.TripPets).ThenInclude(p => p.UserPet).ThenInclude(p => p.Picture)
            .Include(t => t.DriverStatus)
            .Include(t => t.TripStatus)
            .Include(t => t.CancelReasonCode)
            .Include(t => t.VehicleType)
            .Include(t => t.Rebate)
            .Include(t => t.Driver).ThenInclude(d => d.ProfilePicture)
            .Include(t => t.Driver).ThenInclude(d => d.CertificatePicture)
            .Include(t => t.Driver).ThenInclude(d => d.VehicleCardPicture)
            .Include(t => t.Driver).ThenInclude(d => d.Owner).ThenInclude(u => u.Picture)
            .Include(t => t.Driver).ThenInclude(d => d.City)
            .Include(t => t.Driver).ThenInclude(d => d.VehicleType);
    }
}
