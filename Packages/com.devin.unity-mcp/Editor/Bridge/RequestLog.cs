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
    // so entries survive domain reloads.
    public static class RequestLog
    {
        public const int Capacity = 50;
        const string KeyEntries = "DevinMcp.RequestLog";
        const string KeyTotal = "DevinMcp.RequestTotal";
        const string KeyErrors = "DevinMcp.RequestErrors";

        static readonly LinkedList<RequestLogEntry> _entries = new LinkedList<RequestLogEntry>();
        static readonly object _lock = new object();
        static bool _initialized;

        public static long Total => SessionState.GetInt(KeyTotal, 0);
        public static long Errors => SessionState.GetInt(KeyErrors, 0);

        public static void EnsureInitialized()
        {
            if (_initialized) return;
            _initialized = true;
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
            SessionState.SetInt(KeyTotal, SessionState.GetInt(KeyTotal, 0) + 1);
            if (!ok) SessionState.SetInt(KeyErrors, SessionState.GetInt(KeyErrors, 0) + 1);
            Persist();
        }

        public static List<RequestLogEntry> Snapshot()
        {
            EnsureInitialized();
            lock (_lock) return new List<RequestLogEntry>(_entries);
        }

        public static void Clear()
        {
            lock (_lock) _entries.Clear();
            SessionState.SetInt(KeyTotal, 0);
            SessionState.SetInt(KeyErrors, 0);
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
        }
    }
}
