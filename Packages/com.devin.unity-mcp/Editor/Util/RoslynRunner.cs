using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text;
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
        static string Dotnet => Path.Combine(EditorApplication.applicationContentsPath, "NetCoreRuntime", "dotnet.exe");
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

        public static JObject Run(string code, string[] usings, int timeoutMs)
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
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (asm.IsDynamic || string.IsNullOrEmpty(asm.Location)) continue;
                if (!File.Exists(asm.Location)) continue;
                rsp.AppendLine($"\"-r:{asm.Location}\"");
            }
            rsp.AppendLine($"\"{csPath}\"");
            File.WriteAllText(rspPath, rsp.ToString());

            var psi = new ProcessStartInfo(Dotnet, $"\"{Csc}\" \"@{rspPath}\"")
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };

            var proc = Process.Start(psi);
            var stdoutTask = proc.StandardOutput.ReadToEndAsync();
            var stderrTask = proc.StandardError.ReadToEndAsync();
            if (!proc.WaitForExit(timeoutMs))
            {
                try { proc.Kill(); } catch { }
                throw new McpException("timeout", "csc timed out");
            }
            var stdout = stdoutTask.Result;
            var stderr = stderrTask.Result;

            if (proc.ExitCode != 0 || !File.Exists(dllPath))
            {
                return new JObject
                {
                    ["compiled"] = false,
                    ["compileOutput"] = (stdout + stderr).Trim()
                };
            }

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
