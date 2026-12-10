using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Greeny.Editor.CharacterDesigning
{
    /// <summary>
    /// Thumbnails of prefabs: bust shots of characters for the roster, or whole-object shots (weapons, props) for
    /// tile pickers, rendered from a look-only copy
    /// (<see cref="PreviewCopy"/>), a couple per call so a long roster fills in over a few frames.
    /// </summary>
    public static class CharacterThumbnails
    {
        private const int Size = 128;
        private const int PerPass = 2;

        private static readonly Dictionary<(GameObject, bool), Texture2D> s_cache = new();
        private static readonly HashSet<Texture2D> s_owned = new();
        private static PreviewRenderUtility s_util;
        private static GameObject s_stage;
        private static int s_renderedThisPass;

        public static void BeginPass() => s_renderedThisPass = 0;

        /// <summary>
        /// The thumbnail, or null when not rendered yet (ask again later). <paramref name="p_whole"/> frames the whole
        /// object from the side instead of a character's bust.
        /// </summary>
        public static Texture2D Get(GameObject p_prefab, bool p_whole = false)
        {
            if (p_prefab == null) return null;
            if (s_cache.TryGetValue((p_prefab, p_whole), out Texture2D tex) && tex != null) return tex;
            if (s_renderedThisPass >= PerPass) return null;
            s_renderedThisPass++;
            tex = Render(p_prefab, p_whole);
            // Nothing to render: cache the prefab icon so it is not tried again every pass.
            if (tex == null) tex = EditorGUIUtility.IconContent("d_Prefab Icon").image as Texture2D ?? Texture2D.grayTexture;
            s_cache[(p_prefab, p_whole)] = tex;
            return tex;
        }

        public static void Invalidate(GameObject p_prefab)
        {
            if (p_prefab == null) return;
            foreach (bool whole in new[] { false, true })
            {
                if (!s_cache.TryGetValue((p_prefab, whole), out Texture2D tex)) continue;
                Destroy(tex);
                s_cache.Remove((p_prefab, whole));
            }
        }

        public static void Clear()
        {
            foreach (Texture2D tex in s_cache.Values) Destroy(tex);
            s_cache.Clear();
        }

        // Only our own renders: the placeholder icon belongs to the editor.
        private static void Destroy(Texture2D p_tex)
        {
            if (p_tex != null && s_owned.Remove(p_tex)) Object.DestroyImmediate(p_tex);
        }

        private static Texture2D Render(GameObject p_prefab, bool p_whole)
        {
            if (s_util == null)
            {
                s_util = new PreviewRenderUtility();
                s_stage = new GameObject("Thumbnail Stage") { hideFlags = HideFlags.HideAndDontSave };
                s_util.AddSingleGO(s_stage);
                AssemblyReloadEvents.beforeAssemblyReload += () =>
                {
                    s_util?.Cleanup();
                    s_util = null;
                    Clear();
                };
            }

            s_stage.SetActive(false);
            GameObject copy = PreviewCopy.Create(p_prefab, s_stage.transform);
            s_stage.SetActive(true);
            try
            {
                Bounds b = default;
                bool any = false;
                foreach (Renderer r in copy.GetComponentsInChildren<Renderer>(false))
                {
                    if (!r.enabled) continue;
                    if (!any) { b = r.bounds; any = true; }
                    else b.Encapsulate(r.bounds);
                }
                if (!any) return null;

                Camera cam = s_util.camera;
                cam.fieldOfView = 26f;
                cam.nearClipPlane = 0.005f;
                cam.farClipPlane = 50f;
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(0.16f, 0.165f, 0.18f, 1f);
                Vector3 center;
                float radius;
                Quaternion rot;
                if (p_whole)
                {
                    // Seen from the side: a weapon's barrel (+Z) runs across the tile.
                    center = b.center;
                    radius = Mathf.Max(0.02f, b.extents.magnitude);
                    rot = Quaternion.Euler(18f, 250f, 0f);
                }
                else
                {
                    // Bust: the top ~45% of the body.
                    float height = b.size.y;
                    center = new Vector3(b.center.x, b.max.y - height * 0.24f, b.center.z);
                    radius = height * 0.26f;
                    rot = Quaternion.Euler(4f, 165f, 0f);
                }
                cam.transform.SetPositionAndRotation(center - rot * Vector3.forward * (radius / Mathf.Sin(13f * Mathf.Deg2Rad)), rot);
                cam.farClipPlane = Mathf.Max(50f, radius * 40f);

                s_util.lights[0].intensity = 1.6f;
                s_util.lights[0].transform.rotation = Quaternion.Euler(30f, 140f, 0f);
                s_util.lights[1].intensity = 0.7f;
                s_util.lights[1].transform.rotation = Quaternion.Euler(15f, 250f, 0f);
                s_util.ambientColor = new Color(0.35f, 0.35f, 0.4f);

                s_util.BeginStaticPreview(new Rect(0f, 0f, Size, Size));
                s_util.Render(true);
                Texture2D tex = s_util.EndStaticPreview();
                tex.hideFlags = HideFlags.HideAndDontSave;
                s_owned.Add(tex);
                return tex;
            }
            finally
            {
                Object.DestroyImmediate(copy);
            }
        }
    }
}
