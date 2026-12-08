using Entities.Entities.CommonField;

namespace Entities.Entities.SchoolField
{
    public class SchoolCoursePet : Id_Field
    {
        public long SchoolCourseId { get; set; }
        public long PetId { get; set; }
        public long? PetBreedId { get; set; }
        public bool Deleted { get; set; }

        public SchoolCourse SchoolCourse { get; set; }
        public Pet Pet { get; set; }
        public PetBreed PetBreed { get; set; }
    }
}
