using System.Collections.Generic;
using System.Linq;
using Greeny.AI.GOAP;
using Greeny.Editor.CharacterDesigning;
using UnityEditor;
using UnityEditor.Callbacks;
using UnityEngine;
using UnityEngine.UIElements;

namespace Greeny.Editor.MindDesigning
{
    /// <summary>
    /// Mind Designer: shows a <see cref="GoapDomainSO"/> as a ladder of goals, most important first, each with the ways to
    /// reach it. "What if" asks the game's planner what an agent would do in a made-up situation, "Live" follows an agent
    /// in play mode. Opens when a domain asset is double-clicked.
    /// </summary>
    public sealed class MindDesignerWindow : EditorWindow, IMindView
    {
        private const string StylePath = "Packages/com.greeny.editortools/Editor/MindDesigner/UI/MindDesigner.uss";
        private const long LiveInterval = 200;

        public enum Mode { Edit, WhatIf, Live }

        [SerializeField] private MindSession _session = new();
        [SerializeField] private Mode _mode;
        [SerializeField] private ScriptableObject _selected;
        [SerializeField] private List<AgentBeliefSO> _switches;

        private DomainUsage _usage;
        private Situation _situation;
        private IMindSource _source;
        private GoapBrain _agent;
        private bool _refreshQueued;
        private AgentGoalSO _shownGoal;

        private MindRoster _roster;
        private LadderView _ladder;
        private SituationPanel _situationPanel;
        private ScrollView _side;
        private Label _title;
        private Label _headline;
        private Button _issuesButton;
        private Button _save;
        private Button _revert;
        private VisualElement _issues;
        private VisualElement _agentBar;
        private readonly Dictionary<Mode, Button> _modeButtons = new();

        public MindModel Model { get; private set; }
        public MindSession Session => _session;
        public DomainUsage Usage => _usage;
        public bool CanEdit => !EditorApplication.isPlayingOrWillChangePlaymode;
        public ScriptableObject Selected => _selected;
        /// <summary>The situation of "What if".</summary>
        public Situation Situation => _situation;
        /// <summary>The last reading shown, or null.</summary>
        public MindReading Reading { get; private set; }

        [MenuItem("Window/Greeny/Mind Designer", priority = 2101)]
        [MenuItem("Tools/Greeny/Mind Designer", priority = 2101)]
        public static MindDesignerWindow Open()
        {
            var window = GetWindow<MindDesignerWindow>();
            window.titleContent = new GUIContent("Mind Designer", DesignerUI.Icon("d_NavMeshAgent Icon"));
            window.minSize = new Vector2(760f, 420f);
            window.Show();
            return window;
        }

        /// <summary>Opens the window on a domain.</summary>
        public static void Edit(GoapDomainSO p_domain) => Open().Load(p_domain);

        [OnOpenAsset]
        private static bool OnOpenDomain(EntityId p_id, int p_line)
        {
            if (EditorUtility.EntityIdToObject(p_id) is not GoapDomainSO domain) return false;
            Edit(domain);
            return true;
        }

        // ------------------------------------------------------------------ lifecycle

        private void OnEnable()
        {
            saveChangesMessage = "This mind has unsaved changes. Save them?";
            _session.Changed += QueueRefresh;
            Undo.undoRedoPerformed += QueueRefresh;
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
            Selection.selectionChanged += FollowSelection;
        }

        private void OnDisable()
        {
            _session.Changed -= QueueRefresh;
            Undo.undoRedoPerformed -= QueueRefresh;
            EditorApplication.playModeStateChanged -= OnPlayModeChanged;
            Selection.selectionChanged -= FollowSelection;
        }

        public override void SaveChanges() { _session.Save(); base.SaveChanges(); }
        public override void DiscardChanges() { _session.Revert(); base.DiscardChanges(); }

        private void CreateGUI()
        {
            _usage = new DomainUsage();
            VisualElement root = rootVisualElement;
            DesignerUI.AddStyle(root);
            var sheet = AssetDatabase.LoadAssetAtPath<StyleSheet>(StylePath);
            if (sheet != null) root.styleSheets.Add(sheet);
            root.AddToClassList("cd-root");
            root.focusable = true;
            root.RegisterCallback<KeyDownEvent>(OnKeyDown, TrickleDown.TrickleDown);
            root.Add(BuildTopBar());

            var body = new VisualElement();
            body.AddToClassList("cd-body");
            root.Add(body);
            _roster = new MindRoster(Load);
            body.Add(_roster);

            var centre = new VisualElement();
            centre.AddToClassList("md-centre");
            _agentBar = new VisualElement();
            _agentBar.AddToClassList("md-agent-bar");
            centre.Add(_agentBar);
            _headline = DesignerUI.Label("", "md-headline");
            centre.Add(_headline);
            _issues = new VisualElement();
            _issues.AddToClassList("md-issues");
            _issues.style.display = DisplayStyle.None;
            centre.Add(_issues);
            _ladder = new LadderView(this);
            centre.Add(_ladder);
            body.Add(centre);

            _side = new ScrollView(ScrollViewMode.Vertical) { horizontalScrollerVisibility = ScrollerVisibility.Hidden };
            _side.AddToClassList("md-side");
            body.Add(_side);

            GoapDomainSO open = _session.Domain != null ? _session.Domain : _usage.Domains.FirstOrDefault();
            _roster.Rebuild(_usage, open);
            if (_session.Domain == null && open != null) _session.Open(open);
            else _session.Refresh();
            Refresh();

            root.schedule.Execute(() => { if (_mode == Mode.Live) ShowReading(); }).Every(LiveInterval);
            root.schedule.Execute(UpdateDirty).Every(500);
        }

        private VisualElement BuildTopBar()
        {
            var bar = new VisualElement();
            bar.AddToClassList("cd-topbar");
            _title = DesignerUI.Label("Mind Designer", "cd-name");
            bar.Add(_title);

            var modes = new VisualElement();
            modes.AddToClassList("md-modes");
            AddMode(modes, Mode.Edit, "Edit", "Change goals and actions");
            AddMode(modes, Mode.WhatIf, "What if", "Make up a situation and see what they would do");
            AddMode(modes, Mode.Live, "Live", "Follow an agent in play mode");
            bar.Add(modes);

            var space = new VisualElement();
            space.style.flexGrow = 1f;
            bar.Add(space);
            _issuesButton = DesignerUI.Button("", () =>
                _issues.style.display = _issues.style.display == DisplayStyle.None ? DisplayStyle.Flex : DisplayStyle.None);
            bar.Add(_issuesButton);
            _revert = DesignerUI.Button("Revert", () => _session.Revert());
            bar.Add(_revert);
            _save = DesignerUI.Button("Save", Save, "cd-btn-primary");
            _save.tooltip = "Save this mind (Ctrl+S)";
            bar.Add(_save);
            bar.Add(DesignerUI.IconButton("d_Refresh", "Rescan minds and the characters that use them", () =>
            {
                _usage.Refresh();
                _roster.Rebuild(_usage, _session.Domain);
                Refresh();
            }));
            return bar;
        }

        private void AddMode(VisualElement p_into, Mode p_mode, string p_text, string p_tooltip)
        {
            Button button = DesignerUI.Button(p_text, () => SetMode(p_mode), "cd-segment");
            button.tooltip = p_tooltip;
            _modeButtons[p_mode] = button;
            p_into.Add(button);
        }

        private void OnKeyDown(KeyDownEvent p_event)
        {
            if (p_event.keyCode != KeyCode.S || !p_event.actionKey) return;
            Save();
            p_event.StopPropagation();
        }

        private void OnPlayModeChanged(PlayModeStateChange p_change)
        {
            _agent = null;
            if (p_change == PlayModeStateChange.EnteredEditMode && _mode == Mode.Live) _mode = Mode.Edit;
            QueueRefresh();
        }

        // ------------------------------------------------------------------ open, save

        public void Load(GoapDomainSO p_domain)
        {
            if (p_domain == null || p_domain == _session.Domain) return;
            if (_session.IsDirty)
            {
                int choice = EditorUtility.DisplayDialogComplex("Mind Designer",
                    $"Save the changes to {DomainUsage.NameOf(_session.Domain)}?", "Save", "Cancel", "Don't save");
                if (choice == 1) return;
                if (choice == 0) _session.Save();
                else _session.Revert();
            }
            _session.Open(p_domain);
            _selected = null;
            _switches = null;
            if (_agent != null && _agent.Domain != p_domain) _agent = null;
            if (_ladder == null) return; // not built yet: CreateGUI picks it up
            _roster.MarkOpen(p_domain);
            Refresh();
        }

        private void Save()
        {
            _session.Save();
            UpdateDirty();
        }

        private void UpdateDirty()
        {
            hasUnsavedChanges = _session.IsDirty;
            _save?.SetEnabled(hasUnsavedChanges);
            _revert?.SetEnabled(hasUnsavedChanges);
        }

        // ------------------------------------------------------------------ showing

        /// <summary>One refresh per frame, however many changes there were.</summary>
        private void QueueRefresh()
        {
            if (_refreshQueued || _ladder == null) return;
            _refreshQueued = true;
            rootVisualElement.schedule.Execute(() => { _refreshQueued = false; Refresh(); });
        }

        private void Refresh()
        {
            if (_ladder == null) return;
            GoapDomainSO domain = _session.Domain;
            Model = domain != null ? new MindModel(domain, _usage.BrainOf(domain)) : null;
            _title.text = domain != null ? DomainUsage.NameOf(domain) : "Mind Designer";
            foreach ((Mode mode, Button button) in _modeButtons) button.EnableInClassList("cd-selected", mode == _mode);
            UpdateDirty();
            if (Model == null) { _ladder.Rebuild(); return; }

            _situation = new Situation(Model, _switches);
            BuildAgentBar();
            BuildSource();
            BuildIssues();
            BuildSide();
            _ladder.Rebuild();
            ShowReading();
        }

        public void SetMode(Mode p_mode)
        {
            _mode = p_mode;
            Refresh();
        }

        private void BuildSource() => _source = _mode switch
        {
            Mode.WhatIf => new WhatIfSource(Model, _situation),
            Mode.Live when _agent != null => new LiveSource(_agent),
            _ => null
        };

        private void BuildSide()
        {
            Vector2 scroll = _side.scrollOffset;
            _side.Clear();
            _situationPanel = null;
            if (_mode == Mode.WhatIf || _source != null)
            {
                _situationPanel = new SituationPanel(this, _situation, _mode == Mode.Live, OnSwitched);
                _side.Add(_situationPanel);
                _situationPanel.Show(Reading);
            }
            if (_mode == Mode.Edit || _selected != null) _side.Add(InspectorPanel.Build(this));
            _side.schedule.Execute(() => _side.scrollOffset = scroll);
        }

        /// <summary>Call after changing <see cref="Situation"/>.</summary>
        public void OnSwitched()
        {
            _switches = _situation.On.ToList();
            ShowReading();
        }

        private void ShowReading()
        {
            AgentGoalSO before = _shownGoal;
            Reading = _source?.Read();
            _ladder.Show(Reading);
            _shownGoal = Reading?.Goal;
            if (_shownGoal != null && _shownGoal != before) // after layout, or a rebuilt ladder has no sizes yet
                _ladder.schedule.Execute(() => { if (_shownGoal != null) _ladder.ScrollToPart(_shownGoal); }).ExecuteLater(50);
            _situationPanel?.Show(Reading);

            _headline.style.display = _mode == Mode.Edit ? DisplayStyle.None : DisplayStyle.Flex;
            if (_mode == Mode.Live && !Application.isPlaying) _headline.text = "Press Play to follow an agent.";
            else if (_mode == Mode.Live && _agent == null) _headline.text = "Pick an agent above, or click one in the Hierarchy.";
            else if (Reading == null) _headline.text = "This agent hasn't started thinking yet.";
            else if (_mode == Mode.Live && !_agent.IsActive) _headline.text = "The AI isn't in control of this agent now (possessed or dead).";
            else if (Reading.Goal == null) _headline.text = "Nothing to do.";
            else _headline.text = $"{Reading.Goal.name}:  {string.Join("  ›  ", Reading.Plan.Select(a => a.name))}";
        }

        private void BuildIssues()
        {
            List<MindIssue> issues = GoapChecks.Run(Model);
            _issuesButton.text = issues.Count == 0 ? "Healthy" : issues.Count == 1 ? "1 warning" : $"{issues.Count} warnings";
            _issuesButton.SetEnabled(issues.Count > 0);
            _issuesButton.EnableInClassList("md-warn", issues.Count > 0);
            _issues.Clear();
            if (issues.Count == 0) _issues.style.display = DisplayStyle.None;
            foreach (MindIssue issue in issues)
            {
                VisualElement row = DesignerUI.Notice(issue.Message, issue.Fix != null && CanEdit ? "Fix" : null, () => issue.Fix(_session));
                row.RegisterCallback<ClickEvent>(e =>
                {
                    if (e.target is Button) return;
                    Select(issue.Part);
                    _ladder.ScrollToPart(issue.Part);
                });
                _issues.Add(row);
            }
        }

        public void Select(ScriptableObject p_part)
        {
            _selected = p_part;
            _ladder.MarkSelected(p_part);
            BuildSide();
        }

        public void Highlight(AgentBeliefSO p_belief) => _ladder.Highlight(p_belief);

        // ------------------------------------------------------------------ live

        private void BuildAgentBar()
        {
            _agentBar.Clear();
            _agentBar.style.display = _mode == Mode.Live && Application.isPlaying ? DisplayStyle.Flex : DisplayStyle.None;
            if (_mode != Mode.Live || !Application.isPlaying) return;

            _agentBar.Add(DesignerUI.Label(_agent != null ? $"Following {_agent.name}" : "No agent picked", "md-word"));
            _agentBar.Add(DesignerUI.Button("Pick agent…", () =>
            {
                var menu = new GenericMenu();
                foreach (GoapBrain brain in FindObjectsByType<GoapBrain>(FindObjectsInactive.Exclude)
                             .Where(b => b.Domain != null).OrderBy(b => b.Domain.name).ThenBy(b => b.name))
                    menu.AddItem(new GUIContent($"{DomainUsage.NameOf(brain.Domain)}/{brain.name.Replace('/', ' ')}"), brain == _agent, () => Follow(brain));
                if (menu.GetItemCount() == 0) menu.AddDisabledItem(new GUIContent("No agents in the scene"));
                menu.ShowAsContext();
            }));
        }

        /// <summary>Shows a running agent, with its own domain.</summary>
        public void Follow(GoapBrain p_brain)
        {
            if (p_brain == null) return;
            Load(p_brain.Domain);
            if (_session.Domain != p_brain.Domain) return; // cancelled
            _agent = p_brain;
            SetMode(Mode.Live);
        }

        private void FollowSelection()
        {
            if (_mode != Mode.Live || !Application.isPlaying || Selection.activeGameObject == null) return;
            var brain = Selection.activeGameObject.GetComponentInParent<GoapBrain>();
            if (brain != null && brain != _agent && brain.Domain != null) Follow(brain);
        }
    }
}
