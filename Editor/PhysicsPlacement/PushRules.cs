using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Greeny.Editor.PhysicsPlacement
{
    public enum BodyRole { Ignore, Target, Obstacle, Pushable }

    /// <summary>
    /// Decides what every object near the moved ones is: the target itself, a solid obstacle (level layout, runs,
    /// pawns) or a prop that can be pushed. Pushable objects are props, not layout.
    /// </summary>
    public sealed class PushRules
    {
        private const string ArrayGenerated = "__ArrayGenerated_";

        private readonly PhysicsPlacementSettings _settings;
        private readonly List<Transform> _targets;
        private readonly List<Type> _obstacleTypes = new();
        private readonly int _staticMask;

        public PushRules(PhysicsPlacementSettings p_settings, IEnumerable<Transform> p_targets)
        {
            _settings = p_settings;
            _targets = p_targets.Where(t => t != null).ToList();
            _staticMask = LayerMask.GetMask(p_settings.staticLayers.Where(n => !string.IsNullOrEmpty(n)).ToArray());
            foreach (string name in p_settings.obstacleComponents)
            {
                if (string.IsNullOrEmpty(name)) continue;
                // Matched by name so this assembly needs no reference to project or package types.
                Type type = TypeCache.GetTypesDerivedFrom<Component>().FirstOrDefault(t => t.FullName == name)
                            ?? TypeCache.GetTypesDerivedFrom<Component>().FirstOrDefault(t => t.Name == name);
                if (type != null) _obstacleTypes.Add(type);
            }
        }

        /// <summary>The selected target this transform belongs to (itself or an ancestor), else null.</summary>
        public Transform TargetOf(Transform p_t)
        {
            for (Transform t = p_t; t != null; t = t.parent)
                if (_targets.Contains(t)) return t;
            return null;
        }

        /// <summary>The object that moves as one body: the target, else the outermost prefab root, else the collider's own object.</summary>
        public Transform UnitOf(Component p_component)
        {
            Transform target = TargetOf(p_component.transform);
            if (target != null) return target;
            GameObject root = PrefabUtility.GetOutermostPrefabInstanceRoot(p_component.gameObject);
            if (root != null) return root.transform;
            Rigidbody rb = (p_component as Collider)?.attachedRigidbody;
            return rb != null ? rb.transform : p_component.transform;
        }

        public bool IsLayout(Transform p_unit, IEnumerable<Collider> p_colliders)
        {
            if ((_staticMask & (1 << p_unit.gameObject.layer)) != 0) return true;
            foreach (Collider c in p_colliders)
                if (c != null && (_staticMask & (1 << c.gameObject.layer)) != 0) return true;
            for (Transform t = p_unit; t != null; t = t.parent)
            {
                if (t.name.StartsWith(ArrayGenerated, StringComparison.Ordinal)) return true;
                foreach (Type type in _obstacleTypes)
                    if (t.GetComponent(type) != null) return true;
            }
            return false;
        }

        public BodyRole Classify(Transform p_unit, IEnumerable<Collider> p_colliders, Bounds p_bounds)
        {
            if (_targets.Contains(p_unit)) return BodyRole.Target;
            if (IsLayout(p_unit, p_colliders)) return BodyRole.Obstacle;
            Vector3 size = p_bounds.size;
            bool small = Mathf.Max(size.x, Mathf.Max(size.y, size.z)) <= _settings.maxPushSize;
            return _settings.push && small ? BodyRole.Pushable : BodyRole.Obstacle;
        }
    }
}
