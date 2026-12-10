using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Greeny.Editor.LevelEditing
{
    /// <summary>What a <see cref="LevelEditorExtension"/> may read from, and ask of, the Level Editor.</summary>
    public sealed class LevelEditorContext
    {
        internal static readonly LevelEditorContext Instance = new();

        public static LevelEditorContext Current => Instance;

        private static LevelEditor E => LevelEditor.Instance;

        private LevelEditorContext() { }

        /// <summary>Key prefix for your own EditorPrefs (append a name).</summary>
        public const string PrefPrefix = LevelEditor.Pref;

        public bool SelectMode => E.IsSelectMode;
        public bool PlaceMode => E.IsPlaceMode;

        /// <summary>The palette piece in use, or null.</summary>
        public GameObject CurrentPiece => E.CurrentPiece;

        public Vector2 GridOffset => E.GridOffsetXZ;

        /// <summary>Height things are placed at (floor under the cursor, else the level height).</summary>
        public float BaseY => E.PlacementY;

        /// <summary>Ctrl is held: no grid snapping.</summary>
        public bool FreeSnap => E.FreeSnap;

        /// <summary>One-line hint shown in the Scene view HUD.</summary>
        public string Status { set => E.SetStatus(value); }

        /// <summary>The Scene view mouse ray, if the mouse was over the Scene view in the last two seconds.</summary>
        public bool TryGetMouseRay(out Ray p_ray) => E.TryGetMouseRay(out p_ray);

        public List<Transform> SelectedTargets() => E.SelectedTargetList();

        /// <summary>Where new pieces go (the Level Editor root of the active scene).</summary>
        public Transform GetRoot() => E.GetRootTransform();

        /// <summary>Where new pieces go in <paramref name="p_scene"/> (its Level Editor root, created on demand).</summary>
        public Transform GetRoot(Scene p_scene) => E.GetRootTransform(p_scene);

        /// <summary>Shows <paramref name="p_prefab"/> as the palette's current piece without changing the mode or the selection.</summary>
        public void HighlightPiece(GameObject p_prefab) => E.HighlightPiece(p_prefab);

        /// <summary>
        /// The wall/floor face under <paramref name="p_ray"/> in any loaded scene, its normal snapped to the nearest world
        /// axis and the point snapped along the face (quarter metres, 5 cm with Ctrl). On walls the height is the floor
        /// height + <paramref name="p_wallHeight"/>, or the mouse height (5 cm steps) when null. Objects under a
        /// BooleanModifier (holes, grilles, ducts) are skipped.
        /// </summary>
        public bool TryGetSurface(Ray p_ray, float? p_wallHeight, out LevelSurfaceHit p_hit) => E.TryGetSurface(p_ray, p_wallHeight, out p_hit);

        public Transform FindOrCreateChild(Transform p_parent, string p_name, int p_layer = -1) => E.FindOrCreateChildTransform(p_parent, p_name, p_layer);

        /// <summary>Draws a ghost of the prefab (a single instance, or a row of <paramref name="p_count"/> at <paramref name="p_offset"/>).</summary>
        public void DrawGhost(GameObject p_prefab, Vector3 p_position, Quaternion p_rotation, Vector3 p_scale, int p_count = 1, Vector3 p_offset = default) =>
            E.DrawGhostPiece(p_prefab, p_position, p_rotation, p_scale, p_count, p_offset);

        public void Repaint() => LevelEditor.RepaintAll();
    }

    /// <summary>A snapped point on a level surface (see <see cref="LevelEditorContext.TryGetSurface"/>).</summary>
    public struct LevelSurfaceHit
    {
        public Vector3 Point;     // snapped point on the face
        public Vector3 Normal;    // out of the face, axis aligned
        public Collider Collider; // what was hit (its scene and layer)
        public Scene Scene => Collider != null ? Collider.gameObject.scene : default;
        public int Layer => Collider != null ? Collider.gameObject.layer : 0;
    }
}
