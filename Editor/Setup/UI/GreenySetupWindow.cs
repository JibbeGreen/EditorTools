using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Toolbars;
using UnityEngine;
using UnityEngine.UIElements;

namespace Greeny.EditorTools.Setup
{
    /// <summary>
    /// Tools/Greeny/Setup: installs Greeny packages, checks what they need and builds the core game structure.
    /// Opens by itself when a Greeny package is added (<see cref="SetupWindowTrigger"/>).
    /// </summary>
    public sealed class GreenySetupWindow : EditorWindow
    {
        /// <summary>Main toolbar element id; the toolbar's context menu shows/hides it under this path.</summary>
        public const string ToolbarPath = "Greeny/Install Packages";

        const string StylePath = "Packages/com.greeny.editortools/Editor/Setup/UI/GreenySetup.uss";

        [SerializeField] int _page;
        [SerializeField] PackagesPage _packages = new PackagesPage();

        readonly List<SetupPage> _pages = new List<SetupPage>();
        readonly List<Button> _tabs = new List<Button>();
        ScrollView _content;
        VisualElement _actions;

        [MenuItem("Tools/Greeny/Setup", priority = -100)]
        public static void Open()
        {
            var window = GetWindow<GreenySetupWindow>(true, "Greeny Setup");
            window.minSize = new Vector2(760, 520);
            window.Show();
            window.Refresh();
        }

        [MainToolbarElement(ToolbarPath, defaultDockPosition = MainToolbarDockPosition.Middle)]
        static MainToolbarElement CreateToolbarButton()
        {
            var icon = EditorGUIUtility.IconContent("Package Manager").image as Texture2D;
            return new MainToolbarButton(
                new MainToolbarContent("Greeny Setup", icon, "Install Greeny packages and set up the project"), Open);
        }

        void OnEnable()
        {
            GreenyPackageInstaller.Changed += Refresh;
            SetupRunner.Changed += Refresh;
            EditorApplication.projectChanged += Refresh;
        }

        void OnDisable()
        {
            GreenyPackageInstaller.Changed -= Refresh;
            SetupRunner.Changed -= Refresh;
            EditorApplication.projectChanged -= Refresh;
        }

        void CreateGUI()
        {
            _pages.Clear();
            _tabs.Clear();
            _pages.Add(_packages);
            _pages.Add(new RequirementsPage());
            _pages.Add(new ProjectSetupPage());

            var root = rootVisualElement;
            root.Clear();
            root.styleSheets.Add(AssetDatabase.LoadAssetAtPath<StyleSheet>(StylePath));
            root.AddToClassList("gs-root");

            var header = SetupUI.Box("gs-header");
            header.Add(SetupUI.Text("Greeny", "gs-logo"));
            header.Add(SetupUI.Text("Install packages and set up your game's core structure.", "gs-tagline"));
            root.Add(header);

            var body = SetupUI.Box("gs-body");
            var sidebar = SetupUI.Box("gs-sidebar");
            for (int i = 0; i < _pages.Count; i++)
            {
                int index = i;
                var tab = new Button(() => Show(index)) { text = _pages[i].Title };
                tab.AddToClassList("gs-tab");
                sidebar.Add(tab);
                _tabs.Add(tab);
            }
            body.Add(sidebar);
            _content = new ScrollView();
            _content.AddToClassList("gs-content");
            _actions = SetupUI.Box("gs-actions");
            var page = SetupUI.Box("gs-page");
            page.Add(_content);
            page.Add(_actions);
            body.Add(page);
            root.Add(body);

            var footer = SetupUI.Box("gs-footer");
            var show = new Toggle { text = "Show when Greeny packages are added", value = SetupPreferences.instance.showWhenAdded };
            show.RegisterValueChangedCallback(e =>
            {
                SetupPreferences.instance.showWhenAdded = e.newValue;
                SetupPreferences.instance.Save();
            });
            footer.Add(show);
            footer.Add(SetupUI.Button("Close", Close));
            root.Add(footer);

            Refresh();
        }

        void Show(int page)
        {
            _page = page;
            _content.scrollOffset = Vector2.zero;
            Refresh();
        }

        void Refresh()
        {
            if (_content == null) return;
            _page = Mathf.Clamp(_page, 0, _pages.Count - 1);
            for (int i = 0; i < _tabs.Count; i++) _tabs[i].EnableInClassList("gs-tab-active", i == _page);
            _content.Clear();
            _actions.Clear();
            _pages[_page].Build(_content, _actions, Refresh);
        }
    }

    /// <summary>One tab of the setup window.</summary>
    [System.Serializable]
    abstract class SetupPage
    {
        public abstract string Title { get; }
        /// <param name="actions">Bar that stays visible below the scrolling page.</param>
        /// <param name="refresh">Rebuilds the page, for controls that change what it shows.</param>
        public abstract void Build(VisualElement root, VisualElement actions, System.Action refresh);
    }
}
