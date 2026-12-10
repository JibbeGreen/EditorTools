using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Greeny.Editor.CharacterDesigning
{
    /// <summary>
    /// Project setup of the Character Designer: where characters live, which prefabs are the class templates new
    /// characters derive from, and the camera focus points. Create one via Assets/Create/Greeny/Character Designer
    /// Profile; the first one found in the project is used.
    /// </summary>
    [CreateAssetMenu(fileName = "CharacterDesignerProfile", menuName = "Greeny/Character Designer Profile")]
    public sealed class CharacterDesignerProfile : ScriptableObject
    {
        [Serializable]
        public sealed class CharacterClass
        {
            [Tooltip("Shown on the class badge and in the New Character wizard.")]
            public string name = "Class";
            [Tooltip("The class prefab. New characters are prefab variants of it.")]
            public GameObject prefab;
            [Tooltip("Sub-folder of the characters folder new characters of this class go into.")]
            public string group = "Characters";
            public Color color = new(0.84f, 0.67f, 0.35f);
        }

        [Serializable]
        public sealed class FocusPreset
        {
            public string name = "Full";
            [Tooltip("Transforms to frame: a name (first match, depth-first) or a path from the root (Model/Head). A " +
                     "transform with a renderer frames its bounds. Several are averaged. None found = use the height fraction.")]
            public string[] transforms = { };
            [Tooltip("Fallback: height of the focus point as a fraction of the character's height (0 = feet).")]
            [Range(0f, 1f)] public float heightFraction = 0.5f;
            [Tooltip("Radius of the framed sphere, as a fraction of the character's height. 0 = whole character.")]
            [Range(0f, 1f)] public float radius;
        }

        [Header("Characters")]
        [Tooltip("Root folder of named characters. Each character gets <root>/<group>/<AssetName>/.")]
        public string charactersFolder = "Assets/Characters";
        public List<CharacterClass> classes = new();

        [Header("Model")]
        [Tooltip("Name of the child that holds the character's model (the renderers and the Animator).")]
        public string modelName = "Model";
        [Tooltip("Pose shown when a character opens: the first animation clip whose name contains this.")]
        public string defaultPose = "Idle";

        [Header("Appearance")]
        [Tooltip("Renderers (by name, under the model) the Appearance page lists. Empty = every skinned/mesh renderer " +
                 "under the model.")]
        public string[] appearanceRenderers = { };
        [Tooltip("Material colour properties tried in order (URP Lit uses _BaseColor).")]
        public string[] colorProperties = { "_BaseColor", "_Color" };
        [Tooltip("Swatches offered for every material colour.")]
        public Color[] palette =
        {
            // skin
            new(0.98f, 0.86f, 0.74f), new(0.92f, 0.74f, 0.58f), new(0.76f, 0.56f, 0.40f),
            new(0.55f, 0.38f, 0.26f), new(0.36f, 0.24f, 0.17f), new(0.22f, 0.15f, 0.11f),
            // cloth
            new(0.95f, 0.95f, 0.93f), new(0.62f, 0.64f, 0.66f), new(0.22f, 0.23f, 0.25f), new(0.08f, 0.08f, 0.09f),
            new(0.74f, 0.16f, 0.14f), new(0.89f, 0.47f, 0.16f), new(0.93f, 0.78f, 0.25f), new(0.38f, 0.62f, 0.27f),
            new(0.16f, 0.45f, 0.36f), new(0.20f, 0.42f, 0.72f), new(0.15f, 0.20f, 0.38f), new(0.48f, 0.30f, 0.62f),
        };

        [Header("Camera")]
        public List<FocusPreset> focusPresets = new()
        {
            new FocusPreset { name = "Full", heightFraction = 0.5f, radius = 0f },
            new FocusPreset { name = "Head", transforms = new[] { "Head" }, heightFraction = 0.9f, radius = 0.16f },
            new FocusPreset { name = "Torso", transforms = new[] { "Spine", "Chest" }, heightFraction = 0.62f, radius = 0.3f },
            new FocusPreset { name = "Hands", transforms = new[] { "LeftHand", "RightHand" }, heightFraction = 0.5f, radius = 0.25f },
            new FocusPreset { name = "Feet", transforms = new[] { "LeftFoot", "RightFoot" }, heightFraction = 0.06f, radius = 0.2f },
        };

        private static CharacterDesignerProfile s_active;

        /// <summary>The profile in use: the first one in the project, else generic defaults.</summary>
        public static CharacterDesignerProfile Active
        {
            get
            {
                if (s_active != null) return s_active;
                string guid = AssetDatabase.FindAssets("t:" + nameof(CharacterDesignerProfile)).FirstOrDefault();
                if (guid != null)
                    s_active = AssetDatabase.LoadAssetAtPath<CharacterDesignerProfile>(AssetDatabase.GUIDToAssetPath(guid));
                if (s_active == null)
                {
                    s_active = CreateInstance<CharacterDesignerProfile>();
                    s_active.hideFlags = HideFlags.HideAndDontSave;
                }
                return s_active;
            }
        }

        [InitializeOnLoadMethod]
        private static void HookCache() => EditorApplication.projectChanged += () => s_active = null;

        /// <summary>The class a prefab belongs to: itself, or the nearest class prefab up its variant chain.</summary>
        public CharacterClass ClassOf(GameObject p_prefab)
        {
            for (GameObject current = p_prefab; current != null;
                 current = PrefabUtility.GetCorrespondingObjectFromSource(current))
            {
                foreach (CharacterClass c in classes)
                    if (c.prefab == current) return c;
            }
            return null;
        }

        public bool IsClassPrefab(GameObject p_prefab) => classes.Any(c => c.prefab == p_prefab);
    }
}
