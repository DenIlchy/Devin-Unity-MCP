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
        public void RunStarted(ITestAdaptor testsToRun) { }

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
        

        public static string Dir => Path.Combine(BridgeInfoFile.DirectoryPath, "tests");

        public static void EnsureInitialized()
        {
            if (_initialized) return;
            _initialized = true;
            ScriptableObject.CreateInstance<TestRunnerApi>().RegisterCallbacks(new TestRunCallbacks());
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
                ["duration"] = r.Duration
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
