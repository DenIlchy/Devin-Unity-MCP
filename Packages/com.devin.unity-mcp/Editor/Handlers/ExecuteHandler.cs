using Newtonsoft.Json.Linq;

namespace Devin.UnityMcp
{
    public static class ExecuteHandler
    {
        public static object Handle(JObject p)
        {
            var code = p["code"]?.Value<string>();
            if (string.IsNullOrEmpty(code)) throw new McpException("bad_params", "code is required");
            var usings = p["usings"] is JArray ua ? ua.ToObject<string[]>() : null;
            var timeout = p["timeout"]?.Value<int>() ?? 30000;
            var d = new Deferred(timeout + 5000);
            RoslynRunner.RunAsync(code, usings, timeout, d);
            return d;
        }
    }
}
