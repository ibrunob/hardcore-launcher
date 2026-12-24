using System;
using System.Collections.Generic;
using System.Web.Script.Serialization;

static class Json
{
    static JavaScriptSerializer S() { return new JavaScriptSerializer { MaxJsonLength = int.MaxValue }; }
    public static object Parse(string s) { return S().DeserializeObject(s); }
    public static T Convert<T>(object o) { return S().ConvertToType<T>(o); }
    public static string Write(object o) { return S().Serialize(o); }

    public static object At(this object o, params string[] path)
    {
        foreach (string key in path)
        {
            var d = o as Dictionary<string, object>;
            if (d == null || !d.TryGetValue(key, out o)) return null;
        }
        return o;
    }
    public static string Str(this object o, params string[] path)
    {
        object v = o.At(path);
        return v == null ? null : System.Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture);
    }
    public static object[] Arr(this object o, params string[] path) { return o.At(path) as object[] ?? new object[0]; }
    public static Dictionary<string, object> Map(this object o, params string[] path)
    {
        return o.At(path) as Dictionary<string, object> ?? new Dictionary<string, object>();
    }
}
