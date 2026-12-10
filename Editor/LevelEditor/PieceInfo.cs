using System.Collections.Generic;
using UnityEngine;

namespace Greeny.Editor.LevelEditing
{
    /// <summary>
    /// Cached geometry of a palette prefab: its bounds in the prefab root's local space (the same way ArrayModifier
    /// measures it, from mesh bounds + transform matrices) and the meshes used to draw the ghost preview.
    /// </summary>
    internal sealed class PieceInfo
    {
        private static readonly Dictionary<GameObject, PieceInfo> s_cache = new();

        public readonly GameObject Prefab;
        public readonly Bounds Bounds;
        public readonly List<(Mesh Mesh, Matrix4x4 Local)> Meshes = new();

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

        public static void ClearCache() => s_cache.Clear();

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

            foreach (Renderer renderer in p_prefab.GetComponentsInChildren<Renderer>(true))
            {
                Mesh mesh = renderer is SkinnedMeshRenderer skinned ? skinned.sharedMesh
                    : renderer.TryGetComponent(out MeshFilter filter) ? filter.sharedMesh : null;
                if (mesh == null) continue;

                Matrix4x4 local = toRoot * renderer.transform.localToWorldMatrix;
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

        private static bool ActiveInPrefab(Transform p_t)
        {
            for (; p_t != null; p_t = p_t.parent)
                if (!p_t.gameObject.activeSelf) return false;
            return true;
        }
    }
}
