using Newtonsoft.Json;
using System.Globalization;
using System.Resources;

namespace Resource
{
    public class ConvertToJson
    {
        public string Convert()
        {
            ResourceManager MyResourceClass =
    new ResourceManager(typeof(Resource.Notification));

            ResourceSet resourceSet =
                MyResourceClass.GetResourceSet(CultureInfo.CurrentUICulture, true, true);

            return JsonConvert.SerializeObject(resourceSet, Newtonsoft.Json.Formatting.Indented);
        }

    }
}
