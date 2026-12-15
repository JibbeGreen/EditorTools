using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Overlays;
using UnityEngine;
using UnityEngine.UIElements;

namespace Greeny.Editor.LevelEditing
{
    internal static class LevelEditorUI
    {
        private const string StylePath = "Packages/com.greeny.editortools/Editor/LevelEditor/UI/LevelEditor.uss";

        public static void AddStyle(VisualElement p_element)
        {
            var sheet = AssetDatabase.LoadAssetAtPath<StyleSheet>(StylePath);
            if (sheet != null) p_element.styleSheets.Add(sheet);
        }

        public static VisualElement Root(params string[] p_classes)
        {
            var root = new VisualElement();
            AddStyle(root);
            root.AddToClassList("le-root");
            foreach (string c in p_classes) root.AddToClassList(c);
            return root;
        }

        public static Texture FolderIcon(bool p_all) =>
            EditorGUIUtility.IconContent(p_all ? "Prefab Icon" : "Folder Icon").image;
    }

    /// <summary>Base of the Level Editor overlays: shown only while the tool is active, repainted on editor changes.</summary>
    public abstract class LevelEditorOverlay : Overlay, ITransientOverlay
    {
        public bool visible => LevelEditor.Painting;

        public override void OnCreated() => LevelEditor.Changed += Refresh;

        public override void OnWillBeDestroyed() => LevelEditor.Changed -= Refresh;

        protected abstract void Refresh();
    }

    /// <summary>Mode picker, top centre (Select / Place / Fill / Room / Insert / Erase).</summary>
    [Overlay(typeof(SceneView), LevelEditorLayout.ModeBarId, "Level Editor Modes", true, defaultDockZone = DockZone.Floating)]
    public sealed class LevelEditorModeBarOverlay : LevelEditorOverlay, ILayoutOverlay
    {
        private VisualElement _root;
        private readonly List<Button> _buttons = new();
        private Button _physicsButton;

        public float ContentWidth => _root != null && _root.layout.width > 10f ? _root.layout.width : 340f;

        public override VisualElement CreatePanelContent()
        {
            _root = LevelEditorUI.Root("le-modebar");
            _buttons.Clear();
            for (int i = 0; i < LevelEditor.ModeButtons.Length; i++)
            {
                int index = i;
                (string icon, string label, string tip) = LevelEditor.ModeButtons[i];
                var button = new Button(() => LevelEditor.Instance.SetMode((LevelEditor.Mode)index)) { tooltip = tip };
                button.AddToClassList("le-mode-btn");
                button.Add(new Image { image = LevelEditor.Icon(icon), scaleMode = ScaleMode.ScaleToFit });
                button.Add(new Label(label));
                var key = new Label((i + 1).ToString());
                key.AddToClassList("le-key");
                button.Add(key);
                _buttons.Add(button);
                _root.Add(button);
            }

            _physicsButton = new Button(() => LevelEditor.Instance.UsePhysics = !LevelEditor.Instance.UsePhysics)
            {
                tooltip = "Physics: moved pieces collide with the level and shove props (Select mode). G drops the selection.",
            };
            _physicsButton.AddToClassList("le-mode-btn");
            _physicsButton.Add(new Image { image = EditorGUIUtility.IconContent("Rigidbody Icon").image, scaleMode = ScaleMode.ScaleToFit });
            _physicsButton.Add(new Label("Physics"));
            _root.Add(_physicsButton);

            var more = new Button(ShowMenu) { text = "⋮", tooltip = "Palette window, layout and profile" };
            more.AddToClassList("le-more");
            _root.Add(more);
            Refresh();
            return _root;
        }

        private static void ShowMenu()
        {
            var menu = new GenericMenu();
            menu.AddItem(new GUIContent("Open Palette Window"), false, LevelEditorPaletteWindow.Open);
            menu.AddItem(new GUIContent("Reset Mode Bar and Status Position"), false, LevelEditorLayout.Reset);
            menu.AddItem(new GUIContent("Select Level Editor Profile"), false, () =>
            {
                Selection.activeObject = LevelEditorProfile.Active;
                EditorGUIUtility.PingObject(LevelEditorProfile.Active);
            });
            menu.AddSeparator("");
            menu.AddItem(new GUIContent("Exit Level Editor"), false, () => LevelEditor.SetPainting(false));
            menu.ShowAsContext();
        }

        protected override void Refresh()
        {
            if (_root == null) return;
            int mode = (int)LevelEditor.Instance.CurrentMode;
            for (int i = 0; i < _buttons.Count; i++) _buttons[i].EnableInClassList("le-active", i == mode);
            if (_physicsButton == null) return;
            _physicsButton.style.display = mode == (int)LevelEditor.Mode.Select ? DisplayStyle.Flex : DisplayStyle.None;
            _physicsButton.EnableInClassList("le-active", LevelEditor.Instance.UsePhysics);
        }
    }

    /// <summary>Rotation, level, selection, grid and room kit settings. Docked left like the old tools overlay.</summary>
    [Overlay(typeof(SceneView), LevelEditorLayout.SettingsId, "Level Editor Settings", true, defaultDockZone = DockZone.LeftColumn)]
    public sealed class LevelEditorToolsOverlay : LevelEditorOverlay
    {
        private const float Width = 290f;
        private IMGUIContainer _gui;

        protected override void Refresh() => _gui?.MarkDirtyRepaint();

        public override VisualElement CreatePanelContent()
        {
            // Fixed width: a docked overlay otherwise stretches to its column. Height follows the IMGUI layout.
            _gui = new IMGUIContainer(() => LevelEditor.Instance.DrawToolsGUI())
            {
                style = { width = Width, minWidth = Width, maxWidth = Width },
            };
            return _gui;
        }
    }

    /// <summary>
    /// Status readout (mode, piece, yaw, level, grid, hints). Floats below the mode bar by default; drag it anywhere or
    /// dock it like any other overlay.
    /// </summary>
    [Overlay(typeof(SceneView), LevelEditorLayout.StatusId, "Level Editor Status", true, defaultDockZone = DockZone.Floating)]
    public sealed class LevelEditorStatusOverlay : LevelEditorOverlay, ILayoutOverlay
    {
        private const float Width = 600f;
        private static readonly List<LevelEditorStatusOverlay> s_open = new();
        private IMGUIContainer _gui;

        public float ContentWidth => Width;

        public override void OnCreated()
        {
            base.OnCreated();
            s_open.Add(this);
            floatingChanged += _ => FitWidth();
        }

        /// <summary>Full width while floating; column width when docked so it doesn't spill out of a side column.</summary>
        private void FitWidth()
        {
            if (_gui == null) return;
            float width = floating ? Width : 290f;
            _gui.style.width = width;
            if (floating && size.y > 0f) size = new Vector2(width + 6f, size.y); // floating overlays keep a saved window size
        }

        public override void OnWillBeDestroyed()
        {
            base.OnWillBeDestroyed();
            s_open.Remove(this);
        }

        internal static void RepaintAll()
        {
            foreach (LevelEditorStatusOverlay overlay in s_open) overlay._gui?.MarkDirtyRepaint();
        }

        protected override void Refresh() => _gui?.MarkDirtyRepaint();

        public override VisualElement CreatePanelContent()
        {
            // Fixed width (a docked overlay otherwise stretches to its column); text wraps if a column is narrower.
            _gui = new IMGUIContainer(() => LevelEditor.Instance.DrawHudGUI(Width))
            {
                style = { width = Width, minWidth = 200f, maxWidth = Width, paddingLeft = 6, paddingRight = 6, paddingTop = 3, paddingBottom = 3, backgroundColor = new Color(0f, 0f, 0f, 0.6f) },
            };
            FitWidth();
            return _gui;
        }
    }
}
