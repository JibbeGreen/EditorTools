using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Greeny.Editor.LevelEditing
{
    /// <summary>
    /// Palette thumbnails rendered with PreviewRenderUtility (AssetPreview returns flat grey images for these URP
    /// prefabs). Pieces are viewed from their front (local -z, the side walls face), a few per frame.
    /// </summary>
    internal static class PieceThumbnails
    {
        private const int Size = 128;
        private const int PerFrame = 6;

        private static readonly Dictionary<GameObject, Texture2D> s_cache = new();
        private static PreviewRenderUtility s_renderer;
        private static int s_renderedThisPass;

        /// <summary>Call at the start of each GUI pass; limits how many thumbnails render per pass.</summary>
        public static void BeginPass() => s_renderedThisPass = 0;

        /// <summary>The thumbnail, or null when it is not rendered yet (call again next repaint).</summary>
        public static Texture2D Get(GameObject p_prefab)
        {
            if (p_prefab == null) return null;
            if (s_cache.TryGetValue(p_prefab, out Texture2D tex) && tex != null) return tex;

            if (s_renderedThisPass >= PerFrame) return null;
            s_renderedThisPass++;

            tex = Render(p_prefab);
            s_cache[p_prefab] = tex;
            return tex;
        }

        public static void Clear()
        {
            foreach (Texture2D tex in s_cache.Values)
                if (tex != null) Object.DestroyImmediate(tex);
            s_cache.Clear();
        }

        private static Texture2D Render(GameObject p_prefab)
        {
            PieceInfo info = PieceInfo.Get(p_prefab);
            if (info.Meshes.Count == 0) return null;

            if (s_renderer == null)
            {
                s_renderer = new PreviewRenderUtility();
                AssemblyReloadEvents.beforeAssemblyReload += () =>
                {
                    s_renderer?.Cleanup();
                    s_renderer = null;
                    Clear();
                };
            }

            Bounds b = info.Bounds;
            float radius = Mathf.Max(0.1f, b.extents.magnitude);
            bool flat = b.size.y < 0.25f * Mathf.Max(b.size.x, b.size.z); // floor/ceiling tiles: look more from above
            bool ceiling = p_prefab.name.Contains("Ceiling");                  // faces down: look from below
            Quaternion rot = Quaternion.Euler(ceiling ? -50f : flat ? 55f : 22f, 32f, 0f); // from the front (-z), slightly left

            Camera cam = s_renderer.camera;
            cam.fieldOfView = 30f;
            cam.nearClipPlane = 0.01f;
            cam.farClipPlane = radius * 20f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.2f, 0.21f, 0.23f, 1f);
            cam.transform.rotation = rot;
            cam.transform.position = b.center - rot * Vector3.forward * (radius / Mathf.Sin(15f * Mathf.Deg2Rad)) * 0.95f;

            s_renderer.lights[0].intensity = 2.2f;
            s_renderer.lights[0].transform.rotation = Quaternion.Euler(40f, 20f, 0f);
            s_renderer.lights[1].intensity = 1.2f;
            s_renderer.lights[1].transform.rotation = Quaternion.Euler(20f, 200f, 0f);
            s_renderer.ambientColor = new Color(0.55f, 0.55f, 0.6f);

            s_renderer.BeginStaticPreview(new Rect(0f, 0f, Size, Size));
            foreach (Renderer renderer in p_prefab.GetComponentsInChildren<Renderer>(true))
            {
                Mesh mesh = renderer is SkinnedMeshRenderer skinned ? skinned.sharedMesh
                    : renderer.TryGetComponent(out MeshFilter filter) ? filter.sharedMesh : null;
                if (mesh == null || !renderer.enabled) continue;
                Matrix4x4 matrix = p_prefab.transform.worldToLocalMatrix * renderer.transform.localToWorldMatrix;
                Material[] materials = renderer.sharedMaterials;
                for (int sub = 0; sub < mesh.subMeshCount; sub++)
                {
                    Material material = materials.Length > 0 ? materials[Mathf.Min(sub, materials.Length - 1)] : null;
                    if (material != null) s_renderer.DrawMesh(mesh, matrix, material, sub);
                }
            }
            s_renderer.Render(true);
            Texture2D tex = s_renderer.EndStaticPreview();
            tex.hideFlags = HideFlags.HideAndDontSave;
            return tex;
        }
    }
}
