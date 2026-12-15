using System.Collections.Generic;
using System.Linq;
using Greeny.Utilities.Modifiers;
using UnityEditor;
using UnityEngine;

namespace Greeny.Editor.LevelEditing
{
    /// <summary>
    /// Select mode: pick existing pieces/runs, move them on the grid, rotate, swap and edit them. Double-click picks
    /// the single piece of a run under the cursor (double-click again for the whole run); dragging such a piece detaches
    /// it from its run first.
    /// </summary>
    internal sealed partial class LevelEditor
    {
        private static readonly Color SelectColor = new(0.35f, 0.8f, 1f, 1f);
        private static readonly Color HoverColor = new(1f, 1f, 1f, 0.6f);

        private bool _moving, _moveRecorded;
        private int _moveGroup = -1;
        private Vector3 _moveStart;
        private readonly List<Transform> _moveTargets = new();
        private readonly List<Vector3> _moveOrigins = new();

        /// <summary>Selected objects resolved to what the editor acts on (runs, outermost prefab instances).</summary>
        private static List<Transform> SelectedTargets()
        {
            var result = new List<Transform>();
            foreach (GameObject go in Selection.gameObjects)
            {
                if (go == null || !go.scene.IsValid()) continue; // skip assets
                // A run piece selected itself (double-click, Pick Pieces, hierarchy) stays a piece.
                Transform t = go.GetComponent<ArrayModifier>() != null || IsRunPiece(go.transform) ? go.transform : ResolveTarget(go);
                if (t != null && !result.Contains(t)) result.Add(t);
            }
            return result;
        }

        // ------------------------------------------------------------------
        // Scene interaction
        // ------------------------------------------------------------------

        /// <summary>Pieces a palette click (or T) can swap: runs, prefab instances and pieces inside runs.</summary>
        private static bool IsSwappable(Transform p_t) => p_t != null && (IsRunPiece(p_t) || SourcePrefab(p_t) != null);

        private void OnSelectClick(Event p_e)
        {
            if (LevelEditorExtensions.Click(LevelEditorContext.Instance, true)) return;
            if (p_e.clickCount == 2 && OnSelectDoubleClick()) return;
            Transform target = ResolveSelectTarget(_hoverObject);
            if (target == null)
            {
                Selection.activeObject = null;
                return;
            }

            bool additive = p_e.shift || p_e.control || p_e.command;
            var selection = SelectedTargets();
            if (additive)
            {
                if (selection.Contains(target)) selection.Remove(target);
                else selection.Add(target);
                Selection.objects = selection.Select(t => (Object)t.gameObject).ToArray();
                return;
            }

            if (!selection.Contains(target))
            {
                Selection.activeGameObject = target.gameObject;
                selection = new List<Transform> { target };
            }

            // Start a grid move of the whole selection. Pieces inside runs are detached from their run once the drag
            // actually moves (the run would regenerate them otherwise).
            if (!_hasCursor) return;
            _moving = true;
            _moveRecorded = false;
            _moveGroup = -1;
            _moveStart = _cursor;
            _moveStartRaw = _cursorRaw;
            _moveTargets.Clear();
            _moveOrigins.Clear();
            foreach (Transform t in selection)
            {
                _moveTargets.Add(t);
                _moveOrigins.Add(t.position);
            }
        }

        /// <summary>Double-click: the piece of the run under the cursor, or (piece already selected) its whole run.</summary>
        private bool OnSelectDoubleClick()
        {
            ArrayModifierElement element = _hoverObject != null ? _hoverObject.GetComponentInParent<ArrayModifierElement>() : null;
            if (element == null || element.Owner == null) return false;
            bool pieceSelected = Selection.gameObjects.Contains(element.gameObject);
            Selection.activeGameObject = pieceSelected ? element.Owner.gameObject : element.gameObject;
            _moving = false;
            return true;
        }

        private void UpdateMove()
        {
            if (!_hasCursor) return;
            if (UsePhysics && UpdatePhysicsMove()) return;
            Vector3 delta = _cursor - _moveStart;
            delta.y = 0f;
            if (delta.sqrMagnitude < 1e-6f && !_moveRecorded) return;

            if (!_moveRecorded)
            {
                Undo.IncrementCurrentGroup();
                _moveGroup = Undo.GetCurrentGroup();
                DetachMovingRunPieces();
                Undo.RecordObjects(_moveTargets.Where(t => t != null).ToArray(), "Move Pieces");
                _moveRecorded = true;
            }
            for (int i = 0; i < _moveTargets.Count; i++)
                if (_moveTargets[i] != null) _moveTargets[i].position = _moveOrigins[i] + delta;
        }

        /// <summary>Run pieces about to be moved become free-standing copies (one undo step with the move).</summary>
        private void DetachMovingRunPieces()
        {
            if (!_moveTargets.Any(IsRunPiece)) return;
            List<Transform> pieces = _moveTargets.Where(IsRunPiece).ToList();
            List<GameObject> detached = SwapRunPieces(pieces, null, true);
            var targets = _moveTargets.Where(t => t != null && !pieces.Contains(t)).Concat(detached.Select(g => g.transform)).ToList();
            _moveTargets.Clear();
            _moveOrigins.Clear();
            foreach (Transform t in targets)
            {
                _moveTargets.Add(t);
                _moveOrigins.Add(t.position);
            }
            Selection.objects = targets.Select(t => (Object)t.gameObject).ToArray();
        }

        /// <summary>Ends a drag-move: the detach and the move undo together.</summary>
        private void EndMove()
        {
            EndPhysicsMove();
            if (_moveGroup >= 0) Undo.CollapseUndoOperations(_moveGroup);
            _moveGroup = -1;
            _moving = false;
        }

        private void CancelMove()
        {
            CancelPhysicsMove();
            if (_moving && _moveRecorded)
                for (int i = 0; i < _moveTargets.Count; i++)
                    if (_moveTargets[i] != null) _moveTargets[i].position = _moveOrigins[i];
            _moving = false;
            _moveTargets.Clear();
            _moveOrigins.Clear();
        }

        // ------------------------------------------------------------------
        // Move gizmo (Unity's position handle on the selection)
        // ------------------------------------------------------------------

        private bool _gizmoMoving;
        private Vector3 _gizmoStart, _gizmoRaw;

        /// <summary>
        /// Unity's move handle at the selection's pivot (Pivot/Center and Local/Global follow the toolbar). X/Z snap to
        /// the grid (Ctrl: free), Y moves in centimetres; run pieces are detached first, like a drag-move, and the whole
        /// gizmo drag is one undo step.
        /// </summary>
        private void DrawMoveGizmo()
        {
            if (_gizmoMoving && GUIUtility.hotControl == 0) EndGizmoMove();

            List<Transform> targets = _gizmoMoving ? _moveTargets.Where(t => t != null).ToList() : SelectedTargets();
            if (targets.Count == 0) return;

            Vector3 pivot = GizmoPivot(targets);
            Quaternion rotation = Tools.pivotRotation == PivotRotation.Local ? targets[0].rotation : Quaternion.identity;
            EditorGUI.BeginChangeCheck();
            Vector3 moved = Handles.PositionHandle(pivot, rotation);
            if (!EditorGUI.EndChangeCheck()) return;

            if (!_gizmoMoving)
            {
                _gizmoMoving = true;
                _moveRecorded = false;
                _moveGroup = -1;
                _gizmoStart = pivot;
                _gizmoRaw = Vector3.zero;
                _moveTargets.Clear();
                _moveOrigins.Clear();
                foreach (Transform t in targets)
                {
                    _moveTargets.Add(t);
                    _moveOrigins.Add(t.position);
                }
            }
            // Unity's sliders report the handle position from where the drag began, so this is the total drag.
            _gizmoRaw = moved - _gizmoStart;
            ApplyGizmoMove(_gizmoRaw, _free);
        }

        private static Vector3 GizmoPivot(List<Transform> p_targets)
        {
            if (Tools.pivotMode != PivotMode.Center) return p_targets[0].position;
            bool any = false;
            Bounds bounds = default;
            foreach (Transform t in p_targets)
            foreach (Renderer r in t.GetComponentsInChildren<Renderer>())
            {
                if (!any) { bounds = r.bounds; any = true; }
                else bounds.Encapsulate(r.bounds);
            }
            return any ? bounds.center : p_targets[0].position;
        }

        /// <summary>
        /// Moves the gizmo's targets by <paramref name="p_raw"/> (unsnapped, since the drag began). Only the axes that
        /// moved snap, so an off-grid piece slid along X keeps its Z.
        /// </summary>
        internal void ApplyGizmoMove(Vector3 p_raw, bool p_free)
        {
            Vector3 desired = _gizmoStart + p_raw;
            if (!p_free)
            {
                Vector3 snapped = SnapXZ(desired);
                if (Mathf.Abs(p_raw.x) > 1e-5f) desired.x = snapped.x;
                if (Mathf.Abs(p_raw.z) > 1e-5f) desired.z = snapped.z;
            }
            if (Mathf.Abs(p_raw.y) > 1e-5f) desired.y = Mathf.Round(desired.y * 100f) / 100f;
            Vector3 delta = desired - _gizmoStart;
            if (delta.sqrMagnitude < 1e-10f && !_moveRecorded) return;

            if (!_moveRecorded)
            {
                Undo.IncrementCurrentGroup();
                Undo.SetCurrentGroupName("Move Pieces");
                _moveGroup = Undo.GetCurrentGroup();
                DetachMovingRunPieces();
                Undo.RecordObjects(_moveTargets.Where(t => t != null).ToArray(), "Move Pieces");
                _moveRecorded = true;
            }
            if (UsePhysics && ApplyPhysicsGizmoMove(p_raw)) return;
            for (int i = 0; i < _moveTargets.Count; i++)
                if (_moveTargets[i] != null) _moveTargets[i].position = _moveOrigins[i] + delta;
        }

        /// <summary>Starts a gizmo move of the current selection without the handle (tests, scripted moves).</summary>
        internal void BeginGizmoMove()
        {
            List<Transform> targets = SelectedTargets();
            _gizmoMoving = targets.Count > 0;
            _moveRecorded = false;
            _moveGroup = -1;
            _moveTargets.Clear();
            _moveOrigins.Clear();
            if (!_gizmoMoving) return;
            _gizmoStart = GizmoPivot(targets);
            foreach (Transform t in targets)
            {
                _moveTargets.Add(t);
                _moveOrigins.Add(t.position);
            }
        }

        internal void EndGizmoMove()
        {
            EndPhysicsMove();
            _gizmoMoving = false;
            if (_moveGroup >= 0) Undo.CollapseUndoOperations(_moveGroup);
            _moveGroup = -1;
            _moveTargets.Clear();
            _moveOrigins.Clear();
        }

        private void DrawSelectPreview()
        {
            _status = null;
            List<Transform> selection = SelectedTargets();
            foreach (Transform t in selection) DrawBounds(t, SelectColor);

            Transform hover = ResolveSelectTarget(_hoverObject);
            if (hover != null && !selection.Contains(hover))
            {
                DrawBounds(hover, HoverColor);
                _status = hover.name;
            }
            if (_moving && _moveTargets.Count > 0 && _moveRecorded)
            {
                Vector3 delta = _moveTargets[0] != null ? _moveTargets[0].position - _moveOrigins[0] : Vector3.zero;
                _status = $"Move ({delta.x:0.##}, {delta.z:0.##})";
                DrawGrid();
            }
            else if (selection.Count > 0) _status ??= string.Join(", ", selection.Take(4).Select(t => t.name)) + (selection.Count > 4 ? " …" : "");
        }

        // ------------------------------------------------------------------
        // Operations
        // ------------------------------------------------------------------

        /// <summary>Rotates the selection about the centre of its bounds (snapped to the grid).</summary>
        private void RotateSelection(float p_degrees)
        {
            List<Transform> targets = SelectedTargets();
            if (targets.Count == 0) return;

            bool any = false;
            Bounds bounds = default;
            foreach (Transform t in targets)
            foreach (Renderer r in t.GetComponentsInChildren<Renderer>())
            {
                if (!any) { bounds = r.bounds; any = true; }
                else bounds.Encapsulate(r.bounds);
            }
            Vector3 pivot = any ? bounds.center : targets[0].position;
            pivot = SnapXZ(pivot);

            Quaternion q = Quaternion.Euler(0f, p_degrees, 0f);
            Undo.RecordObjects(targets.ToArray(), $"Rotate {p_degrees}°");
            foreach (Transform t in targets)
            {
                Vector3 offset = t.position - pivot;
                offset.y = 0f;
                t.position = new Vector3(pivot.x, t.position.y, pivot.z) + q * offset;
                t.rotation = q * t.rotation;
            }
        }

        private void SnapSelection()
        {
            List<Transform> targets = SelectedTargets();
            Undo.RecordObjects(targets.ToArray(), "Snap To Grid");
            foreach (Transform t in targets)
            {
                Vector3 p = SnapXZ(t.position);
                t.position = new Vector3(p.x, t.position.y, p.z);
                Vector3 e = t.eulerAngles;
                t.rotation = Quaternion.Euler(e.x, Mathf.Round(e.y / 90f) * 90f, e.z);
            }
        }

        internal void ReplaceSelectionWithCurrent()
        {
            if (_current == null) return;
            List<Transform> targets = SelectedTargets().Where(IsSwappable).Where(t => IsRunPiece(t) || SourcePrefab(t) != _current).ToList();
            if (targets.Count == 0) return;

            Undo.IncrementCurrentGroup();
            Undo.SetCurrentGroupName("Swap to " + _current.name);
            int group = Undo.GetCurrentGroup();
            var result = new List<Object>();
            foreach (Transform t in targets)
            {
                if (IsRunPiece(t)) continue; // below: split out of their runs
                GameObject replaced = Replace(t, _current);
                if (replaced != null) result.Add(replaced);
            }
            result.AddRange(SwapRunPieces(targets.Where(IsRunPiece), _current, false));
            Undo.CollapseUndoOperations(group);
            Selection.objects = result.ToArray();
        }

        /// <summary>
        /// Swaps a piece for another prefab: a run keeps its layout and gets the new prefab in its first
        /// ArrayModifier; a single prefab instance is replaced by one of the new prefab at the same place.
        /// </summary>
        private GameObject Replace(Transform p_target, GameObject p_prefab)
        {
            ArrayModifier[] mods = p_target.GetComponents<ArrayModifier>();
            if (mods.Length > 0)
            {
                var so = new SerializedObject(mods[0]);
                so.FindProperty("_prefab").objectReferenceValue = p_prefab;
                so.ApplyModifiedProperties();
                mods[0].Rebuild();
                return p_target.gameObject;
            }

            var instance = (GameObject)PrefabUtility.InstantiatePrefab(p_prefab, p_target.parent);
            Undo.RegisterCreatedObjectUndo(instance, "Swap Piece");
            instance.transform.SetPositionAndRotation(p_target.position, p_target.rotation);
            instance.transform.SetSiblingIndex(p_target.GetSiblingIndex());
            if (instance.layer == 0 && p_target.gameObject.layer != 0) SetLayer(instance, p_target.gameObject.layer);
            Undo.DestroyObjectImmediate(p_target.gameObject);
            return instance;
        }

        private static GameObject SourcePrefab(Transform p_target)
        {
            ArrayModifier[] mods = p_target.GetComponents<ArrayModifier>();
            if (mods.Length > 0) return mods[0].Prefab;
            GameObject root = PrefabUtility.GetOutermostPrefabInstanceRoot(p_target.gameObject);
            return root != null ? PrefabUtility.GetCorrespondingObjectFromSource(root) : null;
        }

        // ------------------------------------------------------------------
        // Tools overlay: selection editor
        // ------------------------------------------------------------------

        private void DrawSelectionGUI()
        {
            List<Transform> targets = SelectedTargets();
            _showSelection = EditorGUILayout.BeginFoldoutHeaderGroup(_showSelection, targets.Count == 0 ? "Selection (none)" : $"Selection ({targets.Count})");
            if (_showSelection)
            {
                if (targets.Count == 0)
                    EditorGUILayout.LabelField("Click a piece or run in the Scene view (double-click: one piece of a run). Drag to move, Shift/Ctrl+click to add. Then click a palette piece to swap it.", EditorStyles.wordWrappedMiniLabel);
                else if (targets.Count == 1 && !IsRunPiece(targets[0]))
                {
                    DrawSingleSelection(targets[0]);
                    DrawCeilingHeightField();
                }
                else if (targets.Count == 1) EditorGUILayout.LabelField($"{targets[0].name} in run '{targets[0].GetComponent<ArrayModifierElement>().Owner.name}'", EditorStyles.miniLabel);

                DrawPieceToolsGUI(targets);
                DrawPhysicsGUI(targets);

                using (new EditorGUI.DisabledScope(targets.Count == 0))
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        if (GUILayout.Button(new GUIContent("Snap", "Snap position to the grid and yaw to 90°"), EditorStyles.miniButtonLeft)) SnapSelection();
                        if (GUILayout.Button(new GUIContent("Pick", "Use this piece in the palette (I)"), EditorStyles.miniButtonMid))
                        {
                            GameObject source = SourcePrefab(targets[0]);
                            if (source != null) SelectPiece(source);
                        }
                        if (GUILayout.Button(new GUIContent("Delete", "Del"), EditorStyles.miniButtonRight))
                        {
                            Undo.IncrementCurrentGroup();
                            foreach (Transform t in targets) Erase(t);
                        }
                    }
                    EditorGUILayout.LabelField("Click a palette piece to swap the selection to it.", EditorStyles.centeredGreyMiniLabel);
                }
            }
            EditorGUILayout.EndFoldoutHeaderGroup();
        }

        private void DrawSingleSelection(Transform p_target)
        {
            EditorGUILayout.LabelField(p_target.name, EditorStyles.boldLabel);

            ArrayModifier[] mods = p_target.GetComponents<ArrayModifier>();
            GameObject source = SourcePrefab(p_target);
            EditorGUI.BeginChangeCheck();
            var swapped = (GameObject)EditorGUILayout.ObjectField(mods.Length > 0 ? "Run Prefab" : "Prefab", source, typeof(GameObject), false);
            if (EditorGUI.EndChangeCheck() && swapped != null && swapped != source && PrefabUtility.IsPartOfPrefabAsset(swapped))
            {
                Undo.IncrementCurrentGroup();
                GameObject result = Replace(p_target, swapped);
                if (result != null) Selection.activeGameObject = result;
                GUIUtility.ExitGUI();
            }

            if (mods.Length > 0 && TryGetSteps(mods, out Vector3[] steps))
            {
                for (int i = 0; i < mods.Length; i++)
                {
                    float length = p_target.TransformVector(steps[i]).magnitude;
                    EditorGUI.BeginChangeCheck();
                    int count = EditorGUILayout.IntField(new GUIContent(mods.Length > 1 ? $"Count {(char)('A' + i)}" : "Count", $"{length:0.##} m per piece"), mods[i].Count);
                    if (EditorGUI.EndChangeCheck()) SetCount(mods, i, Mathf.Clamp(count, 1, 1000));
                }
            }

            EditorGUI.BeginChangeCheck();
            Vector3 position = EditorGUILayout.Vector3Field("Position", p_target.position);
            float yaw = EditorGUILayout.FloatField("Yaw", Mathf.Round(p_target.eulerAngles.y * 100f) / 100f);
            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(p_target, "Edit Piece");
                p_target.SetPositionAndRotation(position, Quaternion.Euler(p_target.eulerAngles.x, yaw, p_target.eulerAngles.z));
            }
        }
    }
}
