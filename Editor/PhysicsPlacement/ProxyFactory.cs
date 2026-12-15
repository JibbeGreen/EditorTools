using System.Collections.Generic;
using System.Linq;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Greeny.Editor.PhysicsPlacement
{
    /// <summary>One simulated stand-in for a scene object (or, for obstacles, a group of static colliders).</summary>
    public sealed class ProxyBody
    {
        public Transform Source;
        public Rigidbody Body;
        public BodyRole Role;
        public Vector3 StartPosition;
        public Quaternion StartRotation;
    }

    /// <summary>
    /// Builds the simulation in a preview scene: copies of the nearby colliders. Scene objects and prefabs are never
    /// touched, so objects without colliders get temporary convex hulls on the copies only.
    /// </summary>
    public static class ProxyFactory
    {
        private sealed class Unit
        {
            public readonly List<Collider> Colliders = new();
            public readonly List<MeshFilter> Meshes = new();
            public Bounds Bounds;
            public bool HasBounds;

            public void Encapsulate(Bounds p_b)
            {
                if (!HasBounds) { Bounds = p_b; HasBounds = true; }
                else Bounds.Encapsulate(p_b);
            }
        }

        /// <summary>Creates a scene with its own physics world (so queries never hit the proxies and vice versa).</summary>
        public static Scene CreateScene()
        {
            Scene scene = EditorSceneManager.NewPreviewScene();
            if (scene.GetPhysicsScene() != Physics.defaultPhysicsScene) return scene;
            // This editor version gives preview scenes the default physics world: use a dedicated one instead.
            EditorSceneManager.ClosePreviewScene(scene);
            return SceneManager.CreateScene("PhysicsPlacement", new CreateSceneParameters(LocalPhysicsMode.Physics3D));
        }

        public static void DestroyScene(Scene p_scene)
        {
            if (!p_scene.IsValid()) return;
            if (EditorSceneManager.IsPreviewScene(p_scene)) EditorSceneManager.ClosePreviewScene(p_scene);
            else SceneManager.UnloadSceneAsync(p_scene);
        }

        public static List<ProxyBody> Build(Scene p_scene, IReadOnlyList<Transform> p_targets, PushRules p_rules,
            PhysicsPlacementSettings p_settings, PhysicsMaterial p_slide)
        {
            var units = new Dictionary<Transform, Unit>();
            Unit Get(Transform t) => units.TryGetValue(t, out Unit u) ? u : units[t] = new Unit();

            Bounds region = default;
            bool hasRegion = false;
            foreach (Transform target in p_targets)
            {
                Unit unit = Get(target);
                foreach (Collider c in target.GetComponentsInChildren<Collider>())
                    if (!c.isTrigger) { unit.Colliders.Add(c); unit.Encapsulate(c.bounds); }
                foreach (MeshFilter mf in target.GetComponentsInChildren<MeshFilter>())
                {
                    Renderer r = mf.GetComponent<Renderer>();
                    if (r == null || mf.sharedMesh == null) continue;
                    unit.Meshes.Add(mf);
                    unit.Encapsulate(r.bounds);
                }
                if (!hasRegion && unit.HasBounds) { region = unit.Bounds; hasRegion = true; }
                else if (unit.HasBounds) region.Encapsulate(unit.Bounds);
            }
            if (!hasRegion) region = new Bounds(p_targets[0].position, Vector3.one * 0.1f);
            region.Expand(p_settings.radius * 2f);

            foreach (Collider c in Physics.OverlapBox(region.center, region.extents, Quaternion.identity, ~0, QueryTriggerInteraction.Ignore))
            {
                if (c == null || !IsRealScene(c.gameObject.scene) || !c.gameObject.activeInHierarchy) continue;
                Transform root = p_rules.UnitOf(c);
                Unit unit = Get(root);
                if (!unit.Colliders.Contains(c)) { unit.Colliders.Add(c); unit.Encapsulate(c.bounds); }
            }

            // Props with no collider at all (pure renderers) can still be pushed, through hulls built from their meshes.
            foreach (MeshRenderer r in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude))
            {
                if (!IsRealScene(r.gameObject.scene) || !r.bounds.Intersects(region)) continue;
                Transform root = p_rules.UnitOf(r);
                Unit unit = Get(root);
                unit.Encapsulate(r.bounds);
                var mf = r.GetComponent<MeshFilter>();
                if (mf != null && mf.sharedMesh != null && !unit.Meshes.Contains(mf)) unit.Meshes.Add(mf);
            }

            var bodies = new List<ProxyBody>();
            var staticRoot = new GameObject("Obstacles") { hideFlags = HideFlags.HideAndDontSave };
            SceneManager.MoveGameObjectToScene(staticRoot, p_scene);

            foreach ((Transform root, Unit unit) in units)
            {
                if (root == null || !unit.HasBounds) continue;
                BodyRole role = p_rules.Classify(root, unit.Colliders, unit.Bounds);
                if (role == BodyRole.Obstacle)
                {
                    foreach (Collider c in unit.Colliders) AddCollider(staticRoot.transform, c, false, null);
                    continue;
                }

                var go = new GameObject(root.name) { hideFlags = HideFlags.HideAndDontSave };
                SceneManager.MoveGameObjectToScene(go, p_scene);
                go.transform.SetPositionAndRotation(root.position, root.rotation);

                int parts = 0;
                foreach (Collider c in unit.Colliders) if (AddCollider(go.transform, c, true, role == BodyRole.Target ? p_slide : null)) parts++;
                if (parts == 0)
                    foreach (MeshFilter mf in unit.Meshes) if (AddHull(go.transform, mf, role == BodyRole.Target ? p_slide : null)) parts++;
                if (parts == 0)
                {
                    Object.DestroyImmediate(go);
                    continue;
                }

                var rb = go.AddComponent<Rigidbody>();
                Vector3 size = unit.Bounds.size;
                rb.mass = role == BodyRole.Target ? 50f : Mathf.Clamp(size.x * size.y * size.z * 40f, 1f, 40f);
                rb.linearDamping = 0.1f;
                rb.angularDamping = 1.5f;
                rb.interpolation = RigidbodyInterpolation.None;
                rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
                rb.maxDepenetrationVelocity = 3f;
                rb.sleepThreshold = 0.05f;
                bodies.Add(new ProxyBody
                {
                    Source = root, Body = rb, Role = role,
                    StartPosition = root.position, StartRotation = root.rotation,
                });
            }
            return bodies.OrderBy(b => b.Role).ToList();
        }

        private static bool IsRealScene(Scene p_scene) => p_scene.IsValid() && p_scene.isLoaded && !EditorSceneManager.IsPreviewScene(p_scene);

        private static Transform Child(Transform p_parent, Transform p_source)
        {
            var go = new GameObject(p_source.name) { hideFlags = HideFlags.HideAndDontSave };
            go.transform.SetParent(p_parent, false);
            go.transform.SetPositionAndRotation(p_source.position, p_source.rotation);
            go.transform.localScale = p_source.lossyScale;
            return go.transform;
        }

        private static bool AddCollider(Transform p_parent, Collider p_source, bool p_dynamic, PhysicsMaterial p_material)
        {
            Collider copy;
            switch (p_source)
            {
                case BoxCollider box:
                {
                    var c = Child(p_parent, p_source.transform).gameObject.AddComponent<BoxCollider>();
                    c.center = box.center;
                    c.size = box.size;
                    copy = c;
                    break;
                }
                case SphereCollider sphere:
                {
                    var c = Child(p_parent, p_source.transform).gameObject.AddComponent<SphereCollider>();
                    c.center = sphere.center;
                    c.radius = sphere.radius;
                    copy = c;
                    break;
                }
                case CapsuleCollider capsule:
                {
                    var c = Child(p_parent, p_source.transform).gameObject.AddComponent<CapsuleCollider>();
                    c.center = capsule.center;
                    c.radius = capsule.radius;
                    c.height = capsule.height;
                    c.direction = capsule.direction;
                    copy = c;
                    break;
                }
                case MeshCollider mesh when mesh.sharedMesh != null:
                {
                    var c = Child(p_parent, p_source.transform).gameObject.AddComponent<MeshCollider>();
                    c.sharedMesh = mesh.sharedMesh;
                    c.convex = p_dynamic || mesh.convex;
                    copy = c;
                    break;
                }
                default:
                    return false;
            }
            if (p_material != null) copy.sharedMaterial = p_material;
            else if (p_source.sharedMaterial != null) copy.sharedMaterial = p_source.sharedMaterial;
            return true;
        }

        private static bool AddHull(Transform p_parent, MeshFilter p_source, PhysicsMaterial p_material)
        {
            var c = Child(p_parent, p_source.transform).gameObject.AddComponent<MeshCollider>();
            c.sharedMesh = p_source.sharedMesh;
            c.convex = true;
            if (p_material != null) c.sharedMaterial = p_material;
            return true;
        }
    }
}
