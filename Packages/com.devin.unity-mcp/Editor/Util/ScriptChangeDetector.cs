using UnityEditor;

namespace Devin.UnityMcp
{
    // Flags when any compile-relevant asset changes between refreshes, so
    // unity_refresh can tell whether to expect a recompilation.
    public class ScriptChangeDetector : AssetPostprocessor
    {
        public static bool ScriptsChanged;

        static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
        {
            if (AnyScript(imported) || AnyScript(deleted) || AnyScript(moved) || AnyScript(movedFrom))
                ScriptsChanged = true;
        }

        static bool AnyScript(string[] paths)
        {
            if (paths == null) return false;
            foreach (var p in paths)
            {
                var lower = p.ToLowerInvariant();
                if (lower.EndsWith(".cs") || lower.EndsWith(".asmdef") || lower.EndsWith(".asmref")
                    || lower.EndsWith(".rsp") || lower.EndsWith(".dll"))
                    return true;
            }
            return false;
        }
    }
}
