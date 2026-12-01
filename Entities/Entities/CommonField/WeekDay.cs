using Entities.Entities.CommonField;

namespace Entities.Entities
{
    public class WeekDay : Name_Field
    {
        public System.DateTime UpdateDate { get; set; }

        public string Label { get; set; }
        public int Number { get; set; }
    }
}
