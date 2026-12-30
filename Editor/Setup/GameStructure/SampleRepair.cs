using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace Greeny.EditorTools.Setup.GameStructure
{
    /// <summary>
    /// The sample prefabs use fonts and pictures of the game they were made in, which a new project doesn't have. These
    /// fixes go on the instances and variants the setup makes, not on the samples.
    /// </summary>
    static class SampleRepair
    {
        /// <summary>Texts get the default font. Pictures that are missing are hidden: an empty Image draws a white box.</summary>
        public static void Apply(GameObject root)
        {
            foreach (var text in root.GetComponentsInChildren<TMP_Text>(true))
            {
                using var serialized = new SerializedObject(text);
                var font = serialized.FindProperty("m_fontAsset");
                if (font.objectReferenceValue != null) continue;
                font.objectReferenceValue = TMP_Settings.defaultFontAsset;
                serialized.FindProperty("m_sharedMaterial").objectReferenceValue = TMP_Settings.defaultFontAsset.material;
                serialized.ApplyModifiedPropertiesWithoutUndo();
            }

            foreach (var image in root.GetComponentsInChildren<Image>(true))
            {
                using var serialized = new SerializedObject(image);
                if (!ClearMissing(serialized.FindProperty("m_Sprite"))) continue;
                serialized.FindProperty("m_Enabled").boolValue = false;
                serialized.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        /// <summary>Gives full-screen pictures that are missing a plain colour, so they still cover the screen.</summary>
        public static void FillBackgrounds(GameObject root, Color color)
        {
            foreach (var image in root.GetComponentsInChildren<Image>(true))
            {
                using var serialized = new SerializedObject(image);
                if (!ClearMissing(serialized.FindProperty("m_Sprite"))) continue;
                serialized.FindProperty("m_Color").colorValue = color;
                serialized.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        // True when it pointed at an asset that isn't in the project; an empty field is left as it is.
        static bool ClearMissing(SerializedProperty property)
        {
            if (property.objectReferenceValue != null || property.objectReferenceEntityIdValue.Equals(default(EntityId))) return false;
            property.objectReferenceValue = null;
            return true;
        }
    }
}
