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

    public class DeferredTests
    {
        [Test]
        public void CompletesFromBackgroundThread_FirstCallWins()
        {
            var d = new Deferred(30000);
            var calls = 0;
            object got = null;
            Exception gotErr = null;
            d.OnDone((r, e) => { calls++; got = r; gotErr = e; });

            var t = new System.Threading.Thread(() =>
            {
                d.Complete(42);
                d.Complete(99); // ignored
                d.Fail(new Exception("late")); // ignored
            });
            t.Start();
            Assert.IsTrue(t.Join(5000));
            Assert.AreEqual(1, calls);
            Assert.AreEqual(42, got);
            Assert.IsNull(gotErr);

            // OnDone on an already-done Deferred fires immediately.
            var second = 0;
            d.OnDone((r, e) => second++);
            Assert.AreEqual(1, second);
        }

        [Test]
        public void ExpiredAndDone()
        {
            var d = new Deferred(-1000); // already past deadline
            Assert.IsTrue(d.Expired(DateTime.UtcNow));
            Assert.IsFalse(d.Done);
            d.Complete(null);
            Assert.IsTrue(d.Done);
            Assert.IsFalse(d.Expired(DateTime.UtcNow));
        }
    }

    public class RequestLogQuietTests
    {
        [Test]
        public void QuietToolsCountButStayOutOfRing()
        {
            RequestLog.Clear();
            var v0 = RequestLog.Version;
            RequestLog.Record("state", 1, true, null);
            RequestLog.Record("test_result", 1, true, null);
            RequestLog.Record("compile_result", 1, false, "x");
            Assert.AreEqual(3, RequestLog.Total);
            Assert.AreEqual(1, RequestLog.Errors);
            Assert.AreEqual(0, RequestLog.Snapshot().Count);
            Assert.AreEqual(v0 + 3, RequestLog.Version);
            RequestLog.Record("real_tool", 1, true, null);
            Assert.AreEqual(1, RequestLog.Snapshot().Count);
            RequestLog.Clear();
        }
    }

    public class TestResultWalkTests
    {
        [Test]
        public void SuiteLeafNotCounted()
        {
            var counts = new JObject { ["passed"] = 0, ["failed"] = 0, ["skipped"] = 0 };
            var failures = new JArray();
            // Empty filter result: a suite node with no children.
            TestsHandler.Walk(new JObject { ["name"] = "x", ["status"] = "Passed", ["isSuite"] = true }, counts, failures);
            Assert.AreEqual(0, counts["passed"].Value<int>());
            Assert.AreEqual(0, counts["failed"].Value<int>());
            Assert.AreEqual(0, counts["skipped"].Value<int>());
            // A real test leaf still counts.
            TestsHandler.Walk(new JObject { ["name"] = "t", ["status"] = "Passed", ["isSuite"] = false }, counts, failures);
            Assert.AreEqual(1, counts["passed"].Value<int>());
        }
    }
}
