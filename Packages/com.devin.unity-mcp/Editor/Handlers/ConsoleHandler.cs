using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace Devin.UnityMcp
{
    public static class ConsoleHandler
    {
        public static object Handle(JObject p)
        {
            if (p["clear"]?.Value<bool>() == true) LogBuffer.Clear();
            var since = p["since_cursor"]?.Value<long>() ?? 0;
            var max = p["max"]?.Value<int>() ?? 100;
            var stack = p["stacktrace"]?.Value<bool>() ?? false;
            HashSet<string> types = null;
            if (p["types"] is JArray ta)
            {
                types = new HashSet<string>();
                foreach (var t in ta) types.Add(t.Value<string>());
            }
            return LogBuffer.Read(since, types, max, stack);
        }
    }
}
