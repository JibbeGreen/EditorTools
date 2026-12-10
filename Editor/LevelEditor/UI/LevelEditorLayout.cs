using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Overlays;
using UnityEngine;

namespace Greeny.Editor.LevelEditing
{
    /// <summary>Implemented by floating Level Editor overlays so the layout can measure them.</summary>
    internal interface ILayoutOverlay
    {
        float ContentWidth { get; }
    }

    /// <summary>
    /// Keeps the mode bar overlay centred at the top of the Scene view. A position you drag it to is remembered as an
    /// offset; if you dock it, it is left alone.
    /// </summary>
    internal static class LevelEditorLayout
    {
        public const string ModeBarId = "pp-level-editor-modes";
        public const string SettingsId = "pp-level-editor-tools";
        public const string StatusId = "pp-level-editor-status";
        private const float StatusTop = 64f; // below the mode bar

        private const float Margin = 8f;
        private const string Key = "Greeny.LevelEditor.layout.";

        private static Vector2? s_lastSet;
        private static Vector2 s_lastCanvas;
        private static bool s_requested;

        /// <summary>Positions the mode bar once it exists (the tool was just activated).</summary>
        public static void Request()
        {
            s_requested = true;
            s_lastCanvas = default;
        }

        /// <summary>Called from every Scene view repaint while the tool is active.</summary>
        public static void Tick(SceneView p_view)
        {
            if (!LevelEditor.Painting || p_view == null || p_view.rootVisualElement == null) return;
            Vector2 canvas = p_view.rootVisualElement.layout.size;
            if ((canvas - s_lastCanvas).sqrMagnitude < 0.5f && !s_requested) return;
            s_requested = false;
            Apply(p_view, !LevelPrefs.GetBool(Key + "placed", false));
        }

        /// <summary>Back to the default spot: floating, centred.</summary>
        public static void Reset()
        {
            LevelPrefs.SetFloat(Key + ModeBarId + ".ox", 0f);
            LevelPrefs.SetFloat(Key + ModeBarId + ".oy", 0f);
            LevelPrefs.SetBool(Key + "statusPlaced", false);
            LevelPrefs.SetBool(Key + StatusId + ".saved", false);
            foreach (SceneView view in SceneView.sceneViews)
                if (view != null) Apply(view, true);
        }

        private static void Apply(SceneView p_view, bool p_force)
        {
            Vector2 canvas = p_view.rootVisualElement.layout.size;
            if (float.IsNaN(canvas.x) || canvas.x < 100f || canvas.y < 100f) return;
            s_lastCanvas = canvas;

            PlaceStatus(p_view, canvas);
            if (!p_view.TryGetOverlay(ModeBarId, out Overlay overlay)) return;
            if (p_force && !overlay.floating) overlay.Undock();
            if (!overlay.floating) return; // docked by the user: leave it alone

            float width = overlay is ILayoutOverlay sized ? sized.ContentWidth : 340f;
            string key = Key + ModeBarId;
            Vector2 offset = new(LevelPrefs.GetFloat(key + ".ox", 0f), LevelPrefs.GetFloat(key + ".oy", 0f));
            if (!p_force && s_lastSet.HasValue && (overlay.floatingPosition - s_lastSet.Value).sqrMagnitude > 1f)
            {
                offset += overlay.floatingPosition - s_lastSet.Value; // the user dragged it: remember where
                LevelPrefs.SetFloat(key + ".ox", offset.x);
                LevelPrefs.SetFloat(key + ".oy", offset.y);
            }

            overlay.floatingPosition = new Vector2((canvas.x - width) * 0.5f, Margin) + offset;
            s_lastSet = overlay.floatingPosition;
            if (p_force) LevelPrefs.SetBool(Key + "placed", true);
        }
    
        /// <summary>
        /// Status overlay: put below the mode bar the first time in each Scene view (and after Reset). From then on it stays where you
        /// drag or dock it (Unity saves overlay positions itself).
        /// </summary>
        private static void PlaceStatus(SceneView p_view, Vector2 p_canvas)
        {
            if (!p_view.TryGetOverlay(StatusId, out Overlay overlay)) return;
            // A Scene view that never had it (new window, or a layout switch) shows it in the top-left corner.
            bool unplaced = overlay.floating && overlay.floatingPosition.sqrMagnitude < 4f;
            if (LevelPrefs.GetBool(Key + "statusPlaced", false) && !unplaced) return;
            if (!overlay.floating) overlay.Undock();
            float width = overlay is ILayoutOverlay sized ? sized.ContentWidth : 600f;
            Vector2 spot = new(Mathf.Max(Margin, (p_canvas.x - width) * 0.5f), StatusTop);
            if (LevelPrefs.GetBool(Key + StatusId + ".saved", false))
                spot = new Vector2(LevelPrefs.GetFloat(Key + StatusId + ".x", spot.x), LevelPrefs.GetFloat(Key + StatusId + ".y", spot.y));
            spot.x = Mathf.Clamp(spot.x, 0f, Mathf.Max(0f, p_canvas.x - 80f));
            spot.y = Mathf.Clamp(spot.y, 0f, Mathf.Max(0f, p_canvas.y - 40f));
            overlay.floatingPosition = spot;
            LevelPrefs.SetBool(Key + "statusPlaced", true);
        }
    
        /// <summary>
        /// The tool is exiting: remember where the status overlay floats, since an editor layout switch reloads the
        /// Scene view from its file next time and would forget it.
        /// </summary>
        public static void Remember()
        {
            SceneView view = SceneView.lastActiveSceneView;
            if (view == null || !view.TryGetOverlay(StatusId, out Overlay overlay) || !overlay.floating) return;
            if (overlay.floatingPosition.sqrMagnitude < 4f) return;
            LevelPrefs.SetFloat(Key + StatusId + ".x", overlay.floatingPosition.x);
            LevelPrefs.SetFloat(Key + StatusId + ".y", overlay.floatingPosition.y);
            LevelPrefs.SetBool(Key + StatusId + ".saved", true);
        }
    }
}
