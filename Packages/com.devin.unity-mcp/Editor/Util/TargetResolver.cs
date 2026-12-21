using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Devin.UnityMcp
{
    // Resolves a target string to a UnityEngine.Object:
    //   "#123" or "123"      -> instanceId
    //   "Assets/..."         -> asset path
    //   "Foo/Bar" or "Foo"   -> GameObject scene path (includes inactive)
    public static class TargetResolver
    {
        public static Object Resolve(string target)
        {
            if (string.IsNullOrEmpty(target))
                throw new McpException("bad_params", "target is required");

            if (target.StartsWith("#") && int.TryParse(target.Substring(1), out var id))
                return FromInstanceId(id);

            if (int.TryParse(target, out id))
                return FromInstanceId(id);

            if (target.StartsWith("Assets/") || target.StartsWith("Assets\\") || target.StartsWith("Packages/"))
            {
                var asset = AssetDatabase.LoadAssetAtPath<Object>(target);
                if (asset == null) throw new McpException("not_found", $"no asset at '{target}'");
                return asset;
            }

            var go = FindGameObject(target);
            if (go == null) throw new McpException("not_found", $"no GameObject at '{target}'");
            return go;
        }

        static Object FromInstanceId(int id)
        {
            var o = EditorUtility.InstanceIDToObject(id);
            if (o == null) throw new McpException("not_found", $"no object with instanceId {id}");
            return o;
        }

        public static GameObject FindGameObject(string path)
        {
            var parts = path.Split('/');
            for (var s = 0; s < SceneManager.sceneCount; s++)
            {
                var scene = SceneManager.GetSceneAt(s);
                if (!scene.isLoaded) continue;
                foreach (var root in scene.GetRootGameObjects())
                {
                    if (root.name != parts[0]) continue;
                    var t = root.transform;
                    var ok = true;
                    for (var i = 1; i < parts.Length; i++)
                    {
                        t = t.Find(parts[i]);
                        if (t == null) { ok = false; break; }
                    }
                    if (ok) return t.gameObject;
                }
            }
            return null;
        }

        // Full hierarchy path of a GameObject, e.g. "Root/Child/Leaf".
        public static string PathOf(GameObject go)
        {
            var path = go.name;
            var t = go.transform.parent;
            while (t != null) { path = t.name + "/" + path; t = t.parent; }
            return path;
        }
    }
}
