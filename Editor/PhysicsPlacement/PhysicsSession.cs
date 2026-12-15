using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Greeny.Editor.PhysicsPlacement
{
    public enum SimulationMode { Drag, Drop }

    /// <summary>
    /// A manually stepped physics simulation of the objects being placed, in a preview scene. Poses are copied back to
    /// the real transforms every step so the Scene view updates live; <see cref="End"/> either keeps them as one undo
    /// step or restores the start poses. Never touches Physics.simulationMode or any time setting.
    /// </summary>
    public sealed class PhysicsSession : IDisposable
    {
        public const float Dt = 1f / 60f;
        private const float MaxSpeed = 30f;
        private const float MovedMetres = 0.02f, MovedDegrees = 2f;

        private Scene _scene;
        private PhysicsScene _physics;
        private PhysicsMaterial _slide;
        private List<ProxyBody> _bodies = new();
        private SimulationMode _mode;
        private float _quiet;
        private bool _upright;
        private PhysicsPlacementSettings _settings;

        public bool Active { get; private set; }
        public float Elapsed { get; private set; }
        /// <summary>True once everything has stayed below the settle threshold for a quarter of a second.</summary>
        public bool Settled => _quiet >= 0.25f;
        public int BodyCount => _bodies.Count;
        public IReadOnlyList<ProxyBody> Bodies => _bodies;
        /// <summary>Drag: offset from the start poses the targets are pulled to.</summary>
        public Vector3 Goal { get; set; }

        public bool Begin(IReadOnlyList<Transform> p_targets, SimulationMode p_mode, bool p_keepUpright)
        {
            End(false);
            var targets = p_targets.Where(t => t != null).Distinct().ToList();
            if (targets.Count == 0) return false;

            _settings = PhysicsPlacementSettings.instance;
            _mode = p_mode;
            _upright = p_keepUpright;
            _slide = new PhysicsMaterial("PlacementSlide")
            {
                dynamicFriction = 0f, staticFriction = 0f, frictionCombine = PhysicsMaterialCombine.Minimum,
                hideFlags = HideFlags.HideAndDontSave,
            };
            _scene = ProxyFactory.CreateScene();
            _physics = _scene.GetPhysicsScene();
            _bodies = ProxyFactory.Build(_scene, targets, new PushRules(_settings, targets), _settings, _slide);
            if (!_bodies.Any(b => b.Role == BodyRole.Target))
            {
                Dispose();
                return false;
            }

            foreach (ProxyBody b in _bodies)
            {
                bool target = b.Role == BodyRole.Target;
                if (_mode == SimulationMode.Drag)
                {
                    b.Body.useGravity = !target;
                    b.Body.freezeRotation = target;
                    if (!target) b.Body.Sleep(); // untouched props stay exactly where they are until shoved
                }
                else
                {
                    b.Body.useGravity = true;
                    b.Body.constraints = _upright ? RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ : RigidbodyConstraints.None;
                }
            }
            Goal = Vector3.zero;
            Elapsed = 0f;
            _quiet = 0f;
            Active = true;
            return true;
        }

        /// <summary>Advances the simulation by <paramref name="p_substeps"/> fixed steps and syncs the scene.</summary>
        public void Step(int p_substeps = 1)
        {
            if (!Active) return;
            for (int i = 0; i < p_substeps; i++)
            {
                foreach (ProxyBody b in _bodies)
                {
                    if (b.Role == BodyRole.Target && _mode == SimulationMode.Drag)
                    {
                        Vector3 desired = b.StartPosition + Goal;
                        b.Body.linearVelocity = Vector3.ClampMagnitude((desired - b.Body.position) / Dt, MaxSpeed);
                        b.Body.angularVelocity = Vector3.zero;
                    }
                    else if (b.Body.useGravity && !Mathf.Approximately(_settings.gravity, 1f))
                        b.Body.AddForce(Physics.gravity * (_settings.gravity - 1f), ForceMode.Acceleration);
                }
                _physics.Simulate(Dt);
                Elapsed += Dt;
                _quiet = IsQuiet() ? _quiet + Dt : 0f;
            }
            Sync();
        }

        private bool IsQuiet()
        {
            float limit = _settings.settleThreshold;
            foreach (ProxyBody b in _bodies)
            {
                if (b.Role == BodyRole.Target && _mode == SimulationMode.Drag) continue;
                if (b.Body.IsSleeping()) continue;
                if (b.Body.linearVelocity.magnitude > limit || b.Body.angularVelocity.magnitude > limit * 2f) return false;
            }
            return true;
        }

        private void Sync()
        {
            foreach (ProxyBody b in _bodies)
                if (b.Source != null) b.Source.SetPositionAndRotation(b.Body.position, b.Body.rotation);
        }

        /// <summary>Steps until settled or <paramref name="p_maxSeconds"/> passed. Returns true when settled.</summary>
        public bool RunToSettle(float p_maxSeconds)
        {
            int steps = Mathf.CeilToInt(p_maxSeconds / Dt);
            for (int i = 0; i < steps && !Settled; i++) Step();
            return Settled;
        }

        /// <summary>
        /// Ends the session. Commit keeps the simulated poses (targets always, props only if shoved) as one undo step,
        /// otherwise everything returns to where it started.
        /// </summary>
        public void End(bool p_commit, string p_undoName = "Physics Placement", bool p_ownUndoGroup = true)
        {
            if (!Active) return;
            Active = false;
            var final = _bodies.Select(b => (b, pos: b.Body.position, rot: b.Body.rotation)).ToList();
            foreach (ProxyBody b in _bodies)
                if (b.Source != null) b.Source.SetPositionAndRotation(b.StartPosition, b.StartRotation);

            if (p_commit)
            {
                var moved = final.Where(f => f.b.Source != null && (f.b.Role == BodyRole.Target
                    || Vector3.Distance(f.pos, f.b.StartPosition) > MovedMetres
                    || Quaternion.Angle(f.rot, f.b.StartRotation) > MovedDegrees)).ToList();
                int group = -1;
                if (p_ownUndoGroup)
                {
                    Undo.IncrementCurrentGroup();
                    Undo.SetCurrentGroupName(p_undoName);
                    group = Undo.GetCurrentGroup();
                }
                Undo.RecordObjects(moved.Select(m => (UnityEngine.Object)m.b.Source).ToArray(), p_undoName);
                foreach (var m in moved) m.b.Source.SetPositionAndRotation(m.pos, m.rot);
                if (group >= 0) Undo.CollapseUndoOperations(group);
            }
            Dispose();
        }

        public void Dispose()
        {
            Active = false;
            _bodies = new List<ProxyBody>();
            if (_scene.IsValid()) ProxyFactory.DestroyScene(_scene);
            _scene = default;
            if (_slide != null) UnityEngine.Object.DestroyImmediate(_slide);
            _slide = null;
        }
    }
}
