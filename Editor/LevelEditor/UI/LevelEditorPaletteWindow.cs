using System;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Greeny.Editor.LevelEditing
{
    /// <summary>
    /// The Level Editor's piece browser as a normal dockable window: categories + search on the left, thumbnails on
    /// the right. Dock it wherever you like (or save a Unity layout that contains it, see Settings > Editor Layout).
    /// </summary>
    public sealed class LevelEditorPaletteWindow : EditorWindow
    {
        private VisualElement _banner;

        [MenuItem("Window/Greeny/Level Editor Palette")]
        public static void Open() => GetWindow<LevelEditorPaletteWindow>("Level Editor");

        /// <summary>Opens the window docked next to the Console / Project tabs, unless one is open already.</summary>
        internal static void EnsureOpen()
        {
            if (Resources.FindObjectsOfTypeAll<LevelEditorPaletteWindow>().Length > 0) return;
            Type[] neighbours =
            {
                typeof(UnityEditor.Editor).Assembly.GetType("UnityEditor.ConsoleWindow"),
                typeof(UnityEditor.Editor).Assembly.GetType("UnityEditor.ProjectBrowser"),
            };
            GetWindow<LevelEditorPaletteWindow>("Level Editor", true, neighbours.Where(t => t != null).ToArray());
        }

        private void CreateGUI()
        {
            titleContent = new GUIContent("Level Editor", LevelEditor.Icon("Grid.PaintTool"));
            minSize = new Vector2(320f, 120f);

            VisualElement root = rootVisualElement;
            LevelEditorUI.AddStyle(root);

            _banner = new VisualElement();
            _banner.AddToClassList("le-banner");
            _banner.Add(new Label("The Level Editor tool is off."));
            _banner.Add(new Button(() => LevelEditor.SetPainting(true)) { text = "Activate" });

            var split = new TwoPaneSplitView(0, 190f, TwoPaneSplitViewOrientation.Horizontal) { viewDataKey = "greeny-level-editor-split" };
            split.AddToClassList("le-window-split");
            split.Add(new CatalogView());
            split.Add(new PaletteView());

            root.Add(_banner);
            root.Add(split);

            LevelEditor.Changed -= RefreshBanner;
            LevelEditor.Changed += RefreshBanner;
            RefreshBanner();
        }

        private void OnDisable() => LevelEditor.Changed -= RefreshBanner;

        private void RefreshBanner()
        {
            if (_banner != null) _banner.style.display = LevelEditor.Painting ? DisplayStyle.None : DisplayStyle.Flex;
        }
    }
}
