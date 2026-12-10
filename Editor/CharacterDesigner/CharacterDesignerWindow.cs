using System.Linq;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Greeny.Editor.CharacterDesigning
{
    /// <summary>
    /// Character Designer: a game-style character creator for character prefabs. Rail of pages on the left, the page's
    /// panel next to it, the character on an orbit stage in the middle and the roster on the right. Edits stay in a
    /// session until Save (Ctrl+S); Revert drops them.
    /// </summary>
    public sealed class CharacterDesignerWindow : EditorWindow
    {
        private const string PagePref = "Greeny.CharacterDesigner.page";
        private const string RosterPref = "Greeny.CharacterDesigner.roster";

        [SerializeField] private string _path;

        private CharacterDesignerSession _session;
        private CharacterDesignerContext _ctx;
        private CharacterDesignerPage _page;

        private CharacterPreview _preview;
        private RosterView _roster;
        private VisualElement _rail;
        private VisualElement _panel;
        private ScrollView _panelScroll;
        private Label _pageTitle;
        private Label _pageSubtitle;
        private Label _nameLabel;
        private VisualElement _badgeSlot;
        private Label _pathLabel;
        private Label _status;
        private VisualElement _dirtyDot;
        private Button _saveButton;
        private Button _revertButton;
        private Button _duplicateButton;
        private VisualElement _emptyState;
        private VisualElement _stageControls;
        private VisualElement _chips;
        private DropdownField _poseField;
        private Slider _poseTime;
        private ToolbarToggle _playButton;
        private bool _pageRebuildQueued;

        [MenuItem("Window/Greeny/Character Designer", priority = 2100)]
        [MenuItem("Tools/Greeny/Character Designer", priority = 2100)]
        public static CharacterDesignerWindow Open()
        {
            var window = GetWindow<CharacterDesignerWindow>();
            window.titleContent = new GUIContent("Character Designer", DesignerUI.Icon("d_AvatarSelector"));
            window.minSize = new Vector2(900f, 520f);
            window.Show();
            return window;
        }

        /// <summary>Opens the window on a character prefab.</summary>
        public static void Edit(string p_prefabPath) => Open().OpenCharacter(p_prefabPath);

        [MenuItem("Assets/Open in Character Designer", true)]
        private static bool CanEditSelected() =>
            Selection.activeObject is GameObject go && PrefabUtility.IsPartOfPrefabAsset(go)
            && CharacterDesignerProfile.Active.ClassOf(go) != null;

        [MenuItem("Assets/Open in Character Designer", priority = 30)]
        private static void EditSelected() => Edit(AssetDatabase.GetAssetPath(Selection.activeObject));

        // ------------------------------------------------------------------ lifecycle

        private void OnEnable()
        {
            saveChangesMessage = "This character has unsaved changes. Save them?";
            Undo.undoRedoPerformed += OnUndoRedo;
        }

        private void OnDisable()
        {
            Undo.undoRedoPerformed -= OnUndoRedo;
            if (_session != null && _session.Dirty)
                Debug.LogWarning($"[Character Designer] Closed with unsaved prefab edits to {_session.Name}; they were dropped.");
            CloseSession();
            _preview?.Dispose();
        }

        public override void SaveChanges()
        {
            _session?.Save();
            base.SaveChanges();
        }

        public override void DiscardChanges()
        {
            _session?.Revert();
            base.DiscardChanges();
        }

        private void CreateGUI()
        {
            VisualElement root = rootVisualElement;
            DesignerUI.AddStyle(root);
            root.AddToClassList("cd-root");
            root.RegisterCallback<KeyDownEvent>(OnKeyDown, TrickleDown.TrickleDown);

            root.Add(BuildTopBar());

            var body = new VisualElement();
            body.AddToClassList("cd-body");
            root.Add(body);

            _rail = new VisualElement();
            _rail.AddToClassList("cd-rail");
            body.Add(_rail);

            _panel = new VisualElement();
            _panel.AddToClassList("cd-panel");
            var panelHeader = new VisualElement();
            panelHeader.AddToClassList("cd-panel-header");
            _pageTitle = DesignerUI.Label("", "cd-page-title");
            _pageSubtitle = DesignerUI.Label("", "cd-page-subtitle");
            panelHeader.Add(_pageTitle);
            panelHeader.Add(_pageSubtitle);
            _panel.Add(panelHeader);
            _panelScroll = new ScrollView(ScrollViewMode.Vertical) { horizontalScrollerVisibility = ScrollerVisibility.Hidden };
            _panelScroll.AddToClassList("cd-panel-scroll");
            _panel.Add(_panelScroll);
            body.Add(_panel);

            body.Add(BuildStage());

            _roster = new RosterView(OpenCharacter);
            body.Add(_roster);
            SetRosterVisible(EditorPrefs.GetBool(RosterPref, true));
            _roster.Refresh();

            if (!string.IsNullOrEmpty(_path)) OpenCharacter(_path, true);
            else ShowEmpty();
        }

        private VisualElement BuildTopBar()
        {
            var bar = new VisualElement();
            bar.AddToClassList("cd-topbar");

            var identity = new VisualElement();
            identity.AddToClassList("cd-topbar-identity");
            _nameLabel = DesignerUI.Label("Character Designer", "cd-name");
            identity.Add(_nameLabel);
            _badgeSlot = new VisualElement();
            _badgeSlot.AddToClassList("cd-badge-slot");
            identity.Add(_badgeSlot);
            _pathLabel = DesignerUI.Label("", "cd-path");
            _pathLabel.RegisterCallback<ClickEvent>(_ =>
            {
                if (_session?.Asset != null) EditorGUIUtility.PingObject(_session.Asset);
            });
            identity.Add(_pathLabel);
            bar.Add(identity);

            _status = DesignerUI.Label("", "cd-status");
            bar.Add(_status);

            _dirtyDot = new VisualElement { tooltip = "Unsaved changes" };
            _dirtyDot.AddToClassList("cd-dirty-dot");
            bar.Add(_dirtyDot);
            _revertButton = DesignerUI.Button("Revert", Revert);
            bar.Add(_revertButton);
            _saveButton = DesignerUI.Button("Save", Save, "cd-btn-primary");
            _saveButton.tooltip = "Save the character (Ctrl+S)";
            bar.Add(_saveButton);

            var sep = new VisualElement();
            sep.AddToClassList("cd-sep");
            bar.Add(sep);

            bar.Add(DesignerUI.Button("+ New", () => ShowSheet(null), "cd-btn-accent"));
            _duplicateButton = DesignerUI.Button("Duplicate", () => ShowSheet(_path));
            bar.Add(_duplicateButton);
            bar.Add(DesignerUI.IconButton("d_UnityEditor.SceneHierarchyWindow", "Show / hide the roster",
                                          () => SetRosterVisible(_roster.style.display == DisplayStyle.None)));
            UpdateTopBar();
            return bar;
        }

        private VisualElement BuildStage()
        {
            var stage = new VisualElement();
            stage.AddToClassList("cd-stage");

            _preview = new CharacterPreview();
            _preview.Rebuilt += OnPreviewRebuilt;
            _preview.DrawHandles += _ => _page?.DrawPreviewHandles(_ctx);
            stage.Add(_preview);

            _emptyState = new VisualElement();
            _emptyState.AddToClassList("cd-empty");
            _emptyState.Add(DesignerUI.Label("No character open", "cd-empty-title"));
            _emptyState.Add(DesignerUI.Label("Pick one from the roster, or create a new one.", "cd-empty-text"));
            _emptyState.Add(DesignerUI.Button("+ New Character", () => ShowSheet(null), "cd-btn-accent"));
            stage.Add(_emptyState);

            _stageControls = new VisualElement { pickingMode = PickingMode.Ignore };
            _stageControls.AddToClassList("cd-stage-overlay");
            stage.Add(_stageControls);

            // Top right: pose + view toggles.
            var top = new VisualElement();
            top.AddToClassList("cd-stage-top");
            _poseField = new DropdownField();
            _poseField.AddToClassList("cd-pose");
            _poseField.tooltip = "Pose (an animation clip of the character's Animator)";
            _poseField.RegisterValueChangedCallback(e =>
            {
                AnimationClip clip = _preview.Poses.FirstOrDefault(c => c.name == e.newValue);
                _preview.SetPose(clip, _poseTime.value);
            });
            top.Add(_poseField);
            _poseTime = new Slider(0f, 1f) { value = 0.25f, tooltip = "Time in the pose clip" };
            _poseTime.AddToClassList("cd-pose-time");
            _poseTime.RegisterValueChangedCallback(e => _preview.SetPose(_preview.Pose, e.newValue));
            _preview.PoseTimeAdvanced += t => _poseTime.SetValueWithoutNotify(t);
            _playButton = new ToolbarToggle { text = "\u25B6", tooltip = "Play the selected animation in a loop" };
            _playButton.AddToClassList("cd-chip");
            _playButton.RegisterValueChangedCallback(e =>
            {
                _preview.Playing = e.newValue;
                _playButton.text = e.newValue ? "\u275A\u275A" : "\u25B6";
            });
            top.Add(_playButton);
            top.Add(_poseTime);
            var turntable = new ToolbarToggle { text = "Turntable", tooltip = "Slowly rotate the camera around the character" };
            turntable.AddToClassList("cd-chip");
            turntable.RegisterValueChangedCallback(e => _preview.Turntable = e.newValue);
            top.Add(turntable);
            top.Add(DesignerUI.IconButton("d_Refresh", "Reset view (double-click the stage)", () => _preview.ResetView(), "cd-chip-icon"));
            _stageControls.Add(top);

            // Bottom centre: focus chips.
            _chips = new VisualElement();
            _chips.AddToClassList("cd-chips");
            _stageControls.Add(_chips);
            BuildChips();

            var help = DesignerUI.Label("Drag: orbit   ·   Middle / Alt+drag: pan   ·   Wheel: zoom   ·   F: frame", "cd-stage-help");
            _stageControls.Add(help);
            return stage;
        }

        private void BuildChips()
        {
            _chips.Clear();
            foreach (CharacterDesignerProfile.FocusPreset preset in CharacterDesignerProfile.Active.focusPresets)
            {
                string name = preset.name;
                Button chip = DesignerUI.Button(name, () => _preview.Focus(name), "cd-chip");
                _chips.Add(chip);
            }
        }

        // ------------------------------------------------------------------ session

        public void OpenCharacter(string p_path) => OpenCharacter(p_path, false);

        private void OpenCharacter(string p_path, bool p_force)
        {
            if (!p_force && p_path == _path && _session != null) return;
            if (_session != null && _session.Dirty)
            {
                int choice = EditorUtility.DisplayDialogComplex("Unsaved changes",
                    $"Save the changes to {_session.Name} before switching?", "Save", "Cancel", "Don't Save");
                if (choice == 1) { _roster?.Select(_path); return; }
                if (choice == 0) _session.Save();
                else _session.Revert();
            }
            CloseSession();

            _session = CharacterDesignerSession.Open(p_path);
            if (_session == null)
            {
                _path = null;
                ShowEmpty();
                return;
            }
            _path = p_path;
            _session.Changed += OnSessionChanged;
            _ctx = new CharacterDesignerContext(_session, _preview, s => SetStatus(s), QueuePageRebuild);

            _emptyState.style.display = DisplayStyle.None;
            _stageControls.style.display = DisplayStyle.Flex;
            _panel.style.display = DisplayStyle.Flex;
            _preview.SetSource(_session.Root, true);
            RefreshPoses();
            BuildRail();
            ShowPage(PickPage(EditorPrefs.GetString(PagePref, "")));
            _roster?.Select(p_path);
            UpdateTopBar();
            SetStatus("");
        }

        private void CloseSession()
        {
            if (_page != null && _ctx != null) _page.OnHide(_ctx);
            _page = null;
            if (_session != null)
            {
                _session.Changed -= OnSessionChanged;
                _session.Dispose();
            }
            _session = null;
            _ctx = null;
            hasUnsavedChanges = false;
        }

        private void ShowEmpty()
        {
            CloseSession();
            _preview?.SetSource(null, false);
            if (_emptyState != null) _emptyState.style.display = DisplayStyle.Flex;
            if (_stageControls != null) _stageControls.style.display = DisplayStyle.None;
            if (_panel != null) _panel.style.display = DisplayStyle.None;
            _rail?.Clear();
            UpdateTopBar();
        }

        private void OnSessionChanged(ChangeKind p_kind)
        {
            hasUnsavedChanges = _session != null && _session.Dirty;
            UpdateTopBar();
            // Revert/Reload swap the editable root: point the preview at the new one.
            if (_session != null && _preview.Source != _session.Root) _preview.SetSource(_session.Root, false);
            else if (p_kind >= ChangeKind.Visual) _preview.RequestRebuild();
            if (p_kind == ChangeKind.Structure) QueuePageRebuild();
        }

        private void OnUndoRedo()
        {
            if (_session == null) return;
            _session.NotifyChanged(ChangeKind.Structure);
        }

        private void OnPreviewRebuilt(CharacterPreview p_preview)
        {
            if (_ctx == null) return;
            foreach (CharacterDesignerExtension e in CharacterDesignerExtension.All)
            {
                try { e.DecoratePreview(_ctx, p_preview); }
                catch (System.Exception ex) { Debug.LogException(ex); }
            }
        }

        private void Save()
        {
            if (_session == null) return;
            _session.Save();
            hasUnsavedChanges = false;
            CharacterThumbnails.Invalidate(_session.Asset);
            _roster.Refresh();
            UpdateTopBar();
            SetStatus($"Saved {_session.Name}");
        }

        private void Revert()
        {
            if (_session == null || !_session.Dirty) return;
            if (!EditorUtility.DisplayDialog("Revert", $"Drop all unsaved changes to {_session.Name}?", "Revert", "Cancel")) return;
            _session.Revert();
            hasUnsavedChanges = false;
            SetStatus("Reverted");
        }

        private void OnKeyDown(KeyDownEvent e)
        {
            if ((e.ctrlKey || e.commandKey) && e.keyCode == KeyCode.S)
            {
                Save();
                e.StopPropagation();
            }
        }

        // ------------------------------------------------------------------ pages

        private void BuildRail()
        {
            _rail.Clear();
            foreach (CharacterDesignerPage page in CharacterDesignerPage.All)
            {
                if (!SafeSupports(page)) continue;
                var button = new Button(() => ShowPage(page)) { tooltip = page.Title, userData = page };
                button.AddToClassList("cd-rail-btn");
                button.Add(new Image { image = DesignerUI.Icon(page.IconName), scaleMode = ScaleMode.ScaleToFit });
                button.Add(DesignerUI.Label(page.Title, "cd-rail-label"));
                _rail.Add(button);
            }
            if (_rail.childCount == 0)
                _rail.Add(DesignerUI.Label("No pages", "cd-rail-label"));
        }

        private bool SafeSupports(CharacterDesignerPage p_page)
        {
            try { return p_page.Supports(_ctx); }
            catch (System.Exception e) { Debug.LogException(e); return false; }
        }

        private CharacterDesignerPage PickPage(string p_id) =>
            CharacterDesignerPage.All.FirstOrDefault(p => p.Id == p_id && SafeSupports(p))
            ?? CharacterDesignerPage.All.FirstOrDefault(SafeSupports);

        private void ShowPage(CharacterDesignerPage p_page)
        {
            if (_page != null && _page != p_page && _ctx != null) _page.OnHide(_ctx);
            bool changed = _page != p_page;
            _page = p_page;
            if (p_page != null) EditorPrefs.SetString(PagePref, p_page.Id);
            foreach (VisualElement b in _rail.Children()) b.EnableInClassList("cd-active", b.userData == p_page);
            RebuildPage();
            if (changed && p_page?.FocusPreset != null) _preview.Focus(p_page.FocusPreset);
            _preview.Repaint();
        }

        private void QueuePageRebuild()
        {
            if (_pageRebuildQueued) return;
            _pageRebuildQueued = true;
            rootVisualElement.schedule.Execute(() =>
            {
                _pageRebuildQueued = false;
                if (_session == null) return;
                // Structure may have changed which pages apply.
                BuildRail();
                if (_page != null && !SafeSupports(_page)) _page = PickPage(null);
                foreach (VisualElement b in _rail.Children()) b.EnableInClassList("cd-active", b.userData == _page);
                RebuildPage();
                RefreshPoses();
            });
        }

        private void RebuildPage()
        {
            float scroll = _panelScroll.scrollOffset.y;
            _panelScroll.Clear();
            _pageTitle.text = _page?.Title ?? "";
            _pageSubtitle.text = _page?.Subtitle ?? "";
            _pageSubtitle.style.display = string.IsNullOrEmpty(_page?.Subtitle) ? DisplayStyle.None : DisplayStyle.Flex;
            if (_page == null || _ctx == null) return;
            try { _panelScroll.Add(_page.Build(_ctx)); }
            catch (System.Exception e)
            {
                Debug.LogException(e);
                _panelScroll.Add(DesignerUI.Notice($"This page failed to build: {e.Message}"));
            }
            _panelScroll.schedule.Execute(() => _panelScroll.scrollOffset = new Vector2(0f, scroll));
        }

        // ------------------------------------------------------------------ chrome

        private void RefreshPoses()
        {
            var names = _preview.Poses.Select(c => c.name).ToList();
            names.Insert(0, "Rest Pose");
            _poseField.choices = names;
            _poseField.SetValueWithoutNotify(_preview.Pose != null ? _preview.Pose.name : "Rest Pose");
            _poseTime.SetValueWithoutNotify(_preview.PoseTime);
        }

        private void UpdateTopBar()
        {
            if (_nameLabel == null) return;
            bool open = _session != null && _session.IsValid;
            _nameLabel.text = open ? CharacterDesignerExtension.DisplayName(_session.Asset) : "Character Designer";
            _pathLabel.text = open ? _session.Path : "";
            _badgeSlot.Clear();
            CharacterDesignerProfile.CharacterClass cls = open ? CharacterDesignerProfile.Active.ClassOf(_session.Asset) : null;
            if (cls != null)
            {
                bool template = cls.prefab == _session.Asset;
                _badgeSlot.Add(DesignerUI.Badge(template ? $"{cls.name} template" : cls.name, cls.color));
            }
            bool dirty = open && _session.Dirty;
            _dirtyDot.style.visibility = dirty ? Visibility.Visible : Visibility.Hidden;
            _saveButton.SetEnabled(dirty);
            _revertButton.SetEnabled(dirty);
            _duplicateButton.SetEnabled(open);
        }

        private void SetStatus(string p_text)
        {
            if (_status != null) _status.text = p_text ?? "";
        }

        private void SetRosterVisible(bool p_visible)
        {
            _roster.style.display = p_visible ? DisplayStyle.Flex : DisplayStyle.None;
            EditorPrefs.SetBool(RosterPref, p_visible);
        }

        private void ShowSheet(string p_duplicateOf)
        {
            rootVisualElement.Q<NewCharacterPanel>()?.RemoveFromHierarchy();
            var sheet = new NewCharacterPanel(p_duplicateOf, path =>
            {
                _roster.Refresh();
                OpenCharacter(path);
                SetStatus($"Created {System.IO.Path.GetFileNameWithoutExtension(path)}");
            });
            rootVisualElement.Add(sheet);
        }
    }
}
