using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace Devin.UnityMcp
{
    // Compiles a snippet out-of-process with the Roslyn csc.dll bundled with the
    // Editor (EditorApplication.applicationContentsPath/DotNetSdkRoslyn + NetCoreRuntime),
    // referencing every loaded non-dynamic assembly, then LoadFrom + invoke on main thread.
    public static class RoslynRunner
    {
        static string Dotnet => Path.Combine(EditorApplication.applicationContentsPath, "NetCoreRuntime",
            Application.platform == RuntimePlatform.WindowsEditor ? "dotnet.exe" : "dotnet");
        static string Csc => Path.Combine(EditorApplication.applicationContentsPath, "DotNetSdkRoslyn", "csc.dll");

        public static string ExecDir => Path.Combine(BridgeInfoFile.DirectoryPath, "exec");

        // Called once on bridge startup; loaded DLLs may be locked, so each delete is best-effort.
        public static void CleanupExecDir()
        {
            if (!Directory.Exists(ExecDir)) return;
            foreach (var f in Directory.GetFiles(ExecDir))
            {
                try { File.Delete(f); } catch { }
            }
        }

        static string[] _refCache;
        static int _refCacheAsmCount = -1;

        // -r list of every loaded assembly's location, cached until the loaded
        // assembly count changes. Excludes snippet DLLs under ExecDir and dedupes
        // by simple name (older loads of the same snippet stay in the domain).
        static string[] ReferenceList()
        {
            var asms = AppDomain.CurrentDomain.GetAssemblies();
            if (_refCache != null && asms.Length == _refCacheAsmCount) return _refCache;
            var list = new List<string>();
            var seen = new HashSet<string>();
            foreach (var asm in asms)
            {
                if (asm.IsDynamic || string.IsNullOrEmpty(asm.Location)) continue;
                var loc = asm.Location;
                if (loc.StartsWith(ExecDir, StringComparison.OrdinalIgnoreCase)) continue;
                if (!File.Exists(loc)) continue;
                if (!seen.Add(asm.GetName().Name)) continue;
                list.Add(loc);
            }
            _refCache = list.ToArray();
            _refCacheAsmCount = asms.Length;
            return _refCache;
        }

        // Main-thread entry: writes the snippet + rsp, then compiles on a
        // background thread and marshals load+invoke back through MainThreadQueue.
        public static void RunAsync(string code, string[] usings, int timeoutMs, Deferred d)
        {
            Directory.CreateDirectory(ExecDir);
            var guid = Guid.NewGuid().ToString("N");
            var csPath = Path.Combine(ExecDir, guid + ".cs");
            var dllPath = Path.Combine(ExecDir, guid + ".dll");
            var rspPath = Path.Combine(ExecDir, guid + ".rsp");

            var sb = new StringBuilder();
            var defaultUsings = new[] { "System", "System.Linq", "System.Collections.Generic", "UnityEngine", "UnityEditor" };
            foreach (var u in defaultUsings) sb.AppendLine($"using {u};");
            if (usings != null) foreach (var u in usings) sb.AppendLine($"using {u};");
            sb.AppendLine("public static class DevinExecSnippet { public static object Run() {");
            sb.AppendLine(code);
            sb.AppendLine("} }");
            File.WriteAllText(csPath, sb.ToString());

            var rsp = new StringBuilder();
            rsp.AppendLine("-nostdlib");
            rsp.AppendLine("-noconfig");
            rsp.AppendLine("-nologo");
            rsp.AppendLine("-target:library");
            rsp.AppendLine("-langversion:latest");
            rsp.AppendLine($"\"-out:{dllPath}\"");
            foreach (var r in ReferenceList()) rsp.AppendLine($"\"-r:{r}\"");
            rsp.AppendLine($"\"{csPath}\"");
            File.WriteAllText(rspPath, rsp.ToString());

            Task.Run(() => Compile(csPath, dllPath, rspPath, timeoutMs, d));
        }

        static void Compile(string csPath, string dllPath, string rspPath, int timeoutMs, Deferred d)
        {
            var psi = new ProcessStartInfo(Dotnet, $"\"{Csc}\" \"@{rspPath}\"")
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };

            int exitCode;
            string output;
            try
            {
                using (var proc = Process.Start(psi))
                {
                    var stdoutTask = proc.StandardOutput.ReadToEndAsync();
                    var stderrTask = proc.StandardError.ReadToEndAsync();
                    if (!proc.WaitForExit(timeoutMs))
                    {
                        try { proc.Kill(); } catch { }
                        d.Fail(new McpException("timeout", "csc timed out"));
                        return;
                    }
                    exitCode = proc.ExitCode;
                    output = (stdoutTask.Result + stderrTask.Result).Trim();
                }
            }
            catch (Exception e)
            {
                d.Fail(e);
                return;
            }

            if (exitCode != 0 || !File.Exists(dllPath))
            {
                d.Complete(new JObject
                {
                    ["compiled"] = false,
                    ["compileOutput"] = output
                });
                return;
            }

            MainThreadQueue.Enqueue(() => d.Complete(LoadAndInvoke(dllPath)));
        }

        static JObject LoadAndInvoke(string dllPath)
        {
            var logStart = LogBuffer.LastId;
            object result = null;
            string exception = null;
            try
            {
                var asm = Assembly.LoadFrom(dllPath);
                var m = asm.GetType("DevinExecSnippet").GetMethod("Run", BindingFlags.Static | BindingFlags.Public);
                result = m.Invoke(null, null);
            }
            catch (TargetInvocationException tie)
            {
                exception = tie.InnerException?.ToString() ?? tie.ToString();
            }
            catch (Exception e)
            {
                exception = e.ToString();
            }

            var logs = LogBuffer.Read(logStart, null, 200, true)["entries"];
            var o = new JObject
            {
                ["compiled"] = true,
                ["result"] = JsonResult.Serialize(result),
                ["logs"] = logs
            };
            if (exception != null) o["exception"] = exception;
            return o;
        }
    }
}
