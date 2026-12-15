using System.Collections.Generic;
using Greeny.Utilities.Modifiers;
using UnityEditor;
using UnityEngine;

namespace Greeny.Editor.LevelEditing
{
    /// <summary>Small helpers shared by the wall and ceiling edits for changing and rebuilding array modifiers.</summary>
    internal static class ArrayOps
    {
        internal static void SetCount(ArrayModifier p_mod, int p_count)
        {
            var so = new SerializedObject(p_mod);
            so.FindProperty("_count").intValue = p_count;
            so.ApplyModifiedProperties();
        }

        /// <summary>Rebuilds the first modifier on <paramref name="p_t"/> once per call batch (<paramref name="p_done"/>).</summary>
        internal static void Rebuild(Transform p_t, HashSet<ArrayModifier> p_done)
        {
            ArrayModifier first = p_t.GetComponent<ArrayModifier>();
            if (first != null && p_done.Add(first)) first.Rebuild();
        }
    }
}
