using System;
using System.IO;
using System.Net;
using System.Text;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace Devin.UnityMcp
{
    [InitializeOnLoad]
    public static class BridgeServer
    {
        const string EnabledPrefKey = "DevinMcp.BridgeEnabled";

        static HttpListener _listener;
        static string _token;
        static int _port;

        public static int Port => _port;
        public static string Token => _token;
        public static bool Running => _listener != null && _listener.IsListening;
        public static DateTime StartedAtUtc { get; private set; }

        public static bool Enabled
        {
            get => EditorPrefs.GetBool(EnabledPrefKey, true);
            set => EditorPrefs.SetBool(EnabledPrefKey, value);
        }

        public static void SetEnabled(bool enabled)
        {
            Enabled = enabled;
            if (enabled) Start();
            else Stop();
        }

        static BridgeServer()
        {
            BridgeInfoFile.DomainGeneration++;
            LogBuffer.EnsureInitialized();
            CompileMessageStore.EnsureInitialized();
            TestRunStore.EnsureInitialized();
            RequestLog.EnsureInitialized();
            RoslynRunner.CleanupExecDir();

            AssemblyReloadEvents.beforeAssemblyReload += Stop;
            EditorApplication.quitting += Stop;
            EditorApplication.delayCall += Start;
            EditorApplication.update += EnsureRunning;
        }

        static double _lastCheck;
        static void EnsureRunning()
        {
            if (!Enabled || Running) return;
            if (EditorApplication.timeSinceStartup - _lastCheck < 2) return;
            _lastCheck = EditorApplication.timeSinceStartup;
            Debug.LogWarning("[DevinMCP] Listener not running — restarting bridge");
            Start();
        }

        [MenuItem("Tools/Devin MCP/Restart Bridge")]
        public static void Restart()
        {
            Stop();
            Start();
        }

        public static void Start()
        {
            if (!Enabled || Running) return;
            _token = Guid.NewGuid().ToString("N");
            var projectPath = Directory.GetParent(Application.dataPath).FullName;
            var preferred = BridgeInfoFile.PreferredPort(projectPath);

            for (var p = preferred; p < preferred + 100; p++)
            {
                try
                {
                    var l = new HttpListener();
                    l.Prefixes.Add($"http://127.0.0.1:{p}/");
                    l.Start();
                    _listener = l;
                    _port = p;
                    break;
                }
                catch (HttpListenerException) { }
            }

            if (_listener == null)
            {
                Debug.LogError("[DevinMCP] Could not bind HttpListener on any port.");
                return;
            }

            BridgeInfoFile.Write(_port, _token);
            StartedAtUtc = DateTime.UtcNow;
            BeginAccept();
            Debug.Log($"[DevinMCP] Bridge listening on http://127.0.0.1:{_port} (gen {BridgeInfoFile.DomainGeneration})");
        }

        public static void Stop()
        {
            try { _listener?.Stop(); } catch { }
            try { _listener?.Close(); } catch { }
            _listener = null;
        }

        static void BeginAccept()
        {
            try { _listener.BeginGetContext(OnContext, null); }
            catch { }
        }

        static void OnContext(IAsyncResult ar)
        {
            HttpListenerContext ctx;
            try { ctx = _listener.EndGetContext(ar); }
            catch { return; }
            BeginAccept();

            try
            {
                if (ctx.Request.HttpMethod == "GET" && ctx.Request.Url.AbsolutePath == "/health")
                {
                    Respond(ctx, 200, Protocol.Ok(new { status = "up" }));
                    return;
                }

                if (ctx.Request.Headers["X-Devin-Token"] != _token)
                {
                    Respond(ctx, 401, Protocol.Err("unauthorized", "bad or missing X-Devin-Token"));
                    return;
                }

                if (ctx.Request.HttpMethod == "POST" && ctx.Request.Url.AbsolutePath == "/heartbeat")
                {
                    string hb;
                    using (var sr = new StreamReader(ctx.Request.InputStream, Encoding.UTF8))
                        hb = sr.ReadToEnd();
                    ClientRegistry.Heartbeat(JObject.Parse(hb));
                    var hbResp = new JObject { ["ok"] = true, ["gen"] = BridgeInfoFile.DomainGeneration };
                    Respond(ctx, 200, hbResp);
                    return;
                }

                if (ctx.Request.HttpMethod != "POST" || ctx.Request.Url.AbsolutePath != "/command")
                {
                    Respond(ctx, 404, Protocol.Err("not_found", "expected POST /command"));
                    return;
                }

                string body;
                using (var sr = new StreamReader(ctx.Request.InputStream, Encoding.UTF8))
                    body = sr.ReadToEnd();

                var req = JObject.Parse(body);
                var tool = req["tool"]?.Value<string>();
                var prm = req["params"] as JObject ?? new JObject();

                if (string.IsNullOrEmpty(tool))
                {
                    Respond(ctx, 400, Protocol.Err("bad_request", "missing tool"));
                    return;
                }

                MainThreadQueue.Enqueue(() =>
                {
                    var sw = System.Diagnostics.Stopwatch.StartNew();
                    JObject resp;
                    string errCode = null;
                    try
                    {
                        var result = Handlers.Dispatch(tool, prm);
                        resp = Protocol.Ok(result);
                    }
                    catch (McpException me)
                    {
                        errCode = me.Code;
                        resp = Protocol.Err(me.Code, me.Message);
                    }
                    catch (Exception e)
                    {
                        errCode = "internal";
                        resp = Protocol.Err("internal", e.ToString());
                    }
                    sw.Stop();
                    RequestLog.Record(tool, sw.ElapsedMilliseconds, errCode == null, errCode);
                    resp["gen"] = BridgeInfoFile.DomainGeneration;
                    Respond(ctx, 200, resp);
                });
            }
            catch (Exception e)
            {
                try { Respond(ctx, 500, Protocol.Err("internal", e.ToString())); } catch { }
            }
        }

        static void Respond(HttpListenerContext ctx, int status, JObject body)
        {
            try
            {
                var bytes = Encoding.UTF8.GetBytes(body.ToString(Newtonsoft.Json.Formatting.None));
                ctx.Response.StatusCode = status;
                ctx.Response.ContentType = "application/json";
                ctx.Response.ContentLength64 = bytes.Length;
                ctx.Response.OutputStream.Write(bytes, 0, bytes.Length);
                ctx.Response.OutputStream.Close();
            }
            catch { }
        }
    }
}
