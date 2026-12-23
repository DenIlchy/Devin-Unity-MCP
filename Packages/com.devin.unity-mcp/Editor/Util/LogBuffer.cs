using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace Devin.UnityMcp
{
    public struct LogEntry
    {
        public long Id;
        public string Type; // error|warning|log|exception|assert
        public string Message;
        public string Stack;
    }

    public static class LogBuffer
    {
        const int Capacity = 2000;
        const int PersistCount = 500;
        const int MaxPersistedStack = 2048;
        const string NextIdKey = "DevinMcp.LogNextId";
        const string EntriesKey = "DevinMcp.LogEntries";
        static readonly LinkedList<LogEntry> _entries = new LinkedList<LogEntry>();
        static readonly object _lock = new object();
        static long _nextId = 1;
        static bool _initialized;

        public static void EnsureInitialized()
        {
            lock (_lock)
            {
                if (_initialized) return;
                _initialized = true;
                RestoreState();
                AssemblyReloadEvents.beforeAssemblyReload += SaveState;
                Application.logMessageReceivedThreaded += OnLog;
            }
        }

        public static long LastId
        {
            get { lock (_lock) return _nextId - 1; }
        }

        public static int ErrorCount { get; private set; }
        public static int WarningCount { get; private set; }

        static bool IsError(string t) => t == "error" || t == "exception" || t == "assert";

        static void CountIn(LogEntry e, int delta)
        {
            if (IsError(e.Type)) ErrorCount += delta;
            else if (e.Type == "warning") WarningCount += delta;
        }

        static void OnLog(string condition, string stackTrace, LogType type)
        {
            var t = type == LogType.Error ? "error"
                : type == LogType.Warning ? "warning"
                : type == LogType.Exception ? "exception"
                : type == LogType.Assert ? "assert" : "log";
            lock (_lock)
            {
                var e = new LogEntry { Id = _nextId++, Type = t, Message = condition, Stack = stackTrace };
                _entries.AddLast(e);
                CountIn(e, 1);
                while (_entries.Count > Capacity)
                {
                    CountIn(_entries.First.Value, -1);
                    _entries.RemoveFirst();
                }
            }
        }

        public static void Clear()
        {
            lock (_lock)
            {
                _entries.Clear();
                ErrorCount = 0;
                WarningCount = 0;
            }
        }

        internal static void SaveState()
        {
            lock (_lock)
            {
                SessionState.SetString(NextIdKey, _nextId.ToString());
                var arr = new JArray();
                var n = 0;
                foreach (var e in _entries)
                {
                    if (n++ < _entries.Count - PersistCount) continue;
                    var stack = e.Stack;
                    if (stack != null && stack.Length > MaxPersistedStack)
                        stack = stack.Substring(0, MaxPersistedStack);
                    arr.Add(new JObject
                    {
                        ["id"] = e.Id,
                        ["type"] = e.Type,
                        ["message"] = e.Message,
                        ["stack"] = stack
                    });
                }
                SessionState.SetString(EntriesKey, arr.ToString(Newtonsoft.Json.Formatting.None));
            }
        }

        internal static void RestoreState()
        {
            var s = SessionState.GetString(NextIdKey, "");
            if (long.TryParse(s, out var id) && id > _nextId) _nextId = id;

            var raw = SessionState.GetString(EntriesKey, "");
            if (string.IsNullOrEmpty(raw)) return;
            // On a fresh domain _entries is empty; after a live RestoreState
            // (tests) entries already present are skipped to avoid duplicates.
            var lastExisting = _entries.Count > 0 ? _entries.Last.Value.Id : 0;
            try
            {
                foreach (var t in JArray.Parse(raw))
                {
                    var e = new LogEntry
                    {
                        Id = t["id"]?.Value<long>() ?? 0,
                        Type = t["type"]?.Value<string>() ?? "log",
                        Message = t["message"]?.Value<string>(),
                        Stack = t["stack"]?.Value<string>()
                    };
                    if (e.Id > lastExisting) _entries.AddLast(e);
                }
            }
            catch { }
            // Only ~500 entries survive a reload, so counts are recomputed
            // from what's actually in the buffer rather than persisted.
            ErrorCount = 0;
            WarningCount = 0;
            foreach (var e in _entries) CountIn(e, 1);
        }

        // Returns {entries:[...], next_cursor} — cursor-only when nothing matched.
        public static JObject Read(long sinceId, HashSet<string> types, int max, bool includeStack)
        {
            var arr = new JArray();
            long cursor = sinceId;
            lock (_lock)
            {
                foreach (var e in _entries)
                {
                    if (e.Id <= sinceId) continue;
                    cursor = e.Id;
                    if (types != null && types.Count > 0 && !types.Contains(e.Type)) continue;
                    var o = new JObject
                    {
                        ["id"] = e.Id,
                        ["type"] = e.Type,
                        ["message"] = e.Message
                    };
                    if (includeStack && !string.IsNullOrEmpty(e.Stack)) o["stack"] = e.Stack;
                    arr.Add(o);
                    if (arr.Count >= max) break;
                }
                // If we hit max before consuming entries, cursor stays at last emitted id.
                if (arr.Count > 0) cursor = (long)((JObject)arr.Last)["id"];
            }
            return new JObject { ["entries"] = arr, ["next_cursor"] = cursor };
        }
    }
}
