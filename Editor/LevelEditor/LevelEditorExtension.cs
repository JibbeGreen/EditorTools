using System.Collections.Generic;
using UnityEngine;

namespace Greeny.Editor.LevelEditing
{
    /// <summary>
    /// Plug-in point for project-specific tools inside the Level Editor (for example vents and ducts). Derive, then
    /// register one instance from an <c>[InitializeOnLoad]</c> static constructor with <see cref="Register"/>.
    /// All hooks are optional.
    /// </summary>
    public abstract class LevelEditorExtension
    {
        private static readonly List<LevelEditorExtension> s_all = new();

        internal static IReadOnlyList<LevelEditorExtension> All => s_all;

        public static void Register(LevelEditorExtension p_extension)
        {
            if (p_extension != null && !s_all.Contains(p_extension)) s_all.Add(p_extension);
        }

        /// <summary>Settings were (re)loaded or are about to be saved: read or write your own EditorPrefs.</summary>
        public virtual void OnSettingsLoaded(LevelEditorContext p_context) { }
        public virtual void OnSettingsSaved(LevelEditorContext p_context) { }

        /// <summary>Mouse move / down / drag in the Scene view, before the editor handles it.</summary>
        public virtual void OnPointerEvent(LevelEditorContext p_context, Event p_event, Ray p_ray) { }

        /// <summary>True while the extension has something under the pointer that should take clicks (keeps the Scene view from deselecting).</summary>
        public virtual bool WantsPointer => false;

        /// <summary>True while a drag started by this extension is running.</summary>
        public virtual bool IsDragging => false;

        /// <summary>Mouse down. Return true to consume the click (and usually start a drag).</summary>
        public virtual bool OnClick(LevelEditorContext p_context, bool p_selectMode) => false;

        public virtual void OnDrag(LevelEditorContext p_context, Ray p_ray) { }
        public virtual void OnDragEnd(LevelEditorContext p_context) { }
        public virtual void OnCancelDrag() { }

        /// <summary>Scene view repaint, in Select mode and in the placing modes.</summary>
        public virtual void DrawScene(LevelEditorContext p_context) { }

        /// <summary>True when the placing ghost should be hidden (the extension draws its own).</summary>
        public virtual bool SuppressesPlacementGhost(LevelEditorContext p_context) => false;

        /// <summary>Foldout(s) in the settings panel while in Select mode.</summary>
        public virtual void DrawSettingsGUI(LevelEditorContext p_context) { }

        /// <summary>Extra rows in the selection panel.</summary>
        public virtual void DrawSelectionGUI(LevelEditorContext p_context, IReadOnlyList<Transform> p_targets) { }

        /// <summary>Maps a picked object to the object the editor should act on (for example a grille to its cutter box), or null.</summary>
        public virtual Transform ResolveTarget(GameObject p_picked) => null;

        /// <summary>Mouse wheel over the Scene view (<paramref name="p_delta"/> &gt; 0: scrolled down). Return true to consume it (no zoom).</summary>
        public virtual bool OnScroll(LevelEditorContext p_context, float p_delta) => false;

        /// <summary>A palette tile was clicked. Return true to handle it yourself (no swap, no mode change).</summary>
        public virtual bool OnPaletteClick(LevelEditorContext p_context, GameObject p_prefab) => false;

        /// <summary>
        /// Height above the floor at which a surface piece (a prefab with a BooleanModifier root) sits on walls, or null
        /// to follow the mouse. The first extension that answers wins.
        /// </summary>
        public virtual float? SurfaceHeight(LevelEditorContext p_context, GameObject p_prefab) => null;
    }

    internal static class LevelEditorExtensions
    {
        public static bool WantsPointer { get { foreach (var e in LevelEditorExtension.All) if (e.WantsPointer) return true; return false; } }
        public static bool IsDragging { get { foreach (var e in LevelEditorExtension.All) if (e.IsDragging) return true; return false; } }

        public static void SettingsLoaded(LevelEditorContext p_c) { foreach (var e in LevelEditorExtension.All) e.OnSettingsLoaded(p_c); }
        public static void SettingsSaved(LevelEditorContext p_c) { foreach (var e in LevelEditorExtension.All) e.OnSettingsSaved(p_c); }
        public static void PointerEvent(LevelEditorContext p_c, Event p_e, Ray p_r) { foreach (var e in LevelEditorExtension.All) e.OnPointerEvent(p_c, p_e, p_r); }
        public static void Drag(LevelEditorContext p_c, Ray p_r) { foreach (var e in LevelEditorExtension.All) if (e.IsDragging) e.OnDrag(p_c, p_r); }
        public static void DragEnd(LevelEditorContext p_c) { foreach (var e in LevelEditorExtension.All) if (e.IsDragging) e.OnDragEnd(p_c); }
        public static void CancelDrag() { foreach (var e in LevelEditorExtension.All) e.OnCancelDrag(); }
        public static void DrawScene(LevelEditorContext p_c) { foreach (var e in LevelEditorExtension.All) e.DrawScene(p_c); }
        public static void DrawSettingsGUI(LevelEditorContext p_c) { foreach (var e in LevelEditorExtension.All) e.DrawSettingsGUI(p_c); }
        public static void DrawSelectionGUI(LevelEditorContext p_c, IReadOnlyList<Transform> p_t) { foreach (var e in LevelEditorExtension.All) e.DrawSelectionGUI(p_c, p_t); }

        public static bool Click(LevelEditorContext p_c, bool p_select)
        {
            foreach (var e in LevelEditorExtension.All) if (e.OnClick(p_c, p_select)) return true;
            return false;
        }

        public static bool SuppressesPlacementGhost(LevelEditorContext p_c)
        {
            foreach (var e in LevelEditorExtension.All) if (e.SuppressesPlacementGhost(p_c)) return true;
            return false;
        }

        public static bool Scroll(LevelEditorContext p_c, float p_delta)
        {
            foreach (var e in LevelEditorExtension.All) if (e.OnScroll(p_c, p_delta)) return true;
            return false;
        }

        public static bool PaletteClick(LevelEditorContext p_c, GameObject p_prefab)
        {
            foreach (var e in LevelEditorExtension.All) if (e.OnPaletteClick(p_c, p_prefab)) return true;
            return false;
        }

        public static float? SurfaceHeight(LevelEditorContext p_c, GameObject p_prefab)
        {
            foreach (var e in LevelEditorExtension.All)
            {
                float? height = e.SurfaceHeight(p_c, p_prefab);
                if (height.HasValue) return height;
            }
            return null;
        }

        public static Transform ResolveTarget(GameObject p_picked)
        {
            foreach (var e in LevelEditorExtension.All)
            {
                Transform t = e.ResolveTarget(p_picked);
                if (t != null) return t;
            }
            return null;
        }
    }
}
