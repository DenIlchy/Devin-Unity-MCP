using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using UnityEditor;

namespace Devin.UnityMcp
{
    public struct RequestLogEntry
    {
        public string TimeUtc; // HH:mm:ss
        public string Tool;
        public long DurationMs;
        public bool Ok;
        public string ErrorCode;
    }

    // Ring buffer (last 50) of bridge commands + totals, persisted to SessionState
    // on domain reload only — never per request.
    public static class RequestLog
    {
        public const int Capacity = 50;
        const string KeyEntries = "DevinMcp.RequestLog";
        const string KeyTotal = "DevinMcp.RequestTotal";
        const string KeyErrors = "DevinMcp.RequestErrors";

        // Poll tools count toward totals but stay out of the ring.
        static readonly HashSet<string> Quiet = new HashSet<string> { "state", "test_result", "compile_result" };

        static readonly LinkedList<RequestLogEntry> _entries = new LinkedList<RequestLogEntry>();
        static readonly object _lock = new object();
        static bool _initialized;
        static long _total;
        static long _errors;

        public static long Total => _total;
        public static long Errors => _errors;

        // Bumped on every Record/Clear so the UI knows when to rebuild.
        public static int Version { get; private set; }

        public static void EnsureInitialized()
        {
            if (_initialized) return;
            _initialized = true;
            _total = SessionState.GetInt(KeyTotal, 0);
            _errors = SessionState.GetInt(KeyErrors, 0);
            AssemblyReloadEvents.beforeAssemblyReload += Persist;
            var s = SessionState.GetString(KeyEntries, "");
            if (string.IsNullOrEmpty(s)) return;
            try
            {
                lock (_lock)
                {
                    foreach (var t in JArray.Parse(s))
                        _entries.AddLast(new RequestLogEntry
                        {
                            TimeUtc = t["time"].Value<string>(),
                            Tool = t["tool"].Value<string>(),
                            DurationMs = t["ms"].Value<long>(),
                            Ok = t["ok"].Value<bool>(),
                            ErrorCode = t["err"]?.Value<string>()
                        });
                }
            }
            catch { }
        }

        public static void Record(string tool, long durationMs, bool ok, string errorCode)
        {
            EnsureInitialized();
            _total++;
            if (!ok) _errors++;
            Version++;
            if (Quiet.Contains(tool)) return;
            lock (_lock)
            {
                _entries.AddLast(new RequestLogEntry
                {
                    TimeUtc = DateTime.UtcNow.ToString("HH:mm:ss"),
                    Tool = tool,
                    DurationMs = durationMs,
                    Ok = ok,
                    ErrorCode = errorCode
                });
                while (_entries.Count > Capacity) _entries.RemoveFirst();
            }
        }

        public static List<RequestLogEntry> Snapshot()
        {
            EnsureInitialized();
            lock (_lock) return new List<RequestLogEntry>(_entries);
        }

        public static void Clear()
        {
            lock (_lock) _entries.Clear();
            _total = 0;
            _errors = 0;
            Version++;
            Persist();
        }

        static void Persist()
        {
            var arr = new JArray();
            lock (_lock)
                foreach (var e in _entries)
                    arr.Add(new JObject
                    {
                        ["time"] = e.TimeUtc, ["tool"] = e.Tool, ["ms"] = e.DurationMs,
                        ["ok"] = e.Ok, ["err"] = e.ErrorCode
                    });
            SessionState.SetString(KeyEntries, arr.ToString(Newtonsoft.Json.Formatting.None));
            SessionState.SetInt(KeyTotal, (int)_total);
            SessionState.SetInt(KeyErrors, (int)_errors);
        }
    }
}
