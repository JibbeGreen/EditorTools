using System.Collections.Generic;
using System.Linq;
using Greeny.Editor.PhysicsPlacement;
using UnityEditor;
using UnityEngine;

namespace Greeny.Editor.LevelEditing
{
    /// <summary>
    /// Select mode physics placement: while the Physics toggle is on, moving the selection (gizmo or drag) goes through
    /// <see cref="PhysicsDragController"/> so pieces collide with the level and shove props. Grid snapping is ignored
    /// because physics decides the final position. Drop (G) lets the selection fall and settle.
    /// </summary>
    internal sealed partial class LevelEditor
    {
        private readonly PhysicsDragController _physicsDrag = new();
        private bool _physics = LevelPrefs.GetBool(Pref + "physics", false);
        private bool _physicsTried;
        private Vector3 _cursorRaw, _moveStartRaw;

        internal bool UsePhysics
        {
            get => _physics;
            set
            {
                if (_physics == value) return;
                _physics = value;
                LevelPrefs.SetBool(Pref + "physics", value);
                RepaintAll();
            }
        }

        private bool PhysicsMoving => _physicsDrag.Active;

        /// <summary>Starts the physics drag on first use; false when nothing could be simulated (the plain move takes over).</summary>
        private bool EnsurePhysicsMove()
        {
            if (_physicsDrag.Active) return true;
            if (_physicsTried) return false;
            _physicsTried = true;
            return _physicsDrag.Begin(_moveTargets.Where(t => t != null).ToList(), false);
        }

        /// <summary>Mouse drag-move: the cursor offset (unsnapped, XZ only) is the goal.</summary>
        private bool UpdatePhysicsMove()
        {
            Vector3 delta = _cursorRaw - _moveStartRaw;
            delta.y = 0f;
            if (delta.sqrMagnitude < 1e-6f && !_moveRecorded) return true;

            if (!_moveRecorded)
            {
                Undo.IncrementCurrentGroup();
                Undo.SetCurrentGroupName("Move Pieces");
                _moveGroup = Undo.GetCurrentGroup();
                DetachMovingRunPieces();
                Undo.RecordObjects(_moveTargets.Where(t => t != null).ToArray(), "Move Pieces");
                _moveRecorded = true;
            }
            if (!EnsurePhysicsMove()) return false;
            _physicsDrag.SetDelta(delta);
            return true;
        }

        /// <summary>Move gizmo: the raw drag offset is the goal.</summary>
        private bool ApplyPhysicsGizmoMove(Vector3 p_raw)
        {
            if (!EnsurePhysicsMove()) return false;
            _physicsDrag.SetDelta(p_raw);
            return true;
        }

        private void EndPhysicsMove()
        {
            if (_physicsDrag.Active) _physicsDrag.Commit(); // joins the move's undo group
            _physicsTried = false;
        }

        private void CancelPhysicsMove()
        {
            if (_physicsDrag.Active) _physicsDrag.Cancel();
            _physicsTried = false;
        }

        /// <summary>What Drop acts on: the selection, with run pieces split out of their runs first.</summary>
        internal List<Transform> DropTargets()
        {
            List<Transform> targets = SelectedTargets();
            if (!targets.Any(IsRunPiece)) return targets;
            _moveTargets.Clear();
            _moveOrigins.Clear();
            foreach (Transform t in targets)
            {
                _moveTargets.Add(t);
                _moveOrigins.Add(t.position);
            }
            DetachMovingRunPieces();
            targets = _moveTargets.Where(t => t != null).ToList();
            _moveTargets.Clear();
            _moveOrigins.Clear();
            return targets;
        }

        private void DrawPhysicsGUI(List<Transform> p_targets)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                bool on = GUILayout.Toggle(_physics, new GUIContent("Physics", "Move with collisions: pieces can't pass through walls and shove props"), EditorStyles.miniButtonLeft);
                if (on != _physics) UsePhysics = on;
                using (new EditorGUI.DisabledScope(p_targets.Count == 0))
                    if (GUILayout.Button(new GUIContent("Drop (G)", "Let the selection fall and settle on what is below. Esc reverts."), EditorStyles.miniButtonRight))
                        PhysicsPlacementHooks.DropSelection(PhysicsPlacementSettings.instance.keepUpright);
            }
        }
    }
}
