using System.Collections.Generic;
using Newtonsoft.Json.Linq;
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
                Application.logMessageReceivedThreaded += OnLog;
            }
        }

        public static long LastId
        {
            get { lock (_lock) return _nextId - 1; }
        }

        static void OnLog(string condition, string stackTrace, LogType type)
        {
            var t = type == LogType.Error ? "error"
                : type == LogType.Warning ? "warning"
                : type == LogType.Exception ? "exception"
                : type == LogType.Assert ? "assert" : "log";
            lock (_lock)
            {
                _entries.AddLast(new LogEntry { Id = _nextId++, Type = t, Message = condition, Stack = stackTrace });
                while (_entries.Count > Capacity) _entries.RemoveFirst();
            }
        }

        public static void Clear()
        {
            lock (_lock) _entries.Clear();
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
