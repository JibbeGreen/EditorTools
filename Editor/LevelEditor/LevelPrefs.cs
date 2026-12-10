using UnityEditor;

namespace Greeny.Editor.LevelEditing
{
    /// <summary>
    /// EditorPrefs for the Level Editor under the <c>Greeny.LevelEditor.</c> prefix. Reads fall back to the keys the
    /// editor used while it lived in the Project Parasite project (<c>PP.LevelEditor.</c>), so existing settings survive.
    /// </summary>
    internal static class LevelPrefs
    {
        private const string Prefix = "Greeny.LevelEditor.";
        private const string Legacy = "PP.LevelEditor.";

        private static string Resolve(string p_key)
        {
            if (!EditorPrefs.HasKey(p_key) && p_key.StartsWith(Prefix))
            {
                string old = Legacy + p_key.Substring(Prefix.Length);
                if (EditorPrefs.HasKey(old)) return old;
            }
            return p_key;
        }

        public static bool HasKey(string p_key) => EditorPrefs.HasKey(Resolve(p_key));
        public static int GetInt(string p_key, int p_default = 0) => EditorPrefs.GetInt(Resolve(p_key), p_default);
        public static float GetFloat(string p_key, float p_default = 0f) => EditorPrefs.GetFloat(Resolve(p_key), p_default);
        public static bool GetBool(string p_key, bool p_default = false) => EditorPrefs.GetBool(Resolve(p_key), p_default);
        public static string GetString(string p_key, string p_default = "") => EditorPrefs.GetString(Resolve(p_key), p_default);

        public static void SetInt(string p_key, int p_value) => EditorPrefs.SetInt(p_key, p_value);
        public static void SetFloat(string p_key, float p_value) => EditorPrefs.SetFloat(p_key, p_value);
        public static void SetBool(string p_key, bool p_value) => EditorPrefs.SetBool(p_key, p_value);
        public static void SetString(string p_key, string p_value) => EditorPrefs.SetString(p_key, p_value);
    }
}
