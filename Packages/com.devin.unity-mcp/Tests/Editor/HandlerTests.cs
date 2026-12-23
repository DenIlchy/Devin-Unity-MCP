using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;

namespace Devin.UnityMcp.Tests
{
    public class TargetResolverTests
    {
        [Test]
        public void Resolve_ByInstanceId()
        {
            var go = new GameObject("TR_Test");
            try
            {
                var o = TargetResolver.Resolve("#" + go.GetInstanceID());
                Assert.AreSame(go, o);
            }
            finally { Object.DestroyImmediate(go); }
        }

        [Test]
        public void Resolve_ByPath_Inactive()
        {
            var parent = new GameObject("TR_Parent");
            var child = new GameObject("TR_Child");
            child.transform.SetParent(parent.transform);
            child.SetActive(false);
            try
            {
                var o = TargetResolver.Resolve("TR_Parent/TR_Child");
                Assert.AreSame(child, o);
            }
            finally { Object.DestroyImmediate(parent); }
        }

        [Test]
        public void Resolve_NotFound_Throws()
        {
            var e = Assert.Throws<McpException>(() => TargetResolver.Resolve("NoSuchObjectXYZ"));
            Assert.AreEqual("not_found", e.Code);
        }

        [Test]
        public void PathOf_Nested()
        {
            var p = new GameObject("TR_A");
            var c = new GameObject("TR_B");
            c.transform.SetParent(p.transform);
            try { Assert.AreEqual("TR_A/TR_B", TargetResolver.PathOf(c)); }
            finally { Object.DestroyImmediate(p); }
        }

        [Test]
        public void Resolve_AmbiguousPath_Throws()
        {
            var a = new GameObject("TR_Dup");
            var b = new GameObject("TR_Dup");
            try
            {
                var e = Assert.Throws<McpException>(() => TargetResolver.Resolve("TR_Dup"));
                Assert.AreEqual("ambiguous", e.Code);
                StringAssert.Contains("#", e.Message);
            }
            finally { Object.DestroyImmediate(a); Object.DestroyImmediate(b); }
        }

        [Test]
        public void Resolve_NumericName_FallsBackToPath()
        {
            // "987654321" parses as an int but is not a live instance id, so
            // resolution must fall through to a path lookup.
            var go = new GameObject("987654321");
            try
            {
                var o = TargetResolver.Resolve("987654321");
                Assert.AreSame(go, o);
            }
            finally { Object.DestroyImmediate(go); }
        }
    }

    public class LogBufferTests
    {
        [Test]
        public void CursorAdvancesAndFilters()
        {
            LogBuffer.EnsureInitialized();
            var before = LogBuffer.LastId;
            Debug.Log("LB_marker_test_log");
            var res = LogBuffer.Read(before, null, 100, false);
            var cursor = res["next_cursor"].Value<long>();
            Assert.Greater(cursor, before);
            var entries = (JArray)res["entries"];
            Assert.IsTrue(entries.Count > 0);

            var errors = LogBuffer.Read(before, new System.Collections.Generic.HashSet<string> { "error" }, 100, false)["entries"] as JArray;
            foreach (var e in errors) Assert.AreEqual("error", e["type"].Value<string>());
        }

        [Test]
        public void SaveRestoreState_KeepsIdsMonotonic()
        {
            LogBuffer.EnsureInitialized();
            LogBuffer.SaveState();
            var saved = LogBuffer.LastId;
            Debug.Log("LB_post_save_marker");
            Assert.Greater(LogBuffer.LastId, saved);
            // Restoring into a live buffer must not duplicate entries or rewind ids.
            LogBuffer.RestoreState();
            Assert.Greater(LogBuffer.LastId, saved);
            var res = LogBuffer.Read(saved, null, 100, false);
            var entries = (JArray)res["entries"];
            var found = false;
            foreach (var e in entries)
                if (e["message"].Value<string>() == "LB_post_save_marker") found = true;
            Assert.IsTrue(found);
        }

        [Test]
        public void RestoreState_RecomputesCounts()
        {
            LogBuffer.EnsureInitialized();
            UnityEngine.TestTools.LogAssert.Expect(LogType.Error, "LB_marker_err");
            UnityEngine.TestTools.LogAssert.Expect(LogType.Warning, "LB_marker_warn");
            Debug.LogError("LB_marker_err");
            Debug.LogWarning("LB_marker_warn");
            LogBuffer.SaveState();
            LogBuffer.Clear();
            Assert.AreEqual(0, LogBuffer.ErrorCount);
            Assert.AreEqual(0, LogBuffer.WarningCount);
            LogBuffer.RestoreState();
            Assert.GreaterOrEqual(LogBuffer.ErrorCount, 1);
            Assert.GreaterOrEqual(LogBuffer.WarningCount, 1);
            LogBuffer.Clear();
        }
    }

    public class JsonResultTests
    {
        [Test]
        public void SerializesPrimitives()
        {
            Assert.AreEqual(3, JsonResult.Serialize(3).Value<int>());
            Assert.AreEqual("hi", JsonResult.Serialize("hi").Value<string>());
        }

        [Test]
        public void DepthLimited()
        {
            object deep = new { a = new { b = new { c = new { d = new { e = 1 } } } } };
            var s = JsonResult.Serialize(deep).ToString();
            Assert.IsTrue(s.Length < JsonResult.MaxChars);
        }

        [Test]
        public void AnonymousTypeHasNoTypeField()
        {
            var t = JsonResult.Serialize(new { x = 1, y = "s" });
            Assert.IsNull(t["$type"]);
            Assert.AreEqual(1, t["x"].Value<int>());
        }

        [Test]
        public void Vector3SerializesFieldsOnly()
        {
            var t = JsonResult.Serialize(Vector3.one) as JObject;
            Assert.IsNotNull(t);
            var keys = new System.Collections.Generic.List<string>();
            foreach (var kv in t) keys.Add(kv.Key);
            CollectionAssert.AreEquivalent(new[] { "$type", "x", "y", "z" }, keys);
            Assert.AreEqual("Vector3", t["$type"].Value<string>());
            Assert.AreEqual(1f, t["x"].Value<float>());
        }

        [Test]
        public void UnityObjectSlim()
        {
            var go = new GameObject("JR_Obj");
            try
            {
                var t = JsonResult.Serialize(go);
                Assert.AreEqual("GameObject", t["$type"].Value<string>());
                Assert.AreEqual(go.GetInstanceID(), t["instanceId"].Value<int>());
            }
            finally { Object.DestroyImmediate(go); }
        }
    }

    public class InspectSetTests
    {
        [Test]
        public void SetThenInspect_Position()
        {
            var go = new GameObject("IS_Obj");
            try
            {
                var set = SetHandler.Handle(new JObject
                {
                    ["target"] = "IS_Obj",
                    ["component"] = "Transform",
                    ["values"] = new JObject { ["m_LocalPosition.x"] = 5f }
                }) as JObject;
                Assert.AreEqual(1, (set["applied"] as JArray).Count);
                Assert.AreEqual(5f, go.transform.localPosition.x, 0.001);

                var insp = InspectHandler.Handle(new JObject { ["target"] = "IS_Obj", ["component"] = "Transform" }) as JObject;
                Assert.AreEqual("IS_Obj", insp["name"].Value<string>());
            }
            finally { Object.DestroyImmediate(go); }
        }

        [Test]
        public void Set_VectorAsObject()
        {
            var go = new GameObject("IS_Vec");
            try
            {
                var set = SetHandler.Handle(new JObject
                {
                    ["target"] = "IS_Vec",
                    ["component"] = "Transform",
                    ["values"] = new JObject
                    {
                        ["m_LocalPosition"] = new JObject { ["x"] = 1f, ["y"] = 2f, ["z"] = 3f }
                    }
                }) as JObject;
                Assert.AreEqual(1, (set["applied"] as JArray).Count);
                Assert.AreEqual(new Vector3(1, 2, 3), go.transform.localPosition);
            }
            finally { Object.DestroyImmediate(go); }
        }

        [Test]
        public void Set_VectorWrongToken_FailsWithError()
        {
            var go = new GameObject("IS_VecBad");
            try
            {
                var set = SetHandler.Handle(new JObject
                {
                    ["target"] = "IS_VecBad",
                    ["component"] = "Transform",
                    ["values"] = new JObject { ["m_LocalPosition"] = 5 }
                }) as JObject;
                var failed = set["failed"] as JArray;
                Assert.AreEqual(1, failed.Count);
                Assert.AreEqual("m_LocalPosition", failed[0]["path"].Value<string>());
                Assert.IsTrue(failed[0]["error"].Value<string>().Length > 0);
            }
            finally { Object.DestroyImmediate(go); }
        }

        [Test]
        public void Set_ColorThreeComponents_AlphaOne()
        {
            var go = new GameObject("IS_Col");
            go.AddComponent<SpriteRenderer>();
            try
            {
                var set = SetHandler.Handle(new JObject
                {
                    ["target"] = "IS_Col",
                    ["component"] = "SpriteRenderer",
                    ["values"] = new JObject
                    {
                        ["m_Color"] = new JObject { ["r"] = 0.5f, ["g"] = 0.25f, ["b"] = 0.75f }
                    }
                }) as JObject;
                Assert.AreEqual(1, (set["applied"] as JArray).Count);
                var c = go.GetComponent<SpriteRenderer>().color;
                Assert.AreEqual(0.5f, c.r, 0.001);
                Assert.AreEqual(1f, c.a, 0.001);
            }
            finally { Object.DestroyImmediate(go); }
        }

        [Test]
        public void Set_EnumByName_AndInvalidFails()
        {
            var go = new GameObject("IS_Light");
            go.AddComponent<Light>();
            try
            {
                var set = SetHandler.Handle(new JObject
                {
                    ["target"] = "IS_Light",
                    ["component"] = "Light",
                    ["values"] = new JObject { ["m_Type"] = "Point" }
                }) as JObject;
                Assert.AreEqual(1, (set["applied"] as JArray).Count);
                Assert.AreEqual(LightType.Point, go.GetComponent<Light>().type);

                var bad = SetHandler.Handle(new JObject
                {
                    ["target"] = "IS_Light",
                    ["component"] = "Light",
                    ["values"] = new JObject { ["m_Type"] = "NotALightType" }
                }) as JObject;
                var failed = bad["failed"] as JArray;
                Assert.AreEqual(1, failed.Count);
                StringAssert.Contains("NotALightType", failed[0]["error"].Value<string>());
            }
            finally { Object.DestroyImmediate(go); }
        }

        [Test]
        public void Set_AddComponentAndValues_InOneCall()
        {
            var go = new GameObject("IS_Add");
            try
            {
                var set = SetHandler.Handle(new JObject
                {
                    ["target"] = "IS_Add",
                    ["add_component"] = "Light",
                    ["component"] = "Light",
                    ["values"] = new JObject { ["m_Intensity"] = 2f }
                }) as JObject;
                Assert.AreEqual("Light", set["added"].Value<string>());
                Assert.AreEqual(1, (set["applied"] as JArray).Count);
                Assert.AreEqual(2f, go.GetComponent<Light>().intensity, 0.001);
            }
            finally { Object.DestroyImmediate(go); }
        }

        [Test]
        public void Set_AmbiguousComponent_Throws()
        {
            var go = new GameObject("IS_Amb");
            go.AddComponent<BoxCollider>();
            go.AddComponent<SphereCollider>();
            try
            {
                var e = Assert.Throws<McpException>(() => SetHandler.Handle(new JObject
                {
                    ["target"] = "IS_Amb",
                    ["component"] = "Collider",
                    ["values"] = new JObject { ["m_Enabled"] = false }
                }));
                Assert.AreEqual("ambiguous", e.Code);
            }
            finally { Object.DestroyImmediate(go); }
        }
    }

    public class HierarchyTests
    {
        [Test]
        public void Truncated_False_WhenExactlyMaxNodes()
        {
            var go = new GameObject("HH_Exact");
            try
            {
                var res = HierarchyHandler.Handle(new JObject { ["root"] = "HH_Exact", ["max_nodes"] = 1 }) as JObject;
                Assert.IsFalse(res["truncated"].Value<bool>());

                new GameObject("HH_Child").transform.SetParent(go.transform);
                var res2 = HierarchyHandler.Handle(new JObject { ["root"] = "HH_Exact", ["max_nodes"] = 1 }) as JObject;
                Assert.IsTrue(res2["truncated"].Value<bool>());
            }
            finally { Object.DestroyImmediate(go); }
        }

        [Test]
        public void DepthLimit_MarksChildCount()
        {
            var go = new GameObject("HH_Depth");
            new GameObject("HH_C1").transform.SetParent(go.transform);
            new GameObject("HH_C2").transform.SetParent(go.transform);
            try
            {
                var res = HierarchyHandler.Handle(new JObject { ["root"] = "HH_Depth", ["depth"] = 0 }) as JObject;
                StringAssert.Contains("(+2 children)", res["tree"].Value<string>());
                Assert.IsFalse(res["truncated"].Value<bool>());
            }
            finally { Object.DestroyImmediate(go); }
        }
    }
}
