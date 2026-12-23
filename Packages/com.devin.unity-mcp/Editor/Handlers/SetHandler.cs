using System;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Devin.UnityMcp
{
    // Sets serialized properties via SerializedObject; can add/remove components.
    // params: {target, component, values:{propertyPath: value}, add_component, remove_component}
    public static class SetHandler
    {
        public static object Handle(JObject p)
        {
            var obj = TargetResolver.Resolve(p["target"]?.Value<string>());
            var result = new JObject();

            var addType = p["add_component"]?.Value<string>();
            var removeType = p["remove_component"]?.Value<string>();
            var componentOp = addType != null || removeType != null;
            if (componentOp)
            {
                var g = obj as GameObject ?? (obj as Component)?.gameObject;
                if (g == null) throw new McpException("bad_params", "component ops need a GameObject/Component target");
                if (addType != null)
                {
                    var t = TargetResolver.FindType(addType);
                    Undo.AddComponent(g, t);
                    result["added"] = t.Name;
                }
                if (removeType != null)
                {
                    var t = TargetResolver.FindType(removeType);
                    var c = g.GetComponent(t);
                    if (c == null) throw new McpException("not_found", $"no component {removeType}");
                    Undo.DestroyObjectImmediate(c);
                    result["removed"] = t.Name;
                }
            }

            var values = p["values"] as JObject;
            if (values == null)
            {
                if (componentOp) { MarkDirty(obj); return result; }
                throw new McpException("bad_params", "values is required");
            }

            var componentName = p["component"]?.Value<string>();
            UnityEngine.Object target = obj;
            if (obj is GameObject go && !string.IsNullOrEmpty(componentName))
                target = TargetResolver.FindComponent(go, componentName);

            var applied = new JArray();
            var failed = new JArray();
            using (var so = new SerializedObject(target))
            {
                so.Update();
                foreach (var kv in values)
                {
                    var prop = so.FindProperty(kv.Key);
                    if (prop == null)
                    {
                        failed.Add(new JObject { ["path"] = kv.Key, ["error"] = "property not found" });
                        continue;
                    }
                    try { ApplyValue(prop, kv.Value); applied.Add(kv.Key); }
                    catch (Exception e) { failed.Add(new JObject { ["path"] = kv.Key, ["error"] = e.Message }); }
                }
                so.ApplyModifiedProperties();
            }
            EditorUtility.SetDirty(target);
            MarkDirty(obj);

            result["applied"] = applied;
            result["failed"] = failed;
            return result;
        }

        static void MarkDirty(UnityEngine.Object obj)
        {
            if (EditorApplication.isPlaying) return;
            var go = obj as GameObject ?? (obj as Component)?.gameObject;
            if (go != null) EditorSceneManager.MarkSceneDirty(go.scene);
        }

        static void ApplyValue(SerializedProperty sp, JToken v)
        {
            switch (sp.propertyType)
            {
                case SerializedPropertyType.Integer: sp.longValue = v.Value<long>(); break;
                case SerializedPropertyType.Boolean: sp.boolValue = v.Value<bool>(); break;
                case SerializedPropertyType.Float: sp.doubleValue = v.Value<double>(); break;
                case SerializedPropertyType.String: sp.stringValue = v.Value<string>(); break;
                case SerializedPropertyType.Enum: sp.enumValueIndex = ParseEnumIndex(sp, v); break;
                case SerializedPropertyType.Vector2: sp.vector2Value = ParseVec(v, 2, false).ToV2(); break;
                case SerializedPropertyType.Vector3: sp.vector3Value = ParseVec(v, 3, false).ToV3(); break;
                case SerializedPropertyType.Vector4: sp.vector4Value = ParseVec(v, 4, false).ToV4(); break;
                case SerializedPropertyType.Quaternion:
                    var q = ParseVec(v, 4, false); sp.quaternionValue = new Quaternion(q[0], q[1], q[2], q[3]); break;
                case SerializedPropertyType.Color:
                    var c = ParseVec(v, 4, true); sp.colorValue = new Color(c[0], c[1], c[2], c[3]); break;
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

        static int ParseEnumIndex(SerializedProperty sp, JToken v)
        {
            if (v.Type != JTokenType.String) return v.Value<int>();
            var s = v.Value<string>();
            var names = sp.enumNames;
            for (var i = 0; i < names.Length; i++)
                if (string.Equals(names[i], s, StringComparison.OrdinalIgnoreCase)) return i;
            var display = sp.enumDisplayNames;
            for (var i = 0; i < display.Length; i++)
                if (string.Equals(display[i], s, StringComparison.OrdinalIgnoreCase)) return i;
            throw new McpException("bad_params",
                $"invalid enum value '{s}'; valid: {string.Join(", ", display)}");
        }

        static readonly string[] VecKeys = { "x", "y", "z", "w" };
        static readonly string[] ColorKeys = { "r", "g", "b", "a" };

        // Accepts a JArray or a JObject with x,y,z,w keys (r,g,b,a also for
        // colours). A 3-component colour gets alpha 1; fewer components throws.
        static float[] ParseVec(JToken v, int n, bool isColor)
        {
            var f = new float[n];
            int count;
            if (v is JArray arr)
            {
                count = arr.Count;
                for (var i = 0; i < n && i < count; i++) f[i] = arr[i].Value<float>();
            }
            else if (v is JObject o)
            {
                var keys = isColor ? ColorKeys : VecKeys;
                count = 0;
                for (var i = 0; i < keys.Length && count < n; i++)
                {
                    var tok = o[keys[i]] ?? (isColor ? o[VecKeys[i]] : null);
                    if (tok == null) break;
                    f[count++] = tok.Value<float>();
                }
            }
            else throw new McpException("bad_params", $"expected array or object, got {v.Type}");

            if (count < n)
            {
                if (isColor && count == 3) f[3] = 1f;
                else throw new McpException("bad_params", $"expected {n} components, got {count}");
            }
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
