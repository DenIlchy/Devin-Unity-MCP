using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace Devin.UnityMcp
{
    // Renders a camera to a RenderTexture, encodes PNG, returns base64.
    // params: {source: "game"|"scene"|"camera:<name>", max_res}
    public static class ScreenshotHandler
    {
        public static object Handle(JObject p)
        {
            var source = p["source"]?.Value<string>() ?? "game";
            var maxRes = p["max_res"]?.Value<int>() ?? 512;

            Camera cam = null;
            if (source.StartsWith("camera:"))
            {
                var name = source.Substring(7);
                foreach (var c in Object.FindObjectsByType<Camera>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                    if (c.name == name) { cam = c; break; }
                if (cam == null) throw new McpException("not_found", $"no camera named '{name}'");
            }
            else if (source == "scene")
            {
                var sv = SceneView.lastActiveSceneView;
                if (sv == null) throw new McpException("not_found", "no Scene view open");
                cam = sv.camera;
            }
            else // game
            {
                cam = Camera.main;
                if (cam == null)
                {
                    var cams = Object.FindObjectsByType<Camera>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
                    if (cams.Length > 0) cam = cams[0];
                }
                if (cam == null) throw new McpException("not_found", "no camera found for game view");
            }

            var w = Mathf.Min(maxRes, 4096);
            var h = w;
            if (cam.pixelHeight > 0 && cam.pixelWidth > 0)
                h = Mathf.Max(1, Mathf.RoundToInt(w * ((float)cam.pixelHeight / cam.pixelWidth)));

            var rt = new RenderTexture(w, h, 24);
            var prev = cam.targetTexture;
            var prevActive = RenderTexture.active;
            try
            {
                cam.targetTexture = rt;
                cam.Render();
                RenderTexture.active = rt;
                var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                tex.Apply();
                var png = tex.EncodeToPNG();
                Object.DestroyImmediate(tex);
                return new JObject
                {
                    ["png_base64"] = System.Convert.ToBase64String(png),
                    ["width"] = w,
                    ["height"] = h,
                    ["camera"] = cam.name
                };
            }
            finally
            {
                cam.targetTexture = prev;
                RenderTexture.active = prevActive;
                rt.Release();
                Object.DestroyImmediate(rt);
            }
        }
    }
}
