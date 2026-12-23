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
            if (enabled) { Start(); }
            else { Stop(); BridgeInfoFile.Delete(); }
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
            EditorApplication.quitting += () => { Stop(); BridgeInfoFile.Delete(); };
            EditorApplication.delayCall += Start;
            EditorApplication.update += EnsureRunning;
            EditorApplication.update += WatchdogDeferreds;
        }

        static readonly System.Collections.Generic.List<Deferred> _pendingDeferreds = new System.Collections.Generic.List<Deferred>();

        // Fails Deferreds whose deadline passed; prunes finished ones.
        static void WatchdogDeferreds()
        {
            if (_pendingDeferreds.Count == 0) return;
            var now = DateTime.UtcNow;
            lock (_pendingDeferreds)
            {
                for (var i = _pendingDeferreds.Count - 1; i >= 0; i--)
                {
                    var d = _pendingDeferreds[i];
                    if (d.Done) { _pendingDeferreds.RemoveAt(i); continue; }
                    if (d.Expired(now))
                    {
                        _pendingDeferreds.RemoveAt(i);
                        d.Fail(new McpException("timeout", "request deadline exceeded"));
                    }
                }
            }
        }

        static double _lastCheck;
        static bool _startAttempted;
        static bool _bindFailed;

        // Stays quiet until Start has run once; retries a dead listener every
        // 30s without spamming (Start logs only on failure-state changes).
        static void EnsureRunning()
        {
            if (!Enabled || Running || !_startAttempted) return;
            if (EditorApplication.timeSinceStartup - _lastCheck < 30) return;
            _lastCheck = EditorApplication.timeSinceStartup;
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
            _startAttempted = true;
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
                if (!_bindFailed)
                {
                    _bindFailed = true;
                    Debug.LogError("[DevinMCP] Could not bind HttpListener on any port.");
                }
                return;
            }
            _bindFailed = false;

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
                    object result = null;
                    Exception dispatchError = null;
                    try
                    {
                        result = Handlers.Dispatch(tool, prm);
                    }
                    catch (Exception e)
                    {
                        dispatchError = e;
                    }

                    // Async handlers return a Deferred; the response is sent
                    // whenever it completes (possibly off the main thread).
                    if (dispatchError == null && result is Deferred d)
                    {
                        lock (_pendingDeferreds) _pendingDeferreds.Add(d);
                        d.OnDone((r, ex) => MainThreadQueue.Enqueue(() => Finish(ctx, tool, sw, r, ex)));
                        return;
                    }
                    Finish(ctx, tool, sw, result, dispatchError);
                });
            }
            catch (Exception e)
            {
                try { Respond(ctx, 500, Protocol.Err("internal", e.ToString())); } catch { }
            }
        }

        static void Finish(HttpListenerContext ctx, string tool, System.Diagnostics.Stopwatch sw, object result, Exception ex)
        {
            JObject resp;
            string errCode = null;
            if (ex == null)
            {
                resp = Protocol.Ok(result);
            }
            else if (ex is McpException me)
            {
                errCode = me.Code;
                resp = Protocol.Err(me.Code, me.Message);
            }
            else
            {
                errCode = "internal";
                resp = Protocol.Err("internal", ex.ToString());
            }
            sw.Stop();
            RequestLog.Record(tool, sw.ElapsedMilliseconds, errCode == null, errCode);
            resp["gen"] = BridgeInfoFile.DomainGeneration;
            Respond(ctx, 200, resp);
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
