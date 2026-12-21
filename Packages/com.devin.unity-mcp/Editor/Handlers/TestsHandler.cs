using System.IO;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.TestTools.TestRunner.Api;

namespace Devin.UnityMcp
{
    // run_tests {mode, filter} -> {run_id}; results land in Library/DevinMCP/tests/<id>.json.
    // test_result {run_id} -> {done, summary or file}.
    public static class TestsHandler
    {
        public static object Run(JObject p)
        {
            var mode = p["mode"]?.Value<string>() ?? "EditMode";
            var filter = p["filter"]?.Value<string>();
            // run_id comes from the caller so it survives a PlayMode domain reload
            // that kills this request's response.
            var id = p["run_id"]?.Value<string>() ?? TestRunStore.NewRunId();
            SessionState.SetString("DevinMcp.TestRunId", id);
            SessionState.SetBool("DevinMcp.TestRunDone", false);

            var api = ScriptableObject_Create();
            var testMode = mode.ToLowerInvariant() == "playmode" ? TestMode.PlayMode : TestMode.EditMode;
            var settings = new ExecutionSettings(
                new Filter { testMode = testMode, testNames = filter != null ? new[] { filter } : null });
            api.Execute(settings);
            return new JObject { ["run_id"] = id, ["accepted"] = true };
        }

        public static object Result(JObject p)
        {
            var id = p["run_id"]?.Value<string>();
            if (string.IsNullOrEmpty(id)) throw new McpException("bad_params", "run_id required");
            var path = TestRunStore.PathFor(id);
            if (!File.Exists(path))
                return new JObject { ["done"] = false };
            var root = JObject.Parse(File.ReadAllText(path));
            var counts = new JObject { ["passed"] = 0, ["failed"] = 0, ["skipped"] = 0 };
            var failures = new JArray();
            Walk(root, counts, failures);
            return new JObject
            {
                ["done"] = true,
                ["counts"] = counts,
                ["failures"] = failures
            };
        }

        static void Walk(JToken node, JObject counts, JArray failures)
        {
            if (node["children"] == null)
            {
                var status = node["status"]?.Value<string>();
                if (status == "Failed") { counts["failed"] = counts["failed"].Value<int>() + 1; failures.Add(node); }
                else if (status == "Passed") counts["passed"] = counts["passed"].Value<int>() + 1;
                else counts["skipped"] = counts["skipped"].Value<int>() + 1;
                return;
            }
            foreach (var c in node["children"]) Walk(c, counts, failures);
        }

        static TestRunnerApi ScriptableObject_Create()
            => UnityEngine.ScriptableObject.CreateInstance<TestRunnerApi>();
    }
}
