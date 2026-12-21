using System.IO;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace Devin.UnityMcp
{
    public static class McpConfigWriter
    {
        [MenuItem("Tools/Devin MCP/Write .devin/mcp_config.local.json")]
        public static void WriteConfig()
        {
            var projectRoot = Directory.GetParent(Application.dataPath).FullName;
            var devinDir = Path.Combine(projectRoot, ".devin");
            Directory.CreateDirectory(devinDir);

            // Absolute path to dist/index.js: resolved via PackageInfo because
            // PackageCache (git) installs include a hash. mcp_config.local.json is
            // gitignored (machine-specific absolute path) — never touch the
            // committed mcp_config.json.
            var serverJs = FindServerEntry();
            var path = Path.Combine(devinDir, "mcp_config.local.json");
            JObject config;
            try { config = File.Exists(path) ? JObject.Parse(File.ReadAllText(path)) : new JObject(); }
            catch { config = new JObject(); }
            var servers = config["mcpServers"] as JObject ?? new JObject();
            servers["unity"] = new JObject
            {
                ["command"] = "node",
                ["args"] = new JArray(serverJs),
                ["env"] = new JObject { ["UNITY_PROJECT_PATH"] = projectRoot }
            };
            config["mcpServers"] = servers;
            File.WriteAllText(path, config.ToString(Newtonsoft.Json.Formatting.Indented));
            Debug.Log($"[DevinMCP] Wrote {path}\n  server: {serverJs}");
            EditorUtility.RevealInFinder(path);
        }

        [MenuItem("Tools/Devin MCP/Show Status")]
        public static void ShowStatus()
        {
            var info = BridgeInfoFile.InfoPath;
            var msg = BridgeServer.Running
                ? $"Bridge: http://127.0.0.1:{BridgeServer.Port} (running)\nInfo: {info}"
                : $"Bridge not running.\nInfo: {info}";
            EditorUtility.DisplayDialog("Devin MCP", msg, "OK");
        }

        static string FindServerEntry()
        {
            var info = UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(McpConfigWriter).Assembly);
            if (info == null)
                throw new McpException("internal", "could not resolve package info for DevinMcp.Editor");
            var serverJs = Path.Combine(info.resolvedPath, "Server~", "dist", "index.js");
            if (!File.Exists(serverJs))
                throw new McpException("not_found", $"MCP server bundle missing at {serverJs} — run `npm ci && npm run build` in Server~");
            return serverJs;
        }
    }
}
