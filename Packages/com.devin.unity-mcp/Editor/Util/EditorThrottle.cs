using System.Reflection;
using UnityEditor;

namespace Devin.UnityMcp
{
    // Editor "Interaction Mode" throttling: when throttled, unfocused Editors
    // tick slowly and every bridge request crawls.
    public static class EditorThrottle
    {
        public static bool IsThrottled => EditorPrefs.GetInt("InteractionMode", 0) != 1;

        public static void DisableThrottling()
        {
            EditorPrefs.SetInt("ApplicationIdleTime", 0);
            EditorPrefs.SetInt("InteractionMode", 1);
            try
            {
                typeof(EditorApplication)
                    .GetMethod("UpdateInteractionModeSettings", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public)
                    ?.Invoke(null, null);
            }
            catch { }
        }
    }
}
