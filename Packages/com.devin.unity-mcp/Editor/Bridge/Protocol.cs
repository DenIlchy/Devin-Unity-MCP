using Newtonsoft.Json.Linq;

namespace Devin.UnityMcp
{
    // Wire protocol: POST /command {"tool": string, "params": {...}}
    // -> {"ok":true,"result":...} or {"ok":false,"error":{"code","message"}}
    // GET /health -> {"ok":true} (no token required)
    public static class Protocol
    {
        public static JObject Ok(object result)
        {
            return new JObject
            {
                ["ok"] = true,
                ["result"] = result == null ? JValue.CreateNull() : JToken.FromObject(result)
            };
        }

        public static JObject Err(string code, string message)
        {
            return new JObject
            {
                ["ok"] = false,
                ["error"] = new JObject { ["code"] = code, ["message"] = message }
            };
        }
    }

    public class McpException : System.Exception
    {
        public string Code { get; }
        public McpException(string code, string message) : base(message) { Code = code; }
    }
}
