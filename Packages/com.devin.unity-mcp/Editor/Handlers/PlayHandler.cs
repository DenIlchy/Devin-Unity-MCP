using Newtonsoft.Json.Linq;
using UnityEditor;

namespace Devin.UnityMcp
{
    // params: {action: enter|exit|pause|resume|step}. Returns immediately for
    // enter (the play-mode domain reload kills this request's continuation);
    // the server polls state until the transition is done.
    public static class PlayHandler
    {
        public static object Handle(JObject p)
        {
            var action = p["action"]?.Value<string>() ?? "enter";
            switch (action)
            {
                case "enter":
                    if (EditorApplication.isPlaying) return new JObject { ["state"] = "already_playing" };
                    EditorApplication.EnterPlaymode();
                    return new JObject { ["accepted"] = true };
                case "exit":
                    if (!EditorApplication.isPlayingOrWillChangePlaymode) return new JObject { ["state"] = "not_playing" };
                    EditorApplication.ExitPlaymode();
                    return new JObject { ["accepted"] = true };
                case "pause":
                    EditorApplication.isPaused = true;
                    return new JObject { ["state"] = "paused" };
                case "resume":
                    EditorApplication.isPaused = false;
                    return new JObject { ["state"] = "playing" };
                case "step":
                    EditorApplication.Step();
                    return new JObject { ["state"] = "stepped" };
                default:
                    throw new McpException("bad_params", $"unknown action '{action}'");
            }
        }
    }
}
