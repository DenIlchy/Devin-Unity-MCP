using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.Compilation;

namespace Devin.UnityMcp
{
    // Starts a refresh (+ optional forced script recompile) and returns
    // immediately; the server uses seq/expectCompile to know what to wait for.
    public static class RefreshHandler
    {
        public static object Handle(JObject p)
        {
            var compile = p["compile"]?.Value<bool>() ?? false;
            ScriptChangeDetector.ScriptsChanged = false;
            var seq = CompileMessageStore.StartedSeq;
            AssetDatabase.Refresh();
            if (compile)
                CompilationPipeline.RequestScriptCompilation();
            return new JObject
            {
                ["accepted"] = true,
                ["seq"] = seq,
                ["expectCompile"] = ScriptChangeDetector.ScriptsChanged,
                ["forced"] = compile
            };
        }
    }
}
