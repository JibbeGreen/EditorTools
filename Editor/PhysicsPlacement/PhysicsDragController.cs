using System.Collections.Generic;
using UnityEngine;

namespace Greeny.Editor.PhysicsPlacement
{
    /// <summary>
    /// Grabbit-style drag: the targets are pulled towards a goal but collide with the level and shove pushable props.
    /// Feed it the total drag offset with <see cref="SetDelta"/>; <see cref="Commit"/> lets props settle and keeps the result.
    /// </summary>
    public sealed class PhysicsDragController
    {
        private const int SubstepsPerUpdate = 4;
        private readonly PhysicsSession _session = new();
        private bool _ownUndo = true;

        public bool Active => _session.Active;
        public PhysicsSession Session => _session;
        public Vector3 Delta => _session.Goal;

        /// <summary>Starts a drag of the targets. <paramref name="p_ownUndoGroup"/> false merges the result into the caller's undo group.</summary>
        public bool Begin(IReadOnlyList<Transform> p_targets, bool p_ownUndoGroup = true)
        {
            _ownUndo = p_ownUndoGroup;
            return _session.Begin(p_targets, SimulationMode.Drag, false);
        }

        /// <summary>Sets the goal (offset of the targets from where the drag began) and advances the simulation.</summary>
        public void SetDelta(Vector3 p_delta, int p_substeps = SubstepsPerUpdate)
        {
            if (!_session.Active) return;
            _session.Goal = p_delta;
            _session.Step(p_substeps);
        }

        /// <summary>Holds the goal while shoved props come to rest (up to a second), then keeps the poses.</summary>
        public void Commit()
        {
            if (!_session.Active) return;
            _session.RunToSettle(1f);
            _session.End(true, "Physics Move", _ownUndo);
        }

        public void Cancel() => _session.End(false);
    }
}
