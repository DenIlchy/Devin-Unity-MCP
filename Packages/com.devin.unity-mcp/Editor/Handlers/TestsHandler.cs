using System;
using System.IO;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.TestTools.TestRunner.Api;

namespace Devin.UnityMcp
{
    // run_tests {mode, filter, group} -> {run_id}; results land in Library/DevinMCP/tests/<id>.json.
    // test_result {run_id} -> {done, active, started, summary or file}.
    public static class TestsHandler
    {
        public static object Run(JObject p)
        {
            if (EditorUtility.scriptCompilationFailed)
                throw new McpException("bad_state", "scripts have compile errors; fix them (see unity_refresh) before running tests");

            var runId = SessionState.GetString("DevinMcp.TestRunId", "");
            var startedAtStr = SessionState.GetString("DevinMcp.TestRunStartedAt", "");
            // An aborted run never sets Done; don't hold the busy lock forever.
            var recentlyStarted = long.TryParse(startedAtStr, out var ticks)
                && DateTime.UtcNow - new DateTime(ticks, DateTimeKind.Utc) < TimeSpan.FromMinutes(15);
            if (!string.IsNullOrEmpty(runId)
                && SessionState.GetBool("DevinMcp.TestRunStarted", false)
                && !SessionState.GetBool("DevinMcp.TestRunDone", false)
                && recentlyStarted)
                throw new McpException("busy", $"test run {runId} still in progress");

            var mode = p["mode"]?.Value<string>() ?? "EditMode";
            var filter = p["filter"]?.Value<string>();
            var group = p["group"]?.Value<string>();
            // run_id comes from the caller so it survives a PlayMode domain reload
            // that kills this request's response.
            var id = p["run_id"]?.Value<string>() ?? TestRunStore.NewRunId();
            SessionState.SetString("DevinMcp.TestRunId", id);
            SessionState.SetBool("DevinMcp.TestRunStarted", false);
            SessionState.SetBool("DevinMcp.TestRunDone", false);

            var testMode = mode.ToLowerInvariant() == "playmode" ? TestMode.PlayMode : TestMode.EditMode;
            var f = new Filter { testMode = testMode };
            if (filter != null) f.testNames = new[] { filter };
            if (group != null) f.groupNames = new[] { group };
            TestRunStore.Api.Execute(new ExecutionSettings(f));
            return new JObject { ["run_id"] = id, ["accepted"] = true };
        }

        public static object Result(JObject p)
        {
            var id = p["run_id"]?.Value<string>();
            if (string.IsNullOrEmpty(id)) throw new McpException("bad_params", "run_id required");
            var path = TestRunStore.PathFor(id);
            if (!File.Exists(path))
            {
                var active = SessionState.GetString("DevinMcp.TestRunId", "") == id;
                return new JObject
                {
                    ["done"] = false,
                    ["active"] = active,
                    ["started"] = active && SessionState.GetBool("DevinMcp.TestRunStarted", false)
                };
            }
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

        internal static void Walk(JToken node, JObject counts, JArray failures)
        {
            if (node["children"] == null)
            {
                // A suite node with no children (e.g. a filter that matched
                // nothing) is not a test result — don't count it.
                if (node["isSuite"]?.Value<bool>() == true) return;
                var status = node["status"]?.Value<string>();
                if (status == "Failed") { counts["failed"] = counts["failed"].Value<int>() + 1; failures.Add(node); }
                else if (status == "Passed") counts["passed"] = counts["passed"].Value<int>() + 1;
                else counts["skipped"] = counts["skipped"].Value<int>() + 1;
                return;
            }
            foreach (var c in node["children"]) Walk(c, counts, failures);
        }
    }
}
