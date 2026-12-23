using System.Text;
using Newtonsoft.Json.Linq;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Devin.UnityMcp
{
    public static class HierarchyHandler
    {
        public static object Handle(JObject p)
        {
            var depth = p["depth"]?.Value<int>() ?? 2;
            var maxNodes = p["max_nodes"]?.Value<int>() ?? 200;
            var includeComponents = p["include_components"]?.Value<bool>() ?? true;
            var sb = new StringBuilder();
            var count = 0;
            var truncated = false;

            GameObject rootObj = null;
            var root = p["root"]?.Value<string>();
            if (!string.IsNullOrEmpty(root))
            {
                var o = TargetResolver.Resolve(root);
                rootObj = o as GameObject ?? (o as Component)?.gameObject;
            }

            if (rootObj != null)
            {
                Emit(rootObj.transform, 0, depth, maxNodes, includeComponents, sb, ref count, ref truncated);
            }
            else
            {
                var stage = PrefabStageUtility.GetCurrentPrefabStage();
                if (stage != null && stage.prefabContentsRoot != null)
                {
                    sb.AppendLine($"# prefab stage {stage.prefabContentsRoot.name}");
                    Emit(stage.prefabContentsRoot.transform, 0, depth, maxNodes, includeComponents, sb, ref count, ref truncated);
                }

                for (var s = 0; s < SceneManager.sceneCount; s++)
                {
                    var scene = SceneManager.GetSceneAt(s);
                    if (!scene.isLoaded) continue;
                    sb.AppendLine($"# scene {scene.name}{(scene.isDirty ? " (dirty)" : "")}");
                    foreach (var r in scene.GetRootGameObjects())
                    {
                        if (count >= maxNodes) { truncated = true; break; }
                        Emit(r.transform, 0, depth, maxNodes, includeComponents, sb, ref count, ref truncated);
                    }
                }

                var ddol = TargetResolver.DontDestroyScene();
                if (ddol.HasValue && ddol.Value.isLoaded)
                {
                    var roots = ddol.Value.GetRootGameObjects();
                    if (roots.Length > 0)
                    {
                        sb.AppendLine("# DontDestroyOnLoad");
                        foreach (var r in roots)
                        {
                            if (count >= maxNodes) { truncated = true; break; }
                            Emit(r.transform, 0, depth, maxNodes, includeComponents, sb, ref count, ref truncated);
                        }
                    }
                }
            }
            return new JObject { ["tree"] = sb.ToString(), ["truncated"] = truncated };
        }

        static void Emit(Transform t, int level, int maxDepth, int maxNodes, bool comps, StringBuilder sb, ref int count, ref bool truncated)
        {
            if (level > maxDepth) return;
            if (count >= maxNodes) { truncated = true; return; }
            count++;
            var go = t.gameObject;
            var line = new StringBuilder();
            line.Append(' ', level * 2).Append(go.name).Append('#').Append(go.GetInstanceID());
            if (comps)
            {
                var names = new System.Collections.Generic.List<string>();
                foreach (var c in go.GetComponents<Component>())
                    names.Add(c == null ? "MissingScript" : c.GetType().Name);
                line.Append(" [").Append(string.Join(",", names)).Append(']');
            }
            if (!go.activeInHierarchy) line.Append(" (inactive)");
            if (level == maxDepth && t.childCount > 0)
                line.Append($" (+{t.childCount} children)");
            sb.AppendLine(line.ToString());
            foreach (Transform child in t)
                Emit(child, level + 1, maxDepth, maxNodes, comps, sb, ref count, ref truncated);
        }
    }
}
