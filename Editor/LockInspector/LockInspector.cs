#if !GREENY_UNITYUTILS_LOCK_INSPECTOR // com.gitamend.unityutils already binds Edit/Toggle Inspector Lock %l
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace Greeny.Editor
{
    /// <summary>
    /// Toggles the lock on every open Inspector window (Ctrl/Cmd+L by default) and the Transform's
    /// Constrain Proportions toggle of the inspected objects.
    /// <para>Rebind it under Edit &gt; Shortcuts &gt; Main Menu &gt; Edit &gt; Toggle Inspector Lock.</para>
    /// </summary>
    public static class LockInspector
    {
        public const string MenuPath = "Edit/Toggle Inspector Lock %l";

        const BindingFlags k_Instance = BindingFlags.NonPublic | BindingFlags.Instance;

        // Unity internals, looked up once. Any of these can be null if a Unity version renames them;
        // the matching part is then skipped instead of throwing.
        static readonly System.Type s_inspectorWindowType =
            typeof(UnityEditor.Editor).Assembly.GetType("UnityEditor.InspectorWindow");
        static readonly FieldInfo s_lockTrackerField = s_inspectorWindowType?.GetField("m_LockTracker", k_Instance);
        static readonly MethodInfo s_flipLocked = typeof(EditorGUIUtility).Assembly
            .GetType("UnityEditor.EditorGUIUtility+EditorLockTracker")?.GetMethod("FlipLocked", k_Instance);
        static readonly PropertyInfo s_constrainProportions =
            typeof(Transform).GetProperty("constrainProportionsScale", k_Instance);

        [MenuItem(MenuPath, priority = 160)]
        public static void Toggle()
        {
            FlipInspectorLocks();
            FlipConstrainProportions();
            ActiveEditorTracker.sharedTracker.ForceRebuild();
        }

        [MenuItem(MenuPath, true)]
        static bool CanToggle() => ActiveEditorTracker.sharedTracker.activeEditors.Length != 0;

        static void FlipInspectorLocks()
        {
            if (s_lockTrackerField == null || s_flipLocked == null)
            {
                // Fallback: the shared tracker only drives the focused Inspector.
                ActiveEditorTracker.sharedTracker.isLocked = !ActiveEditorTracker.sharedTracker.isLocked;
                return;
            }

            foreach (Object window in Resources.FindObjectsOfTypeAll(s_inspectorWindowType))
            {
                object tracker = s_lockTrackerField.GetValue(window);
                if (tracker != null) s_flipLocked.Invoke(tracker, null);
            }
        }

        static void FlipConstrainProportions()
        {
            if (s_constrainProportions == null) return;

            foreach (UnityEditor.Editor editor in ActiveEditorTracker.sharedTracker.activeEditors)
            {
                if (editor.target is not Transform target) continue;

                bool constrained = (bool)s_constrainProportions.GetValue(target);
                Undo.RecordObject(target, "Toggle Constrain Proportions");
                s_constrainProportions.SetValue(target, !constrained);
            }
        }
    }
}
#endif
