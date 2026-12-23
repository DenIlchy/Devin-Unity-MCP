using System;
using System.IO;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace Devin.UnityMcp.Tests
{
    public class ClientRegistryTests
    {
        [SetUp] public void SetUp() => ClientRegistry.Clear();

        static JObject Beat(string id, string name = "devin", bool bye = false) =>
            new JObject
            {
                ["clientId"] = id, ["pid"] = 123, ["clientName"] = name,
                ["clientVersion"] = "1.0", ["serverVersion"] = "0.1.0",
                ["bye"] = bye
            };

        [Test]
        public void HeartbeatThenConnected()
        {
            ClientRegistry.Heartbeat(Beat("a"));
            var c = ClientRegistry.Connected();
            Assert.AreEqual(1, c.Count);
            Assert.AreEqual("devin", c[0].ClientName);
        }

        [Test]
        public void StaleClientNotConnected()
        {
            ClientRegistry.Heartbeat(Beat("a"));
            var future = DateTime.UtcNow.AddSeconds(ClientRegistry.ConnectedWindowSeconds + 1);
            Assert.AreEqual(0, ClientRegistry.ConnectedAt(future).Count);
        }

        [Test]
        public void ByeRemoves()
        {
            ClientRegistry.Heartbeat(Beat("a"));
            ClientRegistry.Heartbeat(Beat("a", bye: true));
            Assert.AreEqual(0, ClientRegistry.Count);
            Assert.AreEqual(0, ClientRegistry.Connected().Count);
        }

        [Test]
        public void PrunesAfter60s()
        {
            ClientRegistry.Heartbeat(Beat("a"));
            ClientRegistry.PruneAt(DateTime.UtcNow.AddSeconds(ClientRegistry.PruneSeconds + 1));
            Assert.AreEqual(0, ClientRegistry.Count);
        }
    }

    public class RequestLogTests
    {
        [Test]
        public void RingCapsAt50()
        {
            RequestLog.Clear();
            for (var i = 0; i < 60; i++) RequestLog.Record("tool" + i, 1, true, null);
            var s = RequestLog.Snapshot();
            Assert.AreEqual(RequestLog.Capacity, s.Count);
            Assert.AreEqual("tool59", s[s.Count - 1].Tool);
            Assert.AreEqual("tool10", s[0].Tool);
        }

        [Test]
        public void CountersTrackTotalsAndErrors()
        {
            RequestLog.Clear();
            RequestLog.Record("a", 5, true, null);
            RequestLog.Record("b", 5, false, "not_found");
            Assert.AreEqual(2, RequestLog.Total);
            Assert.AreEqual(1, RequestLog.Errors);
            var last = RequestLog.Snapshot()[1];
            Assert.IsFalse(last.Ok);
            Assert.AreEqual("not_found", last.ErrorCode);
            RequestLog.Clear();
        }
    }

    public class DevinConfigInspectorTests
    {
        string _root;

        [SetUp]
        public void SetUp()
        {
            _root = Path.Combine(Path.GetTempPath(), "dci_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path.Combine(_root, ".devin"));
        }

        [TearDown]
        public void TearDown() => Directory.Delete(_root, true);

        void WriteConfig(string name, string serverArg)
        {
            File.WriteAllText(Path.Combine(_root, ".devin", name),
                new JObject { ["mcpServers"] = new JObject { ["unity"] = new JObject { ["command"] = "node", ["args"] = new JArray(serverArg) } } }.ToString());
        }

        [Test]
        public void LocalPreferredOverCommitted()
        {
            File.WriteAllText(Path.Combine(_root, "local.js"), "x");
            File.WriteAllText(Path.Combine(_root, "committed.js"), "x");
            WriteConfig("mcp_config.json", "committed.js");
            WriteConfig("mcp_config.local.json", "local.js");
            var r = DevinConfigInspector.Inspect(_root);
            Assert.IsTrue(r.Found);
            Assert.AreEqual("mcp_config.local.json", r.File);
            Assert.IsTrue(r.ServerPathExists);
            Assert.IsTrue(r.ServerPath.EndsWith("local.js"));
        }

        [Test]
        public void RelativePathResolvesAgainstRoot()
        {
            WriteConfig("mcp_config.json", "Packages/x/index.js");
            var r = DevinConfigInspector.Inspect(_root);
            Assert.IsTrue(r.Found);
            Assert.AreEqual(Path.GetFullPath(Path.Combine(_root, "Packages/x/index.js")), r.ServerPath);
            Assert.IsFalse(r.ServerPathExists);
        }

        [Test]
        public void MissingServerFileReportsError()
        {
            WriteConfig("mcp_config.json", "nope.js");
            var r = DevinConfigInspector.Inspect(_root);
            Assert.IsTrue(r.Found);
            Assert.IsFalse(r.ServerPathExists);
            Assert.IsNotNull(r.Error);
        }

        [Test]
        public void MalformedJsonReportsError()
        {
            File.WriteAllText(Path.Combine(_root, ".devin", "mcp_config.json"), "{not json");
            var r = DevinConfigInspector.Inspect(_root);
            Assert.IsFalse(r.Found);
            StringAssert.Contains("malformed", r.Error);
        }

        [Test]
        public void NoConfigReportsError()
        {
            var r = DevinConfigInspector.Inspect(_root);
            Assert.IsFalse(r.Found);
            Assert.IsNotNull(r.Error);
        }
    }
}
