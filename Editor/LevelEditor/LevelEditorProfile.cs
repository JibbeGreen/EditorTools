using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Greeny.Editor.LevelEditing
{
    /// <summary>
    /// Project-specific setup of the Level Editor: which folders feed the palette, layer names, the room kit and the
    /// naming rules used to guess a piece's layer and default mode. Create one via Assets/Create/Greeny/Level Editor
    /// Profile; the first one found in the project is used.
    /// </summary>
    [CreateAssetMenu(fileName = "LevelEditorProfile", menuName = "Greeny/Level Editor Profile")]
    public sealed class LevelEditorProfile : ScriptableObject
    {
        [Header("Palette")]
        [Tooltip("Project folders scanned for prefabs. The first sub-folder under a root becomes the category.")]
        public string[] folders = { };
        [Tooltip("Name prefixes removed from piece labels.")]
        public string[] stripPrefixes = { "MOD_", "PH_" };
        [Tooltip("Extra palette categories gathered by component (e.g. characters, pawns). Scanned in order before the " +
                 "folders above; a prefab claimed by an earlier group is skipped by later groups and folders.")]
        public PaletteGroup[] groups = { };

        [Header("Scene")]
        [Tooltip("Root object new pieces go under (as a 'Level Editor' child). Without it a fallback root is created.")]
        public string environmentRoot = "=== ENVIRONMENT ===";
        public string wallLayer = "Wall";
        public string groundLayer = "Ground";

        [Header("Naming rules")]
        [Tooltip("Prefabs under a folder with this name, or starting with the wall prefix, go on the wall layer.")]
        public string wallPathToken = "/Walls/";
        public string wallNamePrefix = "MOD_Wall";
        [Tooltip("Prefabs under a folder with this name go on the ground layer.")]
        public string floorPathToken = "/Floor/";
        public string wallNameToken = "Wall";
        public string floorNameToken = "Floor";
        public string ceilingNameToken = "Ceiling";
        [Tooltip("Ceiling prefabs containing this are fixtures, not tiles.")]
        public string ceilingExcludeToken = "Light";
        [Tooltip("Wall pieces containing one of these are cut into wall runs (Insert mode).")]
        public string[] insertNameTokens = { "Door", "Window", "Vent" };
        public string doorNameToken = "Door";
        public string longDoorNameToken = "4m";

        [Header("Room kit")]
        public GameObject floor;
        public GameObject ceiling;
        public GameObject wall;
        public GameObject innerCorner;
        public GameObject outerCorner;
        public GameObject door;
        public GameObject doorLong;

        private static LevelEditorProfile s_active;

        /// <summary>The profile in use: the first one in the project, else generic defaults (an empty palette).</summary>
        public static LevelEditorProfile Active
        {
            get
            {
                if (s_active != null) return s_active;
                string guid = AssetDatabase.FindAssets("t:" + nameof(LevelEditorProfile)).FirstOrDefault();
                if (guid != null) s_active = AssetDatabase.LoadAssetAtPath<LevelEditorProfile>(AssetDatabase.GUIDToAssetPath(guid));
                if (s_active == null)
                {
                    s_active = CreateInstance<LevelEditorProfile>();
                    s_active.hideFlags = HideFlags.HideAndDontSave;
                }
                return s_active;
            }
        }

        internal static void ClearCache() => s_active = null;

        public bool HasLayers => LayerMask.NameToLayer(wallLayer) >= 0;
    }
}
