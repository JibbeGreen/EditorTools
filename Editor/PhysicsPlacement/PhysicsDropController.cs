using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Greeny.Editor.PhysicsPlacement
{
    /// <summary>
    /// Drop: the targets and nearby props fall under gravity and settle on whatever is below. Runs live in the editor
    /// (Esc reverts) or synchronously for scripts.
    /// </summary>
    public static class PhysicsDropController
    {
        private const float TimeLimit = 5f;
        private const int SubstepsPerUpdate = 4;
        private static PhysicsSession s_session;

        public static bool IsRunning => s_session is { Active: true };

        /// <summary>Starts a live drop: the simulation advances every editor update until settled, then commits.</summary>
        public static bool Start(IReadOnlyList<Transform> p_targets, bool p_keepUpright)
        {
            Cancel();
            var session = new PhysicsSession();
            if (!session.Begin(p_targets, SimulationMode.Drop, p_keepUpright)) return false;
            s_session = session;
            EditorApplication.update += Update;
            return true;
        }

        /// <summary>Drops and commits in one call (up to 5 simulated seconds). Returns true when everything came to rest.</summary>
        public static bool DropImmediate(IReadOnlyList<Transform> p_targets, bool p_keepUpright)
        {
            Cancel();
            using var session = new PhysicsSession();
            if (!session.Begin(p_targets, SimulationMode.Drop, p_keepUpright)) return false;
            bool settled = session.RunToSettle(TimeLimit);
            session.End(true, "Physics Drop");
            return settled;
        }

        /// <summary>Stops a live drop and puts everything back where it started.</summary>
        public static void Cancel()
        {
            EditorApplication.update -= Update;
            s_session?.End(false);
            s_session = null;
            SceneView.RepaintAll();
        }

        private static void Update()
        {
            if (!IsRunning)
            {
                Cancel();
                return;
            }
            s_session.Step(SubstepsPerUpdate);
            SceneView.RepaintAll();
            if (!s_session.Settled && s_session.Elapsed < TimeLimit) return;
            EditorApplication.update -= Update;
            s_session.End(true, "Physics Drop");
            s_session = null;
        }
    }
}
