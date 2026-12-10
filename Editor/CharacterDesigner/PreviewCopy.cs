using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Greeny.Editor.CharacterDesigning
{
    /// <summary>
    /// Makes a look-only copy of a character for previews: cloned under an inactive parent (so no OnEnable/Awake runs),
    /// then stripped down to transforms, renderers, mesh filters and Animators. Scripts, cameras, lights, audio and
    /// physics never run in the preview scene.
    /// </summary>
    public static class PreviewCopy
    {
        private static readonly Type[] s_keep =
        {
            typeof(Transform), typeof(Renderer), typeof(MeshFilter), typeof(Animator),
        };

        /// <summary>
        /// Clones <paramref name="p_source"/> under <paramref name="p_parent"/> (which must be inactive while this
        /// runs) and fills <paramref name="p_map"/> with source → copy transforms, if given.
        /// </summary>
        public static GameObject Create(GameObject p_source, Transform p_parent, Dictionary<Transform, Transform> p_map = null)
        {
            // Under an active parent, build the copy inside a temporary inactive holder so no script wakes up.
            if (p_parent != null && p_parent.gameObject.activeInHierarchy)
            {
                var holder = new GameObject("Preview Holder") { hideFlags = HideFlags.HideAndDontSave };
                holder.SetActive(false);
                holder.transform.SetParent(p_parent, false);
                GameObject built = Create(p_source, holder.transform, p_map);
                built.transform.SetParent(p_parent, false);
                Object.DestroyImmediate(holder);
                return built;
            }

            GameObject copy = Object.Instantiate(p_source, p_parent, false);
            copy.name = p_source.name;
            copy.transform.localPosition = Vector3.zero;
            copy.transform.localRotation = Quaternion.identity;
            Strip(copy);
            foreach (Transform t in copy.GetComponentsInChildren<Transform>(true))
                t.gameObject.hideFlags = HideFlags.HideAndDontSave;
            if (p_map != null) MapHierarchy(p_source.transform, copy.transform, p_map);
            return copy;
        }

        /// <summary>Removes every component except the look-only ones, honouring [RequireComponent] order.</summary>
        public static void Strip(GameObject p_root)
        {
            var pending = new List<Component>();
            foreach (Component c in p_root.GetComponentsInChildren<Component>(true))
                if (c != null && !Keep(c)) pending.Add(c);

            // A component can only go once nothing left requires it: a few passes cover any dependency chain.
            for (int pass = 0; pass < 8 && pending.Count > 0; pass++)
            {
                for (int i = pending.Count - 1; i >= 0; i--)
                {
                    Component c = pending[i];
                    if (c == null) { pending.RemoveAt(i); continue; }
                    if (IsRequired(c)) continue;
                    Object.DestroyImmediate(c);
                    pending.RemoveAt(i);
                }
            }
            // Whatever still refuses (circular requirements) is at least switched off.
            foreach (Component c in pending)
                if (c is Behaviour b) b.enabled = false;

            foreach (Animator animator in p_root.GetComponentsInChildren<Animator>(true))
            {
                animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            }
            foreach (SkinnedMeshRenderer smr in p_root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                smr.updateWhenOffscreen = true;
        }

        private static bool Keep(Component p_component)
        {
            Type type = p_component.GetType();
            foreach (Type keep in s_keep)
                if (keep.IsAssignableFrom(type)) return true;
            return false;
        }

        private static bool IsRequired(Component p_component)
        {
            Type type = p_component.GetType();
            foreach (Component other in p_component.GetComponents<Component>())
            {
                if (other == null || other == p_component) continue;
                foreach (RequireComponent req in (RequireComponent[])Attribute.GetCustomAttributes(
                             other.GetType(), typeof(RequireComponent), true))
                {
                    if (Requires(req.m_Type0, type) || Requires(req.m_Type1, type) || Requires(req.m_Type2, type))
                        return true;
                }
            }
            return false;
        }

        // A requirement on a base type is met by this component only if no other component satisfies it; keep it
        // simple and treat any match as "required" (the dependent component goes first, then this one).
        private static bool Requires(Type p_required, Type p_type) => p_required != null && p_required.IsAssignableFrom(p_type);

        private static void MapHierarchy(Transform p_source, Transform p_copy, Dictionary<Transform, Transform> p_map)
        {
            p_map[p_source] = p_copy;
            int count = Mathf.Min(p_source.childCount, p_copy.childCount);
            for (int i = 0; i < count; i++) MapHierarchy(p_source.GetChild(i), p_copy.GetChild(i), p_map);
        }
    }
}
