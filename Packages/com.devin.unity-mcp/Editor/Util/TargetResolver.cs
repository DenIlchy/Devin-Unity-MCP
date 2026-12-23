using System;
using System.Collections.Generic;
using System.Linq;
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
        public static UnityEngine.Object Resolve(string target)
        {
            if (string.IsNullOrEmpty(target))
                throw new McpException("bad_params", "target is required");

            if (target.StartsWith("#") && int.TryParse(target.Substring(1), out var id))
                return FromInstanceId(id);

            if (int.TryParse(target, out id))
            {
                try { return FromInstanceId(id); }
                catch (McpException) { /* numeric name — fall through to path lookup */ }
            }

            if (target.StartsWith("Assets/") || target.StartsWith("Assets\\") || target.StartsWith("Packages/"))
            {
                var asset = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(target);
                if (asset == null) throw new McpException("not_found", $"no asset at '{target}'");
                return asset;
            }

            var go = FindGameObject(target);
            if (go == null) throw new McpException("not_found", $"no GameObject at '{target}'");
            return go;
        }

        static UnityEngine.Object FromInstanceId(int id)
        {
            var o = EditorUtility.InstanceIDToObject(id);
            if (o == null) throw new McpException("not_found", $"no object with instanceId {id}");
            return o;
        }

        // Roots searched in order: open Prefab Mode stage, loaded scenes,
        // then (play mode only) the DontDestroyOnLoad scene.
        static IEnumerable<GameObject> EnumerateRoots()
        {
            var stage = UnityEditor.SceneManagement.PrefabStageUtility.GetCurrentPrefabStage();
            if (stage != null && stage.prefabContentsRoot != null)
                yield return stage.prefabContentsRoot;

            for (var s = 0; s < SceneManager.sceneCount; s++)
            {
                var scene = SceneManager.GetSceneAt(s);
                if (!scene.isLoaded) continue;
                foreach (var r in scene.GetRootGameObjects()) yield return r;
            }

            var ddol = DontDestroyScene();
            if (ddol.HasValue)
                foreach (var r in ddol.Value.GetRootGameObjects()) yield return r;
        }

        static Scene? _ddol;

        public static Scene? DontDestroyScene()
        {
            if (!EditorApplication.isPlaying) { _ddol = null; return null; }
            if (_ddol.HasValue && _ddol.Value.IsValid()) return _ddol;
            var probe = new GameObject("DevinMcpDDOLProbe") { hideFlags = HideFlags.HideAndDontSave };
            UnityEngine.Object.DontDestroyOnLoad(probe);
            _ddol = probe.scene;
            UnityEngine.Object.DestroyImmediate(probe);
            return _ddol;
        }

        public static GameObject FindGameObject(string path)
        {
            var parts = path.Split('/');
            var matches = new List<GameObject>();
            foreach (var root in EnumerateRoots())
            {
                if (root.name != parts[0]) continue;
                if (parts.Length == 1) matches.Add(root);
                else CollectMatches(root.transform, parts, 1, matches);
            }
            if (matches.Count == 1) return matches[0];
            if (matches.Count > 1)
            {
                var listed = string.Join(", ", matches.Take(10).Select(m => $"{PathOf(m)}#{m.GetInstanceID()}"));
                throw new McpException("ambiguous", $"path '{path}' matches {matches.Count} objects: {listed} — use #instanceId");
            }
            return null;
        }

        // Transform.Find returns only the first same-named child; walk all of
        // them so duplicates surface as ambiguity rather than a silent pick.
        static void CollectMatches(Transform t, string[] parts, int i, List<GameObject> matches)
        {
            if (matches.Count > 10) return;
            foreach (Transform child in t)
            {
                if (child.name != parts[i]) continue;
                if (i == parts.Length - 1) matches.Add(child.gameObject);
                else CollectMatches(child, parts, i + 1, matches);
            }
        }

        // Finds a component on a GameObject: exact type-name match
        // (case-insensitive) first, then a unique substring match.
        public static Component FindComponent(GameObject go, string name)
        {
            var comps = go.GetComponents<Component>();
            foreach (var c in comps)
            {
                if (c != null && string.Equals(c.GetType().Name, name, StringComparison.OrdinalIgnoreCase))
                    return c;
            }
            var matches = new System.Collections.Generic.List<Component>();
            var lower = name.ToLowerInvariant();
            foreach (var c in comps)
            {
                if (c != null && c.GetType().Name.ToLowerInvariant().Contains(lower))
                    matches.Add(c);
            }
            if (matches.Count == 1) return matches[0];
            if (matches.Count > 1)
                throw new McpException("ambiguous",
                    $"component '{name}' matches: {string.Join(", ", matches.ConvertAll(c => c.GetType().Name))}");
            throw new McpException("not_found", $"no component matching '{name}'");
        }

        // Resolves a component type name against all non-abstract Component
        // types (TypeCache covers builtins like Transform too): FullName exact,
        // then Name exact, then Name case-insensitive.
        public static Type FindType(string name)
        {
            var types = new System.Collections.Generic.List<Type>();
            foreach (var t in TypeCache.GetTypesDerivedFrom<Component>())
            {
                if (!t.IsAbstract) types.Add(t);
            }

            var full = types.FindAll(t => t.FullName == name);
            if (full.Count == 1) return full[0];
            if (full.Count > 1) throw AmbiguousType(name, full);

            var exact = types.FindAll(t => t.Name == name);
            if (exact.Count == 1) return exact[0];
            if (exact.Count > 1) throw AmbiguousType(name, exact);

            var insensitive = types.FindAll(t => string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase));
            if (insensitive.Count == 1) return insensitive[0];
            if (insensitive.Count > 1) throw AmbiguousType(name, insensitive);

            throw new McpException("not_found", $"component type '{name}' not found");
        }

        static McpException AmbiguousType(string name, System.Collections.Generic.List<Type> matches)
            => new McpException("ambiguous",
                $"type '{name}' is ambiguous: {string.Join(", ", matches.ConvertAll(t => t.FullName))}");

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
