using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.EditorTools;
using UnityEditor.ShortcutManagement;
using UnityEngine;

namespace Greeny.Editor.PhysicsPlacement
{
    /// <summary>Extension points other tools (the Level Editor) use to share the Drop shortcut.</summary>
    public static class PhysicsPlacementHooks
    {
        /// <summary>Also enables the placement shortcuts while this returns true.</summary>
        public static Func<bool> ExternalActive;

        /// <summary>Supplies the objects to drop instead of the plain selection (null: use the selection).</summary>
        public static Func<List<Transform>> TargetProvider;

        /// <summary>Selected scene objects resolved to what moves as one piece (outermost prefab roots).</summary>
        public static List<Transform> SelectedTargets()
        {
            List<Transform> provided = TargetProvider?.Invoke();
            if (provided != null) return provided;
            var all = Selection.gameObjects.Where(g => g != null && g.scene.IsValid()).Select(g =>
            {
                GameObject root = PrefabUtility.GetOutermostPrefabInstanceRoot(g);
                return (root != null ? root : g).transform;
            }).Distinct().ToList();
            return all.Where(t => !all.Any(o => o != t && t.IsChildOf(o))).ToList();
        }

        public static void DropSelection(bool p_keepUpright)
        {
            List<Transform> targets = SelectedTargets();
            if (targets.Count > 0) PhysicsDropController.Start(targets, p_keepUpright);
        }
    }

    public sealed class PhysicsPlacementShortcutContext : IShortcutContext
    {
        public bool active =>
            !EditorApplication.isPlaying && !EditorGUIUtility.editingTextField &&
            (ToolManager.activeToolType == typeof(PhysicsPlacementTool) || (PhysicsPlacementHooks.ExternalActive?.Invoke() ?? false)) &&
            (EditorWindow.mouseOverWindow is SceneView || EditorWindow.focusedWindow is SceneView);
    }

    [InitializeOnLoad]
    internal static class PhysicsPlacementShortcuts
    {
        private static readonly PhysicsPlacementShortcutContext s_context = new();

        static PhysicsPlacementShortcuts()
        {
            ShortcutManager.RegisterContext(s_context);
            AssemblyReloadEvents.beforeAssemblyReload += () =>
            {
                ShortcutManager.UnregisterContext(s_context);
                PhysicsDropController.Cancel();
            };
        }

        [Shortcut("Physics Placement/Drop Selection", typeof(PhysicsPlacementShortcutContext), KeyCode.G)]
        private static void Drop() => PhysicsPlacementHooks.DropSelection(PhysicsPlacementSettings.instance.keepUpright);

        [Shortcut("Physics Placement/Drop Selection Upright", typeof(PhysicsPlacementShortcutContext), KeyCode.G, ShortcutModifiers.Shift)]
        private static void DropUpright() => PhysicsPlacementHooks.DropSelection(true);

        [MenuItem("Tools/Greeny/Physics Placement/Drop Selection", priority = 20)]
        private static void MenuDrop() => PhysicsPlacementHooks.DropSelection(PhysicsPlacementSettings.instance.keepUpright);

        [MenuItem("Tools/Greeny/Physics Placement/Drop Selection", true)]
        private static bool MenuDropValid() => !EditorApplication.isPlaying && Selection.gameObjects.Length > 0;
    }
}
