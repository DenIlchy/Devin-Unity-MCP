using System.Text;
using Newtonsoft.Json.Linq;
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

            GameObject rootObj = null;
            var root = p["root"]?.Value<string>();
            if (!string.IsNullOrEmpty(root))
                rootObj = TargetResolver.Resolve(root) as GameObject ??
                    (TargetResolver.Resolve(root) as Component)?.gameObject;

            if (rootObj != null)
            {
                Emit(rootObj.transform, 0, depth, maxNodes, includeComponents, sb, ref count);
            }
            else
            {
                for (var s = 0; s < SceneManager.sceneCount; s++)
                {
                    var scene = SceneManager.GetSceneAt(s);
                    if (!scene.isLoaded) continue;
                    sb.AppendLine($"# scene {scene.name}{(scene.isDirty ? " (dirty)" : "")}");
                    foreach (var r in scene.GetRootGameObjects())
                    {
                        if (count >= maxNodes) break;
                        Emit(r.transform, 0, depth, maxNodes, includeComponents, sb, ref count);
                    }
                }
            }
            return new JObject { ["tree"] = sb.ToString(), ["truncated"] = count >= maxNodes };
        }

        static void Emit(Transform t, int level, int maxDepth, int maxNodes, bool comps, StringBuilder sb, ref int count)
        {
            if (count >= maxNodes || level > maxDepth) return;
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
            sb.AppendLine(line.ToString());
            foreach (Transform child in t)
                Emit(child, level + 1, maxDepth, maxNodes, comps, sb, ref count);
        }
    }
}
