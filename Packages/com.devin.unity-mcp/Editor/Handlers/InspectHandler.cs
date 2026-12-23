using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace Devin.UnityMcp
{
    // Serializes component/asset properties via SerializedObject iteration.
    public static class InspectHandler
    {
        public static object Handle(JObject p)
        {
            var obj = TargetResolver.Resolve(p["target"]?.Value<string>());
            var componentFilter = p["component"]?.Value<string>();
            var depth = p["depth"]?.Value<int>() ?? 3;
            var maxProps = p["max_props"]?.Value<int>() ?? 300;

            var targets = new JArray();
            if (obj is GameObject go)
            {
                foreach (var c in go.GetComponents<Component>())
                {
                    if (c == null) continue;
                    if (!string.IsNullOrEmpty(componentFilter) &&
                        !c.GetType().Name.ToLowerInvariant().Contains(componentFilter.ToLowerInvariant()))
                        continue;
                    targets.Add(InspectObject(c, depth, maxProps));
                }
            }
            else
            {
                targets.Add(InspectObject(obj, depth, maxProps));
            }

            return new JObject
            {
                ["name"] = obj.name,
                ["instanceId"] = obj.GetInstanceID(),
                ["type"] = obj.GetType().Name,
                ["components"] = targets
            };
        }

        static JObject InspectObject(Object o, int depth, int maxProps)
        {
            var comp = new JObject { ["type"] = o.GetType().Name, ["instanceId"] = o.GetInstanceID() };
            var props = new JArray();
            var n = 0;
            using (var so = new SerializedObject(o))
            {
                var it = so.GetIterator();
                var expanded = true;
                while (it.Next(expanded) && n < maxProps)
                {
                    expanded = it.depth < depth;
                    if (it.depth > depth) continue;
                    n++;
                    var po = new JObject
                    {
                        ["path"] = it.propertyPath,
                        ["type"] = it.propertyType.ToString()
                    };
                    if (!it.hasChildren) po["value"] = PropValue(it);
                    props.Add(po);
                }
            }
            comp["properties"] = props;
            comp["truncated"] = n >= maxProps;
            return comp;
        }

        static JToken PropValue(SerializedProperty sp)
        {
            switch (sp.propertyType)
            {
                case SerializedPropertyType.Integer: return sp.longValue;
                case SerializedPropertyType.Boolean: return sp.boolValue;
                case SerializedPropertyType.Float: return sp.doubleValue;
                case SerializedPropertyType.String: return sp.stringValue;
                case SerializedPropertyType.Enum: return sp.enumDisplayNames != null && sp.enumValueIndex < sp.enumDisplayNames.Length
                    ? sp.enumDisplayNames[sp.enumValueIndex] : sp.enumValueIndex.ToString();
                case SerializedPropertyType.ObjectReference:
                    var r = sp.objectReferenceValue;
                    return r == null ? JValue.CreateNull() : $"{r.GetType().Name}:{r.name}#{r.GetInstanceID()}";
                case SerializedPropertyType.Vector2: return $"({sp.vector2Value.x},{sp.vector2Value.y})";
                case SerializedPropertyType.Vector3: return $"({sp.vector3Value.x},{sp.vector3Value.y},{sp.vector3Value.z})";
                case SerializedPropertyType.Vector4: return $"({sp.vector4Value.x},{sp.vector4Value.y},{sp.vector4Value.z},{sp.vector4Value.w})";
                case SerializedPropertyType.Quaternion: return $"({sp.quaternionValue.x},{sp.quaternionValue.y},{sp.quaternionValue.z},{sp.quaternionValue.w})";
                case SerializedPropertyType.Color: return sp.colorValue.ToString();
                case SerializedPropertyType.Bounds: return sp.boundsValue.ToString();
                case SerializedPropertyType.Rect: return sp.rectValue.ToString();
                case SerializedPropertyType.ArraySize: return sp.intValue;
                default: return sp.propertyType == SerializedPropertyType.Generic && !sp.hasChildren
                    ? sp.boxedValue?.ToString() : null;
            }
        }
    }
}
