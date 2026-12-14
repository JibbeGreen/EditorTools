using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Greeny.Editor.LevelEditing
{
    /// <summary>
    /// Cached geometry of a palette prefab: its bounds in the prefab root's local space (the same way ArrayModifier
    /// measures it, from mesh bounds + transform matrices) and the meshes used to draw the ghost preview.
    /// Skinned meshes (characters) are baked in their prefab pose from a preview-scene instance: their bind-pose mesh
    /// alone ignores the bones (e.g. a rig scaled ×60) and would come out the wrong size and shape.
    /// </summary>
    internal sealed class PieceInfo
    {
        private static readonly Dictionary<GameObject, PieceInfo> s_cache = new();

        public readonly GameObject Prefab;
        public readonly Bounds Bounds;
        public readonly List<(Mesh Mesh, Matrix4x4 Local)> Meshes = new();

        /// <summary>Mesh + matrix (prefab root space) per renderer of the prefab, active or not; for thumbnails.</summary>
        private readonly Dictionary<Renderer, (Mesh Mesh, Matrix4x4 Local)> _parts = new();
        private readonly List<Mesh> _baked = new();

        /// <summary>Length of one piece along local x, snapped to a quarter metre when it is that close.</summary>
        public float StepX => SnapLength(Bounds.size.x);
        public float StepZ => SnapLength(Bounds.size.z);

        public static PieceInfo Get(GameObject p_prefab)
        {
            if (p_prefab == null) return null;
            if (!s_cache.TryGetValue(p_prefab, out PieceInfo info))
            {
                info = new PieceInfo(p_prefab);
                s_cache[p_prefab] = info;
            }
            return info;
        }

        public static void ClearCache()
        {
            foreach (PieceInfo info in s_cache.Values)
                foreach (Mesh mesh in info._baked)
                    if (mesh != null) Object.DestroyImmediate(mesh);
            s_cache.Clear();
        }

        /// <summary>The (posed) mesh and its matrix in prefab root space for one of the prefab's renderers.</summary>
        public bool TryGetPart(Renderer p_renderer, out Mesh p_mesh, out Matrix4x4 p_local)
        {
            bool found = _parts.TryGetValue(p_renderer, out (Mesh Mesh, Matrix4x4 Local) part);
            p_mesh = part.Mesh;
            p_local = part.Local;
            return found && p_mesh != null;
        }

        public static float SnapLength(float p_size)
        {
            if (p_size < 0.01f) return 1f;
            float rounded = Mathf.Round(p_size * 4f) / 4f;
            return rounded > 0f && Mathf.Abs(rounded - p_size) < 0.03f ? rounded : p_size;
        }

        private PieceInfo(GameObject p_prefab)
        {
            Prefab = p_prefab;
            Matrix4x4 toRoot = p_prefab.transform.worldToLocalMatrix;
            bool hasBounds = false;
            Bounds bounds = default;

            Renderer[] renderers = p_prefab.GetComponentsInChildren<Renderer>(true);
            Dictionary<Renderer, (Mesh, Matrix4x4)> posed = BakeSkinned(p_prefab, renderers);

            foreach (Renderer renderer in renderers)
            {
                Mesh mesh;
                Matrix4x4 local;
                if (posed != null && posed.TryGetValue(renderer, out (Mesh Mesh, Matrix4x4 Local) bakedPart))
                    (mesh, local) = bakedPart;
                else
                {
                    mesh = renderer is SkinnedMeshRenderer skinned ? skinned.sharedMesh
                        : renderer.TryGetComponent(out MeshFilter filter) ? filter.sharedMesh : null;
                    local = toRoot * renderer.transform.localToWorldMatrix;
                }
                if (mesh == null) continue;

                _parts[renderer] = (mesh, local);
                if (renderer.enabled && ActiveInPrefab(renderer.transform)) Meshes.Add((mesh, local));

                Vector3 c = mesh.bounds.center, e = mesh.bounds.extents;
                for (int corner = 0; corner < 8; corner++)
                {
                    Vector3 p = local.MultiplyPoint3x4(c + new Vector3(
                        (corner & 1) == 0 ? -e.x : e.x,
                        (corner & 2) == 0 ? -e.y : e.y,
                        (corner & 4) == 0 ? -e.z : e.z));
                    if (!hasBounds) { bounds = new Bounds(p, Vector3.zero); hasBounds = true; }
                    else bounds.Encapsulate(p);
                }
            }

            Bounds = hasBounds ? bounds : new Bounds(new Vector3(0.5f, 0.5f, -0.5f), Vector3.one);
        }

        /// <summary>
        /// Bakes every skinned mesh of the prefab in its prefab pose (null when it has none). Baking needs live bones,
        /// so the prefab is instanced in a throwaway preview scene; its renderers line up with the asset's by order.
        /// </summary>
        private Dictionary<Renderer, (Mesh, Matrix4x4)> BakeSkinned(GameObject p_prefab, Renderer[] p_renderers)
        {
            bool any = false;
            foreach (Renderer renderer in p_renderers) any |= renderer is SkinnedMeshRenderer;
            if (!any) return null;

            var result = new Dictionary<Renderer, (Mesh, Matrix4x4)>();
            Scene scene = EditorSceneManager.NewPreviewScene();
            try
            {
                var instance = (GameObject)PrefabUtility.InstantiatePrefab(p_prefab, scene);
                if (instance == null) return null;
                Matrix4x4 toRoot = instance.transform.worldToLocalMatrix;
                Renderer[] live = instance.GetComponentsInChildren<Renderer>(true);
                if (live.Length != p_renderers.Length) return null;

                for (int i = 0; i < live.Length; i++)
                {
                    if (live[i] is not SkinnedMeshRenderer skinned || skinned.sharedMesh == null) continue;
                    var mesh = new Mesh { name = skinned.sharedMesh.name + " (posed)", hideFlags = HideFlags.HideAndDontSave };
                    skinned.BakeMesh(mesh, true); // vertices in renderer space incl. its scale → full matrix below
                    mesh.RecalculateBounds();
                    _baked.Add(mesh);
                    result[p_renderers[i]] = (mesh, toRoot * skinned.transform.localToWorldMatrix);
                }
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(scene);
            }
            return result;
        }

        private static bool ActiveInPrefab(Transform p_t)
        {
            for (; p_t != null; p_t = p_t.parent)
                if (!p_t.gameObject.activeSelf) return false;
            return true;
        }
    }
}
