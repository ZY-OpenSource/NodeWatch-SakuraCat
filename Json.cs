using System.Collections.Generic;
using System.Web.Script.Serialization;
static class Json
{
    public static Dictionary<string, object> Read(string data)
    {
        return new JavaScriptSerializer { MaxJsonLength = 16777216 }.Deserialize<Dictionary<string, object>>(data);
    }
    public static string Name(string name)
    {
        return new JavaScriptSerializer().Serialize(new
        {
            name
        });
    }
}
