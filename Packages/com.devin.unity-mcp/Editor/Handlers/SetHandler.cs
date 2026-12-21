using System;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Devin.UnityMcp
{
    // Sets serialized properties via SerializedObject + Undo; can add/remove components.
    // params: {target, component, values:{propertyPath: value}, add_component, remove_component}
    public static class SetHandler
    {
        public static object Handle(JObject p)
        {
            var obj = TargetResolver.Resolve(p["target"]?.Value<string>());
            var result = new JObject();

            var addType = p["add_component"]?.Value<string>();
            var removeType = p["remove_component"]?.Value<string>();
            if (addType != null || removeType != null)
            {
                var go = obj as GameObject ?? (obj as Component)?.gameObject;
                if (go == null) throw new McpException("bad_params", "component ops need a GameObject/Component target");
                if (addType != null)
                {
                    var t = FindType(addType);
                    Undo.AddComponent(go, t);
                    result["added"] = t.Name;
                }
                if (removeType != null)
                {
                    var t = FindType(removeType);
                    var c = go.GetComponent(t);
                    if (c == null) throw new McpException("not_found", $"no component {removeType}");
                    Undo.DestroyObjectImmediate(c);
                    result["removed"] = t.Name;
                }
                MarkDirty(obj);
                return result;
            }

            var componentName = p["component"]?.Value<string>();
            UnityEngine.Object target = obj;
            if (obj is GameObject g && !string.IsNullOrEmpty(componentName))
            {
                target = null;
                foreach (var c in g.GetComponents<Component>())
                {
                    if (c != null && c.GetType().Name.ToLowerInvariant().Contains(componentName.ToLowerInvariant()))
                    { target = c; break; }
                }
                if (target == null) throw new McpException("not_found", $"no component matching '{componentName}'");
            }

            var values = p["values"] as JObject;
            if (values == null) throw new McpException("bad_params", "values is required");

            var so = new SerializedObject(target);
            var applied = new JArray();
            var failed = new JArray();
            so.Update();
            foreach (var kv in values)
            {
                var prop = so.FindProperty(kv.Key);
                if (prop == null) { failed.Add(kv.Key); continue; }
                try { ApplyValue(prop, kv.Value); applied.Add(kv.Key); }
                catch (Exception) { failed.Add(kv.Key); }
            }
            Undo.RecordObject(target, "Devin MCP set");
            so.ApplyModifiedProperties();
            EditorUtility.SetDirty(target);
            MarkDirty(obj);

            result["applied"] = applied;
            result["failed"] = failed;
            return result;
        }

        static void MarkDirty(UnityEngine.Object obj)
        {
            var go = obj as GameObject ?? (obj as Component)?.gameObject;
            if (go != null) EditorSceneManager.MarkSceneDirty(go.scene);
        }

        public static Type FindType(string name)
        {
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                var t = asm.GetType(name) ?? asm.GetType("UnityEngine." + name) ?? asm.GetType("UnityEditor." + name);
                if (t == null)
                {
                    foreach (var cand in asm.GetTypes())
                    {
                        if (cand.Name == name) { t = cand; break; }
                    }
                }
                if (t != null && typeof(Component).IsAssignableFrom(t)) return t;
            }
            throw new McpException("not_found", $"component type '{name}' not found");
        }

        static void ApplyValue(SerializedProperty sp, JToken v)
        {
            switch (sp.propertyType)
            {
                case SerializedPropertyType.Integer: sp.longValue = v.Value<long>(); break;
                case SerializedPropertyType.Boolean: sp.boolValue = v.Value<bool>(); break;
                case SerializedPropertyType.Float: sp.doubleValue = v.Value<double>(); break;
                case SerializedPropertyType.String: sp.stringValue = v.Value<string>(); break;
                case SerializedPropertyType.Enum: sp.enumValueIndex = v.Type == JTokenType.String ? Array.IndexOf(sp.enumDisplayNames, v.Value<string>()) : v.Value<int>(); break;
                case SerializedPropertyType.Vector2: sp.vector2Value = ParseVec(v, 2).ToV2(); break;
                case SerializedPropertyType.Vector3: sp.vector3Value = ParseVec(v, 3).ToV3(); break;
                case SerializedPropertyType.Vector4: sp.vector4Value = ParseVec(v, 4).ToV4(); break;
                case SerializedPropertyType.Quaternion:
                    var q = ParseVec(v, 4); sp.quaternionValue = new Quaternion(q[0], q[1], q[2], q[3]); break;
                case SerializedPropertyType.Color:
                    var c = ParseVec(v, 4); sp.colorValue = new Color(c[0], c[1], c[2], c[3]); break;
                case SerializedPropertyType.ObjectReference:
                    if (v.Type == JTokenType.Null) sp.objectReferenceValue = null;
                    else sp.objectReferenceValue = TargetResolver.Resolve(v.Value<string>());
                    break;
                default:
                    if (sp.propertyType == SerializedPropertyType.ManagedReference ||
                        sp.propertyType == SerializedPropertyType.Generic)
                    {
                        var cur = sp.boxedValue;
                        sp.boxedValue = v.ToObject(cur?.GetType() ?? typeof(object));
                    }
                    else throw new McpException("bad_params", $"unsupported property type {sp.propertyType}");
                    break;
            }
        }

        static float[] ParseVec(JToken v, int n)
        {
            var arr = v is JArray ja ? ja.ToObject<float[]>() : new float[n];
            var f = new float[n];
            for (var i = 0; i < n && i < arr.Length; i++) f[i] = arr[i];
            return f;
        }
    }

    static class VecExt
    {
        public static Vector2 ToV2(this float[] f) => new Vector2(f[0], f[1]);
        public static Vector3 ToV3(this float[] f) => new Vector3(f[0], f[1], f[2]);
        public static Vector4 ToV4(this float[] f) => new Vector4(f[0], f[1], f[2], f[3]);
    }
}
