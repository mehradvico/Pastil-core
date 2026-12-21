using Entities.Entities.CommonField;
using System;

namespace Entities.Entities
{
    public class MainMenu : FullName_Field
    {
        public string Label { get; set; }
        public string Url { get; set; }
        public int Priority { get; set; }
        public long? PictureId { get; set; }
        public bool Active { get; set; }
        public bool Deleted { get; set; }
        public DateTime UpdateDate { get; set; }
        public Picture Picture { get; set; }
    }
}
