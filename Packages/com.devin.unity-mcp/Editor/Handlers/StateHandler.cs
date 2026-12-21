using System.IO;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Devin.UnityMcp
{
    public static class StateHandler
    {
        public static object Handle(JObject p)
        {
            var scene = EditorSceneManager.GetActiveScene();
            var sel = new JArray();
            foreach (var o in Selection.objects)
                sel.Add(new JObject { ["name"] = o.name, ["instanceId"] = o.GetInstanceID(), ["type"] = o.GetType().Name });

            var counts = LogBuffer.Read(0, new System.Collections.Generic.HashSet<string> { "error", "warning", "exception" }, 2000, false)["entries"];
            var errors = 0; var warnings = 0;
            foreach (var e in counts)
            {
                var t = e["type"].Value<string>();
                if (t == "warning") warnings++; else errors++;
            }

            return new JObject
            {
                ["unityVersion"] = Application.unityVersion,
                ["projectPath"] = Directory.GetParent(Application.dataPath).FullName,
                ["domainGeneration"] = BridgeInfoFile.DomainGeneration,
                ["isCompiling"] = EditorApplication.isCompiling,
                ["isUpdating"] = EditorApplication.isUpdating,
                ["isPlaying"] = EditorApplication.isPlaying,
                ["isPaused"] = EditorApplication.isPaused,
                ["isPlayOrWillChange"] = EditorApplication.isPlayingOrWillChangePlaymode,
                ["scene"] = new JObject
                {
                    ["name"] = scene.name,
                    ["path"] = scene.path,
                    ["dirty"] = scene.isDirty
                },
                ["selection"] = sel,
                ["console"] = new JObject { ["errors"] = errors, ["warnings"] = warnings },
                ["lastCompile"] = new JObject
                {
                    ["errors"] = CompileMessageStore.Summary()["errors"],
                    ["warnings"] = CompileMessageStore.Summary()["warnings"]
                },
                ["logCursor"] = LogBuffer.LastId
            };
        }
    }
}
