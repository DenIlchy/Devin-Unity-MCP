using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace Devin.UnityMcp
{
    public static class BridgeInfoFile
    {
        public static string DirectoryPath => Path.Combine(
            Directory.GetParent(Application.dataPath).FullName, "Library", "DevinMCP");

        public static string InfoPath => Path.Combine(DirectoryPath, "bridge.json");

        public static int DomainGeneration
        {
            get => SessionState.GetInt("DevinMcp.DomainGeneration", 0);
            set => SessionState.SetInt("DevinMcp.DomainGeneration", value);
        }

        // Stable port derived from the project path, in 47000-47999.
        public static int PreferredPort(string projectPath)
        {
            using (var md5 = MD5.Create())
            {
                var hash = md5.ComputeHash(Encoding.UTF8.GetBytes(projectPath.ToLowerInvariant()));
                return 47000 + (Math.Abs(BitConverter.ToInt32(hash, 0)) % 1000);
            }
        }

        public static void Write(int port, string token)
        {
            Directory.CreateDirectory(DirectoryPath);
            var json = new JObject
            {
                ["port"] = port,
                ["token"] = token,
                ["pid"] = System.Diagnostics.Process.GetCurrentProcess().Id,
                ["unityVersion"] = Application.unityVersion,
                ["projectPath"] = Directory.GetParent(Application.dataPath).FullName,
                ["domainGeneration"] = DomainGeneration
            };
            File.WriteAllText(InfoPath, json.ToString());
        }

        public static void Delete()
        {
            try { if (File.Exists(InfoPath)) File.Delete(InfoPath); } catch { }
        }
    }
}
