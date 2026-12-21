using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace Devin.UnityMcp
{
    public static class Handlers
    {
        static readonly Dictionary<string, System.Func<JObject, object>> _handlers =
            new Dictionary<string, System.Func<JObject, object>>
        {
            ["state"] = StateHandler.Handle,
            ["refresh"] = RefreshHandler.Handle,
            ["compile_result"] = p => CompileMessageStore.Summary(),
            ["console"] = ConsoleHandler.Handle,
            ["execute"] = ExecuteHandler.Handle,
            ["hierarchy"] = HierarchyHandler.Handle,
            ["inspect"] = InspectHandler.Handle,
            ["set"] = SetHandler.Handle,
            ["screenshot"] = ScreenshotHandler.Handle,
            ["play"] = PlayHandler.Handle,
            ["run_tests"] = TestsHandler.Run,
            ["test_result"] = TestsHandler.Result,
        };

        public static object Dispatch(string tool, JObject prms)
        {
            if (!_handlers.TryGetValue(tool, out var h))
                throw new McpException("unknown_tool", $"unknown tool '{tool}'");
            return h(prms);
        }
    }
}
