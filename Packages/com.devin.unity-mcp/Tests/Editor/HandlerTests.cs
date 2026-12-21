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
    }
}
