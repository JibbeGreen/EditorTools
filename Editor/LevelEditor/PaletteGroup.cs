using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Greeny.Editor.LevelEditing
{
    /// <summary>
    /// One extra palette category of a <see cref="LevelEditorProfile"/>: the prefabs under <see cref="folders"/> whose
    /// root carries a component of <see cref="componentType"/> (e.g. every Pawn). Used for things that are not level
    /// pieces, such as characters, so they are placed one at a time under their own scene root.
    /// </summary>
    [Serializable]
    public sealed class PaletteGroup
    {
        [Tooltip("Category name shown in the palette.")]
        public string category = "Characters";
        [Tooltip("Project folders scanned for prefabs (sub-folders included).")]
        public string[] folders = { };
        [Tooltip("Optional: only prefabs whose root has a component of this type (or a subclass). Full name " +
                 "(Namespace.Type) or just the type name. Empty: every prefab.")]
        public string componentType = "";
        [Tooltip("Optional: name of a root GameObject in the active scene that placed instances go under (created when " +
                 "missing). Empty: the usual Level Editor root, grouped by category.")]
        public string sceneRoot = "";
        [Tooltip("Place one at a time: a drag places a single instance instead of a row.")]
        public bool singlesOnly = true;

        [NonSerialized] private Type _type;
        [NonSerialized] private string _resolvedName;

        /// <summary>True when <paramref name="p_prefab"/> passes the component filter.</summary>
        public bool Accepts(GameObject p_prefab)
        {
            if (p_prefab == null) return false;
            if (string.IsNullOrWhiteSpace(componentType)) return true;
            Type type = ResolveType();
            return type != null && p_prefab.GetComponent(type) != null;
        }

        private Type ResolveType()
        {
            string name = componentType.Trim();
            if (_resolvedName == name) return _type;
            _resolvedName = name;
            _type = TypeCache.GetTypesDerivedFrom<Component>().FirstOrDefault(t => t.FullName == name)
                    ?? TypeCache.GetTypesDerivedFrom<Component>().FirstOrDefault(t => t.Name == name);
            if (_type == null) Debug.LogWarning($"[Level Editor] Palette group '{category}': no component type '{name}'.");
            return _type;
        }
    }
}
