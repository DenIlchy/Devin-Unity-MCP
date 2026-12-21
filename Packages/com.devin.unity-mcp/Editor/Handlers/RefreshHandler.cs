using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.Compilation;

namespace Devin.UnityMcp
{
    // Starts a refresh (+ optional forced script recompile) and returns immediately;
    // the server polls state until idle, then reads compile_result.
    public static class RefreshHandler
    {
        public static object Handle(JObject p)
        {
            var compile = p["compile"]?.Value<bool>() ?? false;
            AssetDatabase.Refresh(ImportAssetOptions.ForceUpdate);
            if (compile)
                CompilationPipeline.RequestScriptCompilation();
            return new JObject { ["accepted"] = true, ["compile"] = compile };
        }
    }
}
