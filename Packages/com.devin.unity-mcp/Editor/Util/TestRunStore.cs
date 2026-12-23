using System.IO;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
using UnityEditor.TestTools.TestRunner.Api;

namespace Devin.UnityMcp
{
    // Registers TestRunnerApi callbacks in [InitializeOnLoad] so results survive
    // PlayMode domain reloads; writes JSON to Library/DevinMCP/tests/<id>.json.
    public class TestRunCallbacks : ICallbacks
    {
        public void RunStarted(ITestAdaptor testsToRun)
        {
            SessionState.SetBool("DevinMcp.TestRunStarted", true);
            SessionState.SetString("DevinMcp.TestRunStartedAt", System.DateTime.UtcNow.Ticks.ToString());
        }

        public void RunFinished(ITestResultAdaptor result)
        {
            var id = SessionState.GetString("DevinMcp.TestRunId", "");
            if (string.IsNullOrEmpty(id)) return;
            Directory.CreateDirectory(TestRunStore.Dir);
            File.WriteAllText(TestRunStore.PathFor(id), TestRunStore.SerializeResult(result).ToString());
            SessionState.SetBool("DevinMcp.TestRunDone", true);
        }

        public void TestStarted(ITestAdaptor test) { }
        public void TestFinished(ITestResultAdaptor result) { }
    }

    public static class TestRunStore
    {
        static bool _initialized;
        static TestRunnerApi _api;

        public static string Dir => Path.Combine(BridgeInfoFile.DirectoryPath, "tests");

        // One shared API instance for callbacks and Execute calls.
        internal static TestRunnerApi Api
        {
            get
            {
                if (_api == null)
                {
                    _api = ScriptableObject.CreateInstance<TestRunnerApi>();
                    _api.hideFlags = HideFlags.HideAndDontSave;
                }
                return _api;
            }
        }

        public static void EnsureInitialized()
        {
            if (_initialized) return;
            _initialized = true;
            Api.RegisterCallbacks(new TestRunCallbacks());
            PruneOldResults();
        }

        // Best-effort cleanup of result files older than a day.
        static void PruneOldResults()
        {
            try
            {
                if (!Directory.Exists(Dir)) return;
                foreach (var f in Directory.GetFiles(Dir, "*.json"))
                {
                    try
                    {
                        if (File.GetLastWriteTimeUtc(f) < System.DateTime.UtcNow.AddHours(-24))
                            File.Delete(f);
                    }
                    catch { }
                }
            }
            catch { }
        }

        public static string NewRunId()
        {
            var id = System.Guid.NewGuid().ToString("N").Substring(0, 8);
            SessionState.SetString("DevinMcp.TestRunId", id);
            SessionState.SetBool("DevinMcp.TestRunDone", false);
            return id;
        }

        public static string PathFor(string id) => Path.Combine(Dir, id + ".json");

        public static JToken SerializeResult(ITestResultAdaptor r)
        {
            var o = new JObject
            {
                ["name"] = r.Name,
                ["status"] = r.TestStatus.ToString(),
                ["duration"] = r.Duration,
                ["isSuite"] = r.Test.IsSuite
            };
            if (r.TestStatus == TestStatus.Failed)
            {
                o["message"] = r.Message;
                o["stack"] = r.StackTrace;
            }
            if (r.HasChildren)
            {
                var kids = new JArray();
                foreach (var c in r.Children) kids.Add(SerializeResult(c));
                o["children"] = kids;
            }
            return o;
        }
    }
}
