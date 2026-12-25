using System;
using System.Collections.Generic;
using System.Globalization;
using System.Web.Script.Serialization;

namespace ZebroY.Core
{
    /// <summary>Небольшая обёртка над JavaScriptSerializer для работы с JSON как с деревом словарей.</summary>
    public static class Json
    {
        private static JavaScriptSerializer NewSerializer()
        {
            JavaScriptSerializer s = new JavaScriptSerializer();
            s.MaxJsonLength = int.MaxValue;
            s.RecursionLimit = 512;
            return s;
        }

        public static object Parse(string text)
        {
            if (string.IsNullOrEmpty(text)) return null;
            return NewSerializer().DeserializeObject(text);
        }

        public static Dictionary<string, object> ParseObject(string text)
        {
            return Parse(text) as Dictionary<string, object>;
        }

        public static string Serialize(object value)
        {
            return NewSerializer().Serialize(value);
        }

        public static string SerializeIndented(object value)
        {
            // JavaScriptSerializer не умеет отступы; для наших маленьких файлов это не критично.
            return NewSerializer().Serialize(value);
        }

        public static Dictionary<string, object> Obj(object o)
        {
            return o as Dictionary<string, object>;
        }

        public static object[] Arr(object o)
        {
            return o as object[];
        }

        public static Dictionary<string, object> GetObj(Dictionary<string, object> d, string key)
        {
            if (d == null) return null;
            object v;
            if (!d.TryGetValue(key, out v)) return null;
            return v as Dictionary<string, object>;
        }

        public static object[] GetArr(Dictionary<string, object> d, string key)
        {
            if (d == null) return null;
            object v;
            if (!d.TryGetValue(key, out v)) return null;
            return v as object[];
        }

        public static string GetStr(Dictionary<string, object> d, string key, string def = null)
        {
            if (d == null) return def;
            object v;
            if (!d.TryGetValue(key, out v) || v == null) return def;
            return v as string ?? Convert.ToString(v, CultureInfo.InvariantCulture);
        }

        public static long GetLong(Dictionary<string, object> d, string key, long def = 0)
        {
            if (d == null) return def;
            object v;
            if (!d.TryGetValue(key, out v) || v == null) return def;
            try
            {
                if (v is int) return (int)v;
                if (v is long) return (long)v;
                if (v is decimal) return (long)(decimal)v;
                if (v is double) return (long)(double)v;
                if (v is string) return long.Parse((string)v, CultureInfo.InvariantCulture);
            }
            catch { }
            return def;
        }

        public static int GetInt(Dictionary<string, object> d, string key, int def = 0)
        {
            return (int)GetLong(d, key, def);
        }

        public static double GetDouble(Dictionary<string, object> d, string key, double def = 0)
        {
            if (d == null) return def;
            object v;
            if (!d.TryGetValue(key, out v) || v == null) return def;
            try
            {
                if (v is double) return (double)v;
                if (v is decimal) return (double)(decimal)v;
                if (v is int) return (int)v;
                if (v is long) return (long)v;
                if (v is string) return double.Parse((string)v, CultureInfo.InvariantCulture);
            }
            catch { }
            return def;
        }

        public static bool GetBool(Dictionary<string, object> d, string key, bool def = false)
        {
            if (d == null) return def;
            object v;
            if (!d.TryGetValue(key, out v) || v == null) return def;
            if (v is bool) return (bool)v;
            try { return Convert.ToBoolean(v, CultureInfo.InvariantCulture); } catch { return def; }
        }

        public static object Get(Dictionary<string, object> d, string key)
        {
            if (d == null) return null;
            object v;
            if (!d.TryGetValue(key, out v)) return null;
            return v;
        }
    }
}
