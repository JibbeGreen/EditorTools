using Greeny.Editor.PhysicsPlacement;
using UnityEditor;
using UnityEditor.EditorTools;
using UnityEditor.ShortcutManagement;
using UnityEngine;

namespace Greeny.Editor.LevelEditing
{
    /// <summary>The Level Editor as a Scene view tool (Tools overlay). While active it owns Scene view clicks.</summary>
    [EditorTool("Level Editor")]
    public sealed class LevelEditorTool : EditorTool
    {
        private GUIContent _icon;

        public override GUIContent toolbarIcon =>
            _icon ??= new GUIContent(LevelEditor.Icon("Grid.PaintTool"), "Level Editor — paint and edit modular pieces");

        public override void OnActivated() => LevelEditor.Instance.OnToolActivated();

        public override void OnWillBeDeactivated() => LevelEditor.Instance.OnToolDeactivated();

        public override void OnToolGUI(EditorWindow p_window)
        {
            if (p_window is SceneView view) LevelEditor.Instance.OnToolGUI(view);
        }
    }

    [InitializeOnLoad]
    internal static class LevelEditorHooks
    {
        private static readonly LevelEditorShortcutContext s_context = new();

        static LevelEditorHooks()
        {
            // Registered once per domain load. RegisterContext adds a tool-level context, which wins over global
            // bindings such as R (Scale tool) while it is active.
            ShortcutManager.RegisterContext(s_context);
            // Share the physics Drop shortcut (G) while this tool is active, and drop what Select mode has selected.
            PhysicsPlacementHooks.ExternalActive = () => LevelEditor.Painting;
            PhysicsPlacementHooks.TargetProvider = () => LevelEditor.Painting ? LevelEditor.Instance.DropTargets() : null;
            AssemblyReloadEvents.beforeAssemblyReload += () => ShortcutManager.UnregisterContext(s_context);
            SceneView.duringSceneGui += view =>
            {
                LevelEditor.DrawArrayHandles();
                LevelEditor.DrawWallArrows();
                LevelEditor.DrawCeilingArrows();
                LevelEditorLayout.Tick(view);
            };
        }

        [MenuItem("Tools/Greeny/Level Editor", priority = 0)]
        private static void Activate() => LevelEditor.SetPainting(true);
    }

    /// <summary>Active while the Level Editor tool is, with the mouse over (or focus in) a Scene view.</summary>
    public sealed class LevelEditorShortcutContext : IShortcutContext
    {
        public bool active =>
            LevelEditor.Painting && !EditorGUIUtility.editingTextField &&
            (EditorWindow.mouseOverWindow is SceneView || EditorWindow.focusedWindow is SceneView);
    }

    internal static class LevelEditorShortcuts
    {
        private static LevelEditor E => LevelEditor.Instance;

        [Shortcut("Level Editor/Rotate +90", typeof(LevelEditorShortcutContext), KeyCode.R)]
        private static void RotateCw() => E.Rotate(90f);

        [Shortcut("Level Editor/Rotate -90", typeof(LevelEditorShortcutContext), KeyCode.R, ShortcutModifiers.Shift)]
        private static void RotateCcw() => E.Rotate(-90f);

        [Shortcut("Level Editor/Flip Facing", typeof(LevelEditorShortcutContext), KeyCode.F)]
        private static void Flip() => E.ToggleFlip();

        [Shortcut("Level Editor/Swap Selection To Piece", typeof(LevelEditorShortcutContext), KeyCode.T)]
        private static void Swap() => E.ReplaceSelectionWithCurrent();

        [Shortcut("Level Editor/Toggle Pick Pieces", typeof(LevelEditorShortcutContext), KeyCode.P)]
        private static void PickPieces() => E.TogglePickPieces();

        [Shortcut("Level Editor/Previous Piece", typeof(LevelEditorShortcutContext), KeyCode.LeftBracket)]
        private static void PreviousPiece() => E.CyclePiece(-1);

        [Shortcut("Level Editor/Next Piece", typeof(LevelEditorShortcutContext), KeyCode.RightBracket)]
        private static void NextPiece() => E.CyclePiece(1);

        [Shortcut("Level Editor/Level Up", typeof(LevelEditorShortcutContext), KeyCode.PageUp)]
        private static void LevelUp() => E.StepLevel(1);

        [Shortcut("Level Editor/Level Down", typeof(LevelEditorShortcutContext), KeyCode.PageDown)]
        private static void LevelDown() => E.StepLevel(-1);

        [Shortcut("Level Editor/Pick Piece Under Cursor", typeof(LevelEditorShortcutContext), KeyCode.I)]
        private static void Eyedrop() => E.Eyedrop();

        [Shortcut("Level Editor/Mode Select", typeof(LevelEditorShortcutContext), KeyCode.Alpha1)]
        private static void ModeSelect() => E.SetMode(LevelEditor.Mode.Select);

        [Shortcut("Level Editor/Mode Place", typeof(LevelEditorShortcutContext), KeyCode.Alpha2)]
        private static void ModePlace() => E.SetMode(LevelEditor.Mode.Place);

        [Shortcut("Level Editor/Mode Fill", typeof(LevelEditorShortcutContext), KeyCode.Alpha3)]
        private static void ModeFill() => E.SetMode(LevelEditor.Mode.Fill);

        [Shortcut("Level Editor/Mode Room", typeof(LevelEditorShortcutContext), KeyCode.Alpha4)]
        private static void ModeRoom() => E.SetMode(LevelEditor.Mode.Room);

        [Shortcut("Level Editor/Mode Insert", typeof(LevelEditorShortcutContext), KeyCode.Alpha5)]
        private static void ModeInsert() => E.SetMode(LevelEditor.Mode.Insert);

        [Shortcut("Level Editor/Mode Erase", typeof(LevelEditorShortcutContext), KeyCode.Alpha6)]
        private static void ModeErase() => E.SetMode(LevelEditor.Mode.Erase);

        [Shortcut("Level Editor/Toggle Level Editor")]
        private static void Toggle() => LevelEditor.SetPainting(!LevelEditor.Painting);
    }
}
