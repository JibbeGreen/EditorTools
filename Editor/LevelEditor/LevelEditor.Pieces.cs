using System.Collections.Generic;
using System.Linq;
using Greeny.Utilities.Modifiers;
using UnityEditor;
using UnityEngine;

namespace Greeny.Editor.LevelEditing
{
    /// <summary>
    /// Piece-level editing inside runs:
    /// <list type="bullet">
    /// <item><b>Pick Pieces</b> (P): Select mode picks the single piece under the cursor inside a run instead of the
    /// whole run.</item>
    /// <item><b>Swap</b> (T) on a picked piece swaps just that piece: the run is split around it (like Insert).
    /// <b>Detach</b> does the same with the run's own prefab, leaving a free-standing copy to edit.</item>
    /// </list>
    /// </summary>
    internal sealed partial class LevelEditor
    {
        private bool _pickPieces;
        private Ray _mouseRay;
        private double _mouseRayTime = -1;

        internal bool PickPieces
        {
            get => _pickPieces;
            set
            {
                _pickPieces = value;
                LevelPrefs.SetBool(Pref + "pickPieces", value);
                RepaintAll();
            }
        }

        internal void TogglePickPieces() => PickPieces = !PickPieces;

        /// <summary>What Select mode acts on under the cursor: the run, or (Pick Pieces) the piece inside it.</summary>
        private Transform ResolveSelectTarget(GameObject p_picked)
        {
            if (_pickPieces && p_picked != null)
            {
                ArrayModifierElement element = p_picked.GetComponentInParent<ArrayModifierElement>();
                if (element != null && element.Owner != null) return element.transform;
            }
            return ResolveTarget(p_picked);
        }

        internal static bool IsRunPiece(Transform p_t) =>
            p_t != null && p_t.TryGetComponent(out ArrayModifierElement element) && element.Owner != null;

        // ------------------------------------------------------------------
        // Swap / detach a piece inside a run
        // ------------------------------------------------------------------

        /// <summary>
        /// Replaces one piece of a wall run by <paramref name="p_prefab"/> (the run's own prefab = detach): splits the
        /// run around it. Returns the new free-standing piece, or null when the run can't be split (2D fills).
        /// </summary>
        internal GameObject SwapRunPiece(Transform p_piece, GameObject p_prefab)
        {
            var element = p_piece.GetComponent<ArrayModifierElement>();
            Transform run = element.Owner.transform;
            ArrayModifier[] mods = run.GetComponents<ArrayModifier>();
            if (mods.Length != 1 || !TryGetSteps(mods, out Vector3[] steps) || steps[0].x <= 0.001f ||
                Mathf.Abs(steps[0].y) > 0.001f || Mathf.Abs(steps[0].z) > 0.001f)
            {
                Debug.LogWarning($"[Level Editor] Can't split '{run.name}': only single-row runs along their x (walls) can have pieces swapped.");
                return null;
            }

            PieceInfo source = PieceInfo.Get(mods[0].Prefab);
            Vector3 start = run.TransformPoint(new Vector3(source.Bounds.min.x, 0f, 0f));
            Vector3 stepWorld = run.TransformVector(steps[0]);
            float stepLength = stepWorld.magnitude;
            Vector3 dir = stepWorld / stepLength;
            float total = stepLength * mods[0].Count;

            // Same width rule as Insert: the piece's length, snapped to the grid when a frame overhangs it a little.
            float width = p_prefab == mods[0].Prefab ? stepLength : PieceInfo.Get(p_prefab).Bounds.size.x;
            float g = Mathf.Max(0.01f, _gridSize);
            float gridWidth = Mathf.Max(g, Mathf.Round(width / g) * g);
            if (Mathf.Abs(gridWidth - width) < 0.25f * g) width = gridWidth;
            if (width > total + 0.01f)
            {
                Debug.LogWarning($"[Level Editor] {p_prefab.name} ({width:0.##} m) is longer than the run ({total:0.##} m).");
                return null;
            }

            // Centre the new piece on the old one.
            float s = Mathf.Clamp(element.Index * stepLength + (stepLength - width) * 0.5f, 0f, total - width);
            CommitInsert(new InsertPlan
            {
                Run = run, Modifier = mods[0], Piece = p_prefab, Start = start, Dir = dir,
                StepLocal = steps[0].x, SourceMinX = source.Bounds.min.x, Total = total, S = s, W = width,
            });
            return Selection.activeGameObject;
        }

        /// <summary>
        /// Swaps several picked pieces. Per run, highest index first: splitting keeps the lower part of the run (and
        /// its indices) in place, so the remaining picks stay valid.
        /// </summary>
        private List<GameObject> SwapRunPieces(IEnumerable<Transform> p_pieces, GameObject p_prefab, bool p_detach)
        {
            var result = new List<GameObject>();
            var ordered = p_pieces.Where(IsRunPiece)
                .Select(t => t.GetComponent<ArrayModifierElement>())
                .GroupBy(e => e.Owner).SelectMany(run => run.OrderByDescending(e => e.Index)).ToList();
            foreach (ArrayModifierElement element in ordered)
            {
                if (element == null || element.Owner == null) continue;
                GameObject prefab = p_detach ? element.Owner.Prefab : p_prefab;
                GameObject swapped = SwapRunPiece(element.transform, prefab);
                if (swapped != null) result.Add(swapped);
            }
            return result;
        }

        internal void DetachSelection()
        {
            List<Transform> pieces = SelectedTargets().Where(IsRunPiece).ToList();
            if (pieces.Count == 0) return;
            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            List<GameObject> detached = SwapRunPieces(pieces, null, true);
            Undo.CollapseUndoOperations(group);
            Selection.objects = detached.Cast<Object>().ToArray();
        }

        // ------------------------------------------------------------------
        // GUI
        // ------------------------------------------------------------------

        private void DrawPieceToolsGUI(List<Transform> p_targets)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                bool pick = GUILayout.Toggle(_pickPieces, new GUIContent("Pick Pieces (P)", "Select single pieces inside runs, to swap (T) or detach"), EditorStyles.miniButtonLeft);
                if (pick != _pickPieces) PickPieces = pick;
                using (new EditorGUI.DisabledScope(!p_targets.Any(IsRunPiece)))
                    if (GUILayout.Button(new GUIContent("Detach", "Split the picked pieces out of their runs as free-standing pieces"), EditorStyles.miniButtonRight))
                        DetachSelection();
            }

            LevelEditorExtensions.DrawSelectionGUI(LevelEditorContext.Instance, p_targets);
        }
    }
}
