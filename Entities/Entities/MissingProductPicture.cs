using Entities.Entities.CommonField;

namespace Entities.Entities
{
    public class MissingProductPicture : Id_Field
    {
        public long MissingProductId { get; set; }
        public long PictureId { get; set; }
        public int SortOrder { get; set; }

        public MissingProduct MissingProduct { get; set; }
        public Picture Picture { get; set; }
    }
}
