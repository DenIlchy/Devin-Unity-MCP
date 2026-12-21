using System;
using System.Collections;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace Devin.UnityMcp
{
    // Depth- and size-limited serializer for arbitrary objects returned by unity_execute.
    public static class JsonResult
    {
        public const int MaxDepth = 4;
        public const int MaxChars = 50000;
        public const int MaxItems = 100;
        static int _budget;

        public static JToken Serialize(object obj)
        {
            _budget = MaxChars;
            var t = Convert(obj, 0);
            return t ?? JValue.CreateNull();
        }

        static bool Spend(string s)
        {
            _budget -= s?.Length ?? 0;
            return _budget > 0;
        }

        static JToken Convert(object o, int depth)
        {
            if (o == null) return JValue.CreateNull();
            var type = o.GetType();

            if (o is UnityEngine.Object uo)
            {
                if (uo == null) return JValue.CreateNull();
                Spend(uo.name);
                return new JObject
                {
                    ["$type"] = type.Name,
                    ["name"] = uo.name,
                    ["instanceId"] = uo.GetInstanceID()
                };
            }

            if (type.IsPrimitive || o is decimal || o is string || o is DateTime || type.IsEnum)
            {
                var s = o.ToString();
                if (!Spend(s)) return new JValue("…");
                return JToken.FromObject(o is DateTime ? s : o);
            }

            if (depth >= MaxDepth) return new JValue($"[{type.Name}]");

            if (o is IDictionary dict)
            {
                var jo = new JObject();
                var n = 0;
                foreach (DictionaryEntry kv in dict)
                {
                    if (n++ >= MaxItems || _budget <= 0) { jo["…"] = "truncated"; break; }
                    jo[kv.Key?.ToString() ?? "null"] = Convert(kv.Value, depth + 1);
                }
                return jo;
            }

            if (o is IEnumerable en && !(o is string))
            {
                var ja = new JArray();
                var n = 0;
                foreach (var item in en)
                {
                    if (n++ >= MaxItems || _budget <= 0) { ja.Add("…"); break; }
                    ja.Add(Convert(item, depth + 1));
                }
                return ja;
            }

            // POCO: public fields + readable properties. No $type for anonymous or
            // compiler-generated types (their names are mangled like <>f__AnonymousType0`2).
            var jobj = new JObject();
            if (!IsGeneratedName(type))
                jobj["$type"] = type.Name;
            foreach (var f in type.GetFields())
            {
                if (_budget <= 0) break;
                try { jobj[f.Name] = Convert(f.GetValue(o), depth + 1); } catch { }
            }
            foreach (var p in type.GetProperties())
            {
                if (_budget <= 0 || !p.CanRead || p.GetIndexParameters().Length > 0) continue;
                try { jobj[p.Name] = Convert(p.GetValue(o), depth + 1); } catch { }
            }
            return jobj;
        }

        public static bool IsGeneratedName(Type t)
            => t.Name.StartsWith("<>")
               || t.IsDefined(typeof(System.Runtime.CompilerServices.CompilerGeneratedAttribute), false);
    }
}
