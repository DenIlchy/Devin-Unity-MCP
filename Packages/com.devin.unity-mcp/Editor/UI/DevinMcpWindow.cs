using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Devin.UnityMcp
{
    public class DevinMcpWindow : EditorWindow
    {
        [MenuItem("Tools/Devin MCP/Connection Window")]
        [MenuItem("Window/Devin MCP")]
        public static void Open() => GetWindow<DevinMcpWindow>("Devin MCP");

        // Setup checklist widgets
        Label _nodeIcon, _nodeText; Button _nodeFix;
        Label _bundleIcon, _bundleText;
        Label _configIcon, _configText; Button _configFix, _configCopy;
        Label _bridgeIcon, _bridgeText; Button _bridgeFix;
        Label _throttleIcon, _throttleText; Button _throttleFix;

        // Bridge section
        Label _pill, _url, _gen, _uptime, _token;
        Toggle _autoStart;

        // Clients + request log
        Label _clientsHeader, _clientsHint, _logTotals;
        VisualElement _clientsList, _logList;

        // Self-test
        Button _selfTestButton;
        Label[] _steps = new Label[4];
        bool _selfTestRunning;

        // Async node probe
        volatile bool _nodeChecked;
        volatile string _nodeVersion;
        volatile string _nodeError;

        // Caches: config/bundle inspection (5s or on focus), log and client
        // list rebuilds keyed on RequestLog.Version / client signature.
        DevinConfigResult _cfgCache;
        bool _bundleOkCache;
        string _bundlePathCache;
        DateTime _inspectTime = DateTime.MinValue;
        int _logVersion = -1;
        string _clientSig;
        DateTime _clientsRebuilt = DateTime.MinValue;

        string ProjectRoot => Directory.GetParent(Application.dataPath).FullName;

        public void CreateGUI()
        {
            var uss = LoadStyleSheet();
            var scroll = new ScrollView();
            scroll.AddToClassList("window-root");
            if (uss != null) scroll.styleSheets.Add(uss);

            scroll.Add(BuildChecklist());
            scroll.Add(BuildBridge());
            scroll.Add(BuildClients());
            scroll.Add(BuildSelfTest());
            rootVisualElement.Add(scroll);

            rootVisualElement.schedule.Execute(Refresh).Every(1000);
            ProbeNodeAsync();
            Refresh();
        }

        StyleSheet LoadStyleSheet()
        {
            var info = UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(DevinMcpWindow).Assembly);
            if (info == null) return null;
            return AssetDatabase.LoadAssetAtPath<StyleSheet>(info.assetPath + "/Editor/UI/DevinMcpWindow.uss");
        }

        static VisualElement Row(params VisualElement[] items)
        {
            var r = new VisualElement();
            r.AddToClassList("row");
            foreach (var i in items) r.Add(i);
            return r;
        }

        static Label Icon() { var l = new Label("…"); l.AddToClassList("status-icon"); return l; }
        static Label Grow(string t = "") { var l = new Label(t); l.AddToClassList("row-label"); return l; }
        static Button Btn(string t, Action onClick) { var b = new Button(onClick) { text = t }; b.AddToClassList("fix-button"); return b; }

        VisualElement BuildChecklist()
        {
            var f = new Foldout { text = "Setup checklist", value = true };
            f.AddToClassList("section");
            _nodeIcon = Icon(); _nodeText = Grow("Node.js: checking…"); _nodeFix = Btn("Get Node.js", () => Application.OpenURL("https://nodejs.org"));
            f.Add(Row(_nodeIcon, _nodeText, _nodeFix));
            _bundleIcon = Icon(); _bundleText = Grow();
            f.Add(Row(_bundleIcon, _bundleText));
            _configIcon = Icon(); _configText = Grow();
            _configFix = Btn("Write local config", () => McpConfigWriter.WriteConfig());
            _configCopy = Btn("Copy config JSON", CopyConfigJson);
            f.Add(Row(_configIcon, _configText, _configFix, _configCopy));
            _bridgeIcon = Icon(); _bridgeText = Grow();
            _bridgeFix = Btn("Start bridge", () => BridgeServer.SetEnabled(true));
            f.Add(Row(_bridgeIcon, _bridgeText, _bridgeFix));
            _throttleIcon = Icon(); _throttleText = Grow();
            _throttleFix = Btn("Set No Throttling", () => EditorThrottle.DisableThrottling());
            f.Add(Row(_throttleIcon, _throttleText, _throttleFix));
            return f;
        }

        VisualElement BuildBridge()
        {
            var f = new Foldout { text = "Bridge", value = true };
            f.AddToClassList("section");
            _pill = new Label("Stopped");
            _pill.AddToClassList("pill");
            _url = Grow(""); _url.AddToClassList("mono");
            f.Add(Row(_pill, _url));
            _gen = Grow(); _uptime = Grow();
            f.Add(Row(new Label("Domain gen:"), _gen));
            f.Add(Row(new Label("Uptime:"), _uptime));
            _token = Grow(); _token.AddToClassList("mono");
            f.Add(Row(new Label("Token:"), _token, Btn("Copy", () => EditorGUIUtility.systemCopyBuffer = BridgeServer.Token ?? "")));
            f.Add(Row(
                Btn("Start", () => BridgeServer.Start()),
                Btn("Stop", () => BridgeServer.SetEnabled(false)),
                Btn("Restart", () => BridgeServer.Restart()),
                _autoStart = new Toggle("Auto-start bridge") { value = BridgeServer.Enabled }));
            _autoStart.RegisterValueChangedCallback(e => BridgeServer.SetEnabled(e.newValue));
            return f;
        }

        VisualElement BuildClients()
        {
            var f = new Foldout { text = "AI clients", value = true };
            f.AddToClassList("section");
            _clientsHeader = new Label("Connected: 0");
            _clientsHint = new Label("No AI connected. Start a Devin CLI session in this project folder; it launches the server from .devin/mcp_config.json.");
            _clientsHint.AddToClassList("hint");
            f.Add(_clientsHeader);
            f.Add(_clientsHint);
            _clientsList = new VisualElement();
            f.Add(_clientsList);
            var div = new VisualElement(); div.AddToClassList("divider"); f.Add(div);
            _logTotals = Grow();
            f.Add(Row(new Label("Request log"), _logTotals, Btn("Clear log", () => RequestLog.Clear())));
            _logList = new VisualElement();
            f.Add(_logList);
            return f;
        }

        VisualElement BuildSelfTest()
        {
            var f = new Foldout { text = "Self-test", value = true };
            f.AddToClassList("section");
            _selfTestButton = new Button(RunSelfTest) { text = "Run self-test" };
            f.Add(_selfTestButton);
            var names = new[] { "node spawn", "handshake", "tools/list", "unity_state round-trip" };
            for (var i = 0; i < 4; i++)
            {
                _steps[i] = new Label($"… {names[i]}");
                _steps[i].AddToClassList("status-pending");
                var r = new VisualElement(); r.AddToClassList("step-row"); r.Add(_steps[i]);
                f.Add(r);
            }
            return f;
        }

        void SetStatus(Label icon, Label text, bool? ok, string msg)
        {
            icon.text = ok == null ? "…" : ok.Value ? "✓" : "✗";
            icon.ClearClassList();
            icon.AddToClassList("status-icon");
            icon.AddToClassList(ok == null ? "status-pending" : ok.Value ? "status-ok" : "status-err");
            text.text = msg;
        }

        void Refresh()
        {
            // 1. Node.js
            if (!_nodeChecked) SetStatus(_nodeIcon, _nodeText, null, "Node.js: checking…");
            else if (_nodeVersion != null) SetStatus(_nodeIcon, _nodeText, true, $"Node.js {_nodeVersion} on PATH");
            else SetStatus(_nodeIcon, _nodeText, false, $"Node.js not found on PATH ({_nodeError})");
            _nodeFix.style.display = _nodeChecked && _nodeVersion == null ? DisplayStyle.Flex : DisplayStyle.None;

            // Config + bundle inspection is filesystem IO — cache for 5s.
            if ((DateTime.UtcNow - _inspectTime).TotalSeconds > 5)
            {
                _inspectTime = DateTime.UtcNow;
                _bundleOkCache = McpConfigWriter.TryFindServerEntry(out _bundlePathCache);
                _cfgCache = DevinConfigInspector.Inspect(ProjectRoot);
            }

            // 2. Server bundle
            var bundleOk = _bundleOkCache;
            var bundlePath = _bundlePathCache;
            SetStatus(_bundleIcon, _bundleText, bundleOk,
                bundleOk ? $"Server bundle: {bundlePath}" : "Server bundle missing — run `npm ci && npm run build` in Server~");

            // 3. Devin config
            var cfg = _cfgCache;
            SetStatus(_configIcon, _configText, cfg.Found && cfg.ServerPathExists,
                cfg.Found
                    ? $"Config: {_configTextShort(cfg)}"
                    : cfg.Error ?? "no unity server configured");
            _configFix.style.display = cfg.Found && cfg.ServerPathExists ? DisplayStyle.None : DisplayStyle.Flex;
            _configCopy.style.display = cfg.Found ? DisplayStyle.Flex : DisplayStyle.None;

            // 4. Bridge
            var running = BridgeServer.Running;
            SetStatus(_bridgeIcon, _bridgeText, running, running ? $"Bridge running on port {BridgeServer.Port}" : "Bridge not running");
            _bridgeFix.style.display = running ? DisplayStyle.None : DisplayStyle.Flex;

            // 5. Editor throttling
            var throttled = EditorThrottle.IsThrottled;
            SetStatus(_throttleIcon, _throttleText, !throttled,
                throttled
                    ? "Interaction Mode is throttled — agent requests are slow while Unity is unfocused"
                    : "No Throttling — requests stay fast when unfocused");
            _throttleFix.style.display = throttled ? DisplayStyle.Flex : DisplayStyle.None;

            // Bridge section
            _pill.text = running ? "Running" : "Stopped";
            _pill.ClearClassList();
            _pill.AddToClassList("pill");
            _pill.AddToClassList(running ? "pill-running" : "pill-stopped");
            _url.text = running ? $"http://127.0.0.1:{BridgeServer.Port}" : "—";
            _gen.text = BridgeInfoFile.DomainGeneration.ToString();
            _uptime.text = running ? (DateTime.UtcNow - BridgeServer.StartedAtUtc).ToString(@"hh\:mm\:ss") : "—";
            var t = BridgeServer.Token ?? "";
            _token.text = t.Length >= 4 ? "••••" + t.Substring(t.Length - 4) : "—";
            _autoStart.SetValueWithoutNotify(BridgeServer.Enabled);

            // Clients
            var clients = ClientRegistry.Connected();
            _clientsHeader.text = $"Connected: {clients.Count}";
            _clientsHint.style.display = clients.Count == 0 ? DisplayStyle.Flex : DisplayStyle.None;
            var sig = string.Join("|", clients.Select(c => $"{c.Pid}:{c.ClientName}:{c.ClientVersion}"));
            if (sig != _clientSig || (DateTime.UtcNow - _clientsRebuilt).TotalSeconds > 5)
            {
                _clientSig = sig;
                _clientsRebuilt = DateTime.UtcNow;
                _clientsList.Clear();
                foreach (var c in clients)
                {
                    var ago = (int)(DateTime.UtcNow - c.LastSeenUtc).TotalSeconds;
                    var row = Row(Grow($"{c.ClientName} {c.ClientVersion}"), new Label($"pid {c.Pid}"), new Label($"last seen {ago}s ago"));
                    _clientsList.Add(row);
                }
            }

            // Request log (most recent first, max 20) — rebuilt only when it changed.
            _logTotals.text = $"total {RequestLog.Total}, errors {RequestLog.Errors}";
            if (RequestLog.Version != _logVersion)
            {
                _logVersion = RequestLog.Version;
                var entries = RequestLog.Snapshot();
                _logList.Clear();
                for (var i = entries.Count - 1; i >= 0 && entries.Count - i <= 20; i--)
                {
                    var e = entries[i];
                    var tool = new Label(e.Tool); tool.AddToClassList("log-tool");
                    var status = new Label(e.Ok ? "ok" : e.ErrorCode ?? "err");
                    status.AddToClassList(e.Ok ? "log-ok" : "log-err");
                    var row = new VisualElement(); row.AddToClassList("log-row");
                    row.Add(new Label(e.TimeUtc)); row.Add(tool); row.Add(new Label($"{e.DurationMs}ms")); row.Add(status);
                    _logList.Add(row);
                }
            }
        }

        void OnFocus() => _inspectTime = DateTime.MinValue;

        string _configTextShort(DevinConfigResult cfg)
            => $"{cfg.File} → {(cfg.ServerPathExists ? cfg.ServerPath : cfg.Error)}";

        void CopyConfigJson()
        {
            var cfg = DevinConfigInspector.Inspect(ProjectRoot);
            if (!cfg.Found) return;
            var path = Path.Combine(ProjectRoot, ".devin", cfg.File);
            var config = JObject.Parse(File.ReadAllText(path));
            var entry = config["mcpServers"]?["unity"];
            EditorGUIUtility.systemCopyBuffer =
                new JObject { ["mcpServers"] = new JObject { ["unity"] = entry } }.ToString(Newtonsoft.Json.Formatting.Indented);
        }

        void ProbeNodeAsync()
        {
            Task.Run(() =>
            {
                try
                {
                    var psi = new ProcessStartInfo("node", "--version")
                    { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true };
                    using var p = Process.Start(psi);
                    var outTask = p.StandardOutput.ReadToEndAsync();
                    var errTask = p.StandardError.ReadToEndAsync();
                    p.WaitForExit(5000);
                    var v = outTask.Result.Trim();
                    _nodeVersion = p.ExitCode == 0 && v.StartsWith("v") ? v : null;
                    _nodeError = _nodeVersion == null ? $"exit {p.ExitCode}: {v} {errTask.Result.Trim()}" : null;
                }
                catch (Exception e) { _nodeError = e.Message; }
                _nodeChecked = true;
            });
        }

        void Step(int i, string state, string detail, long ms = 0)
        {
            var idx = i;
            MainThreadQueue.Enqueue(() =>
            {
                var l = _steps[idx];
                l.ClearClassList();
                l.AddToClassList(state == "ok" ? "status-ok" : state == "fail" ? "status-err" : "status-pending");
                var mark = state == "ok" ? "✓" : state == "fail" ? "✗" : "…";
                var names = new[] { "node spawn", "handshake", "tools/list", "unity_state round-trip" };
                l.text = $"{mark} {names[idx]}{(ms > 0 ? $" ({ms}ms)" : "")}{(detail != null ? $" — {detail}" : "")}";
            });
        }

        // Runs entirely off the main thread; UI updates marshal through MainThreadQueue.
        public void RunSelfTest()
        {
            if (_selfTestRunning) return;
            _selfTestRunning = true;
            _selfTestButton.SetEnabled(false);
            for (var i = 0; i < 4; i++) Step(i, "pending", null);

            // PackageInfo is main-thread only — resolve the bundle here, before the Task.
            var bundleResolved = McpConfigWriter.TryFindServerEntry(out var bundle);
            var projectRoot = ProjectRoot;

            Task.Run(async () =>
            {
                Process proc = null;
                try
                {
                    var sw = Stopwatch.StartNew();
                    if (!bundleResolved)
                        throw new Exception("server bundle missing — run `npm ci && npm run build` in Server~");
                    var psi = new ProcessStartInfo("node", $"\"{bundle}\"")
                    {
                        UseShellExecute = false,
                        RedirectStandardInput = true,
                        RedirectStandardOutput = true,
                        RedirectStandardError = true,
                        CreateNoWindow = true
                    };
                    psi.Environment["UNITY_PROJECT_PATH"] = projectRoot;
                    proc = Process.Start(psi);
                    Step(0, "ok", $"pid {proc.Id}", sw.ElapsedMilliseconds);

                    var stdin = proc.StandardInput;
                    var stdout = proc.StandardOutput;
                    var nextId = 0;
                    var deadline = DateTime.UtcNow.AddSeconds(20);

                    Task<JObject> Send(JObject msg)
                    {
                        var id = ++nextId;
                        msg["jsonrpc"] = "2.0";
                        msg["id"] = id;
                        stdin.WriteLine(msg.ToString(Newtonsoft.Json.Formatting.None));
                        stdin.Flush();
                        return ReadForId(stdout, id, deadline);
                    }

                    // step 2: handshake
                    sw.Restart();
                    var init = await Send(new JObject
                    {
                        ["method"] = "initialize",
                        ["params"] = new JObject
                        {
                            ["protocolVersion"] = "2024-11-05",
                            ["capabilities"] = new JObject(),
                            ["clientInfo"] = new JObject { ["name"] = "unity-self-test", ["version"] = "0" }
                        }
                    });
                    var serverInfo = init["result"]?["serverInfo"];
                    Step(1, "ok", $"{serverInfo?["name"]} {serverInfo?["version"]}", sw.ElapsedMilliseconds);
                    stdin.WriteLine(new JObject { ["jsonrpc"] = "2.0", ["method"] = "notifications/initialized" }.ToString(Newtonsoft.Json.Formatting.None));
                    stdin.Flush();

                    // step 3: tools/list
                    sw.Restart();
                    var list = await Send(new JObject { ["method"] = "tools/list" });
                    var tools = list["result"]?["tools"] as JArray;
                    if (tools == null || tools.Count == 0 || !tools.Any(t => t["name"]?.Value<string>() == "unity_state"))
                    {
                        var names2 = tools == null ? "none" : string.Join(", ", tools.Select(t => t["name"].Value<string>()));
                        throw new Exception($"tool list missing unity_state (got {tools?.Count ?? 0}): {names2}");
                    }
                    Step(2, "ok", $"{tools.Count} tools", sw.ElapsedMilliseconds);

                    // step 4: unity_state
                    sw.Restart();
                    var st = await Send(new JObject
                    {
                        ["method"] = "tools/call",
                        ["params"] = new JObject { ["name"] = "unity_state", ["arguments"] = new JObject() }
                    });
                    var isErr = st["result"]?["isError"]?.Value<bool>() == true;
                    if (isErr) throw new Exception(st["result"]?["content"]?[0]?["text"]?.Value<string>() ?? "unity_state failed");
                    Step(3, "ok", null, sw.ElapsedMilliseconds);
                }
                catch (Exception e)
                {
                    MainThreadQueue.Enqueue(() =>
                    {
                        // mark the first still-pending step as failed
                        foreach (var l in _steps)
                        {
                            if (!l.text.StartsWith("…")) continue;
                            l.ClearClassList();
                            l.AddToClassList("status-err");
                            l.text = $"✗ {l.text.Substring(2)} — {e.Message}";
                            break;
                        }
                    });
                }
                finally
                {
                    try { proc?.Kill(); } catch { }
                    _selfTestRunning = false;
                    MainThreadQueue.Enqueue(() => _selfTestButton?.SetEnabled(true));
                }
            });
        }

        static async Task<JObject> ReadForId(StreamReader stdout, int id, DateTime deadline)
        {
            while (DateTime.UtcNow < deadline)
            {
                var lineTask = stdout.ReadLineAsync();
                var done = await Task.WhenAny(lineTask, Task.Delay(500));
                if (done != lineTask) continue;
                var line = lineTask.Result;
                if (line == null) throw new Exception("server closed stdout");
                if (string.IsNullOrWhiteSpace(line)) continue;
                var msg = JObject.Parse(line);
                if (msg["id"]?.Value<int>() == id) return msg;
            }
            throw new TimeoutException("self-test timed out");
        }
    }
}
