using System.Collections.Generic;
using Greeny.Utilities.Modifiers;
using Greeny.Utilities.Modifiers.EditorTools;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Greeny.Editor.LevelEditing
{
    /// <summary>
    /// Surface pieces: palette prefabs whose root is a <see cref="BooleanModifier"/> (vent holes, plain boolean boxes).
    /// In Place mode they stick to the wall/floor face under the mouse (in whichever loaded scene that face is) instead
    /// of the floor grid, and are created in that face's scene so the box cuts it. R turns the box about the face normal.
    /// </summary>
    internal sealed partial class LevelEditor
    {
        private const string SurfaceGroup = "Openings";
        private static readonly Color SurfaceColor = new(1f, 0.55f, 0.15f, 0.9f);

        internal static bool IsSurfacePiece(GameObject p_prefab) => p_prefab != null && p_prefab.GetComponent<BooleanModifier>() != null;

        internal bool TryGetSurface(Ray p_ray, float? p_wallHeight, out LevelSurfaceHit p_hit)
        {
            p_hit = default;
            RaycastHit[] hits = Physics.RaycastAll(p_ray, 500f, ~0, QueryTriggerInteraction.Ignore);
            System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
            foreach (RaycastHit hit in hits)
            {
                Scene scene = hit.collider.gameObject.scene;
                if (!scene.IsValid() || !scene.isLoaded || hit.collider.GetComponentInParent<BooleanModifier>() != null) continue;

                Vector3 n = hit.normal;
                Vector3 a = new(Mathf.Abs(n.x), Mathf.Abs(n.y), Mathf.Abs(n.z));
                Vector3 normal = a.x >= a.y && a.x >= a.z ? new Vector3(Mathf.Sign(n.x), 0f, 0f)
                    : a.y >= a.z ? new Vector3(0f, Mathf.Sign(n.y), 0f) : new Vector3(0f, 0f, Mathf.Sign(n.z));
                Vector3 point = hit.point;

                float snap = _free ? 0.05f : 0.25f;
                for (int axis = 0; axis < 3; axis += 2) // x, z: along the face only
                {
                    if (Mathf.Abs(normal[axis]) > 0.5f) continue;
                    float offset = axis == 0 ? _gridOffset.x : _gridOffset.y;
                    point[axis] = Mathf.Round((point[axis] - offset) / snap) * snap + offset;
                }
                if (Mathf.Abs(normal.y) < 0.5f)
                    point.y = p_wallHeight.HasValue && !_free
                        ? FloorBelow(point + normal * 0.1f, scene) + p_wallHeight.Value
                        : Mathf.Round(point.y / 0.05f) * 0.05f;

                p_hit = new LevelSurfaceHit { Point = point, Normal = normal, Collider = hit.collider };
                return true;
            }
            return false;
        }

        /// <summary>Top of the floor (Ground layer, same scene) below <paramref name="p_point"/>, else the placement height.</summary>
        private float FloorBelow(Vector3 p_point, Scene p_scene)
        {
            int groundLayer = GroundLayer;
            if (groundLayer >= 0)
            {
                RaycastHit[] hits = Physics.RaycastAll(p_point + Vector3.up * 0.05f, Vector3.down, 20f, 1 << groundLayer, QueryTriggerInteraction.Ignore);
                System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
                foreach (RaycastHit hit in hits)
                    if (hit.collider.gameObject.scene == p_scene && hit.normal.y > 0.7f) return Mathf.Round(hit.point.y * 100f) / 100f;
            }
            return BaseY;
        }

        /// <summary>Pose of a surface piece's root on a face: the box's mouth on the face, turned by the yaw about the normal.</summary>
        private (Vector3 Position, Quaternion Rotation) SurfacePose(GameObject p_prefab, LevelSurfaceHit p_hit)
        {
            var box = p_prefab.GetComponent<BooleanModifier>();
            Quaternion rotation = BooleanModifier.FaceRotation(p_hit.Normal) * Quaternion.Euler(0f, 0f, _yaw);
            Vector3 position = p_hit.Point - p_hit.Normal * (box.size.z * 0.5f - box.front);
            return (position, rotation);
        }

        private float? SurfaceHeight(GameObject p_prefab) => LevelEditorExtensions.SurfaceHeight(LevelEditorContext.Instance, p_prefab);

        private void DrawSurfacePreview(Ray p_ray)
        {
            if (!TryGetSurface(p_ray, SurfaceHeight(_current), out LevelSurfaceHit hit))
            {
                _status = $"{_current.name}: hover a wall or floor";
                return;
            }
            (Vector3 position, Quaternion rotation) = SurfacePose(_current, hit);
            DrawSpecs(new List<Spec> { new() { Prefab = _current, Position = position, Rotation = rotation } }, GhostColor);

            var box = _current.GetComponent<BooleanModifier>();
            Handles.matrix = Matrix4x4.TRS(position, rotation, Vector3.one);
            Handles.color = SurfaceColor;
            Handles.DrawWireCube(Vector3.zero, box.size);
            Handles.matrix = Matrix4x4.identity;
            _status = $"{_current.name} on {hit.Collider.name} ({hit.Scene.name})  ·  click to cut  ·  R turns it";
        }

        private void PlaceSurfacePiece(Ray p_ray)
        {
            if (!TryGetSurface(p_ray, SurfaceHeight(_current), out LevelSurfaceHit hit)) return;
            (Vector3 position, Quaternion rotation) = SurfacePose(_current, hit);

            Undo.IncrementCurrentGroup();
            Undo.SetCurrentGroupName("Place " + _current.name);
            int group = Undo.GetCurrentGroup();

            Transform parent = FindOrCreateChild(GetRoot(hit.Scene), SurfaceGroup, -1);
            var go = (GameObject)PrefabUtility.InstantiatePrefab(_current, parent);
            Undo.RegisterCreatedObjectUndo(go, "Place " + _current.name);
            go.transform.SetPositionAndRotation(position, rotation);
            GameObjectUtility.SetStaticEditorFlags(go, GameObjectUtility.GetStaticEditorFlags(parent.gameObject));

            var box = go.GetComponent<BooleanModifier>();
            if (box.targets == BooleanModifier.TargetMode.Layers && (box.layers.value & (1 << hit.Layer)) == 0)
            {
                box.layers |= 1 << hit.Layer; // cut what it was put on, whatever its layer
                PrefabUtility.RecordPrefabInstancePropertyModifications(box);
            }
            BooleanModifierSystem.Apply(box);

            Undo.CollapseUndoOperations(group);
            Selection.activeGameObject = go;
        }
    }
}
