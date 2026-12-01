using Entities.Entities.CommonField;

namespace Entities.Entities
{
    public class ReminderType : Name_Field
    {
        public System.DateTime UpdateDate { get; set; }

        public bool Deleted { get; set; }
    }
}
