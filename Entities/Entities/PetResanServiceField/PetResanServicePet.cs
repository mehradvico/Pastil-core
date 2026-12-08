namespace Entities.Entities.PetResanServiceField
{
    public class PetResanServicePet : CommonField.Id_Field
    {
        public long PetResanServiceId { get; set; }
        public long UserPetId { get; set; }

        public PetResanService PetResanService { get; set; }
        public UserPet UserPet { get; set; }
    }
}
