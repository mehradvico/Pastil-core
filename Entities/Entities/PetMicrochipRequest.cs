using Entities.Entities.CommonField;
using Entities.Entities.Security;
using System;

namespace Entities.Entities
{
    public class PetMicrochipRequest : Id_Field
    {
        public string MicrochipCode { get; set; }
        public string PublicToken { get; set; }
        public long? UserId { get; set; }
        public string ClientIp { get; set; }
        public long? FoundUserPetId { get; set; }
        public int MatchCount { get; set; }
        public DateTime CreateDate { get; set; }

        public bool FollowUpRequested { get; set; }
        public DateTime? FollowUpDate { get; set; }
        public string FullName { get; set; }
        public string Mobile { get; set; }
        public string Email { get; set; }
        public string Message { get; set; }

        public int Status { get; set; }
        public string AdminNote { get; set; }
        public long? HandledByUserId { get; set; }
        public DateTime? ClosedDate { get; set; }

        public User User { get; set; }
        public UserPet FoundUserPet { get; set; }
    }
}
