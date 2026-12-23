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

            var compile = CompileMessageStore.Summary();

            var clients = new JArray();
            var now = System.DateTime.UtcNow;
            foreach (var c in ClientRegistry.ConnectedAt(now))
            {
                clients.Add(new JObject
                {
                    ["clientName"] = c.ClientName,
                    ["clientVersion"] = c.ClientVersion,
                    ["pid"] = c.Pid,
                    ["lastSeenSecondsAgo"] = (int)(now - c.LastSeenUtc).TotalSeconds
                });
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
                ["console"] = new JObject { ["errors"] = LogBuffer.ErrorCount, ["warnings"] = LogBuffer.WarningCount },
                ["lastCompile"] = new JObject
                {
                    ["errors"] = compile["errors"],
                    ["warnings"] = compile["warnings"],
                    ["startedSeq"] = CompileMessageStore.StartedSeq,
                    ["finishedSeq"] = CompileMessageStore.FinishedSeq
                },
                ["editor"] = new JObject
                {
                    ["throttled"] = EditorThrottle.IsThrottled
                },
                ["logCursor"] = LogBuffer.LastId,
                ["clients"] = clients,
                ["requests"] = new JObject
                {
                    ["total"] = RequestLog.Total,
                    ["errors"] = RequestLog.Errors
                }
            };
        }
    }
}
