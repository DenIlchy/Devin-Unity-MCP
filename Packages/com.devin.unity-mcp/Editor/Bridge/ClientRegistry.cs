using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace Devin.UnityMcp
{
    public class ClientInfo
    {
        public string ClientId;
        public int Pid;
        public string ClientName;
        public string ClientVersion;
        public string ServerVersion;
        public DateTime FirstSeenUtc;
        public DateTime LastSeenUtc;
    }

    // Thread-safe registry of MCP clients, fed by POST /heartbeat on the listener thread.
    public static class ClientRegistry
    {
        public const double ConnectedWindowSeconds = 15;
        public const double PruneSeconds = 60;

        static readonly ConcurrentDictionary<string, ClientInfo> _clients =
            new ConcurrentDictionary<string, ClientInfo>();

        public static void Heartbeat(JObject body)
        {
            var id = body?["clientId"]?.Value<string>();
            if (string.IsNullOrEmpty(id)) return;
            var now = DateTime.UtcNow;

            if (body["bye"]?.Value<bool>() == true)
            {
                _clients.TryRemove(id, out _);
                return;
            }

            var name = body["clientName"]?.Value<string>() ?? "";
            var version = body["clientVersion"]?.Value<string>() ?? "";
            var serverVersion = body["serverVersion"]?.Value<string>() ?? "";
            var pid = body["pid"]?.Value<int>() ?? 0;

            _clients.AddOrUpdate(id,
                _ => new ClientInfo
                {
                    ClientId = id, ClientName = name, ClientVersion = version,
                    ServerVersion = serverVersion, Pid = pid,
                    FirstSeenUtc = now, LastSeenUtc = now
                },
                (_, c) =>
                {
                    c.LastSeenUtc = now;
                    c.ClientName = name; c.ClientVersion = version;
                    c.ServerVersion = serverVersion; c.Pid = pid;
                    return c;
                });
            PruneAt(now);
        }

        public static List<ClientInfo> Connected() => ConnectedAt(DateTime.UtcNow);

        public static List<ClientInfo> ConnectedAt(DateTime now)
        {
            PruneAt(now);
            return _clients.Values
                .Where(c => (now - c.LastSeenUtc).TotalSeconds <= ConnectedWindowSeconds)
                .OrderBy(c => c.ClientName)
                .ToList();
        }

        public static void PruneAt(DateTime now)
        {
            foreach (var kv in _clients)
                if ((now - kv.Value.LastSeenUtc).TotalSeconds > PruneSeconds)
                    _clients.TryRemove(kv.Key, out _);
        }

        public static int Count => _clients.Count;

        public static void Clear() => _clients.Clear();
    }
}
