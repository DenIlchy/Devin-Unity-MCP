using System.IO;
using Newtonsoft.Json.Linq;

namespace Devin.UnityMcp
{
    public class DevinConfigResult
    {
        public bool Found;
        public string File;            // which config file contained the unity entry
        public string ServerPath;      // resolved absolute path of args[0]
        public bool ServerPathExists;
        public string Error;
    }

    // Inspects .devin/mcp_config(.local).json for an mcpServers.unity entry.
    // Local file wins over the committed one. Pure static — unit-testable.
    public static class DevinConfigInspector
    {
        public static DevinConfigResult Inspect(string projectRoot)
        {
            var result = new DevinConfigResult();
            foreach (var name in new[] { "mcp_config.local.json", "mcp_config.json" })
            {
                var path = Path.Combine(projectRoot, ".devin", name);
                if (!System.IO.File.Exists(path)) continue;
                JObject config;
                try { config = JObject.Parse(System.IO.File.ReadAllText(path)); }
                catch (System.Exception e)
                {
                    result.Error = $"malformed JSON in {name}: {e.Message}";
                    continue;
                }
                var unity = config["mcpServers"]?["unity"] as JObject;
                if (unity == null) continue;

                result.Found = true;
                result.File = name;
                var arg0 = unity["args"] is JArray args && args.Count > 0 ? args[0].Value<string>() : null;
                if (string.IsNullOrEmpty(arg0))
                {
                    result.Error = "unity server entry has no args[0]";
                    return result;
                }
                var resolved = Path.IsPathRooted(arg0) ? arg0 : Path.GetFullPath(Path.Combine(projectRoot, arg0));
                result.ServerPath = resolved;
                result.ServerPathExists = System.IO.File.Exists(resolved);
                if (!result.ServerPathExists) result.Error = $"server bundle not found: {resolved}";
                return result;
            }
            if (result.Error == null) result.Error = "no unity server in .devin/mcp_config(.local).json";
            return result;
        }
    }
}
