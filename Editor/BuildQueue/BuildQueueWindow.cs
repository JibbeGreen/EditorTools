using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Profile;
using UnityEngine;

namespace Greeny.Editor.BuildQueue
{
    /// <summary>
    /// Tools/Greeny/Build/Build Queue: pick and order build profiles, see where each build goes, start the queue
    /// and follow it. The selection is saved per user (<see cref="BuildQueuePreferences"/>).
    /// </summary>
    public sealed class BuildQueueWindow : EditorWindow
    {
        const string MenuRoot = "Tools/Greeny/Build/";

        Vector2 _scroll;
        List<BuildProfile> _profiles = new List<BuildProfile>();
        string _version;
        readonly Dictionary<BuildOutputSettings, UnityEditor.Editor> _editors = new Dictionary<BuildOutputSettings, UnityEditor.Editor>();

        [MenuItem(MenuRoot + "Build Queue", priority = 0)]
        public static void Open() => GetWindow<BuildQueueWindow>("Build Queue").Show();

        [MenuItem(MenuRoot + "Run Build Queue", priority = 1)]
        static void RunSaved()
        {
            var profiles = SelectedProfiles();
            if (profiles.Count == 0)
            {
                EditorUtility.DisplayDialog("Build Queue", "No build profiles are selected. Pick them in Tools/Greeny/Build/Build Queue.", "OK");
                Open();
                return;
            }
            var version = BuildProfileInfo.GlobalVersion();
            if (EditorUtility.DisplayDialog("Build Queue",
                    $"Build v{version}:\n\n{string.Join("\n", profiles.Select(p => "• " + p.name))}", "Build", "Cancel"))
                BuildQueueRunner.Start(profiles, version);
        }

        [MenuItem(MenuRoot + "Run Build Queue", true)]
        static bool RunSavedValidate() => !BuildQueueRunner.IsRunning && !EditorApplication.isPlaying;

        /// <summary>The saved selection, in queue order.</summary>
        public static List<BuildProfile> SelectedProfiles()
        {
            var prefs = BuildQueuePreferences.instance;
            return OrderedProfiles().Where(p => prefs.IsSelected(BuildProfileInfo.Guid(p))).ToList();
        }

        /// <summary>All build profiles: the saved order first, new ones after.</summary>
        static List<BuildProfile> OrderedProfiles()
        {
            var prefs = BuildQueuePreferences.instance;
            var all = BuildProfile.GetAllBuildProfiles().Where(p => p).ToList();
            int Rank(BuildProfile p)
            {
                var i = prefs.order.IndexOf(BuildProfileInfo.Guid(p));
                return i < 0 ? int.MaxValue : i;
            }
            return all.OrderBy(Rank).ThenBy(p => p.name, StringComparer.OrdinalIgnoreCase).ToList();
        }

        void OnEnable()
        {
            BuildQueueRunner.StateChanged += Repaint;
            EditorApplication.projectChanged += Refresh;
            Refresh();
        }

        void OnDisable()
        {
            BuildQueueRunner.StateChanged -= Repaint;
            EditorApplication.projectChanged -= Refresh;
            foreach (var editor in _editors.Values)
                if (editor) DestroyImmediate(editor);
            _editors.Clear();
        }

        void OnFocus() => Refresh();

        void Update()
        {
            if (BuildQueueRunner.IsRunning) Repaint();
        }

        void Refresh()
        {
            _profiles = OrderedProfiles();
            _version = BuildProfileInfo.GlobalVersion();
            Repaint();
        }

        void SaveOrder()
        {
            var prefs = BuildQueuePreferences.instance;
            prefs.order = _profiles.Select(BuildProfileInfo.Guid).ToList();
            prefs.Save();
        }

        void OnGUI()
        {
            var running = BuildQueueRunner.IsRunning;

            EditorGUILayout.Space(4);
            EditorGUILayout.LabelField($"{PlayerSettings.productName}  v{_version}", EditorStyles.boldLabel);
            EditorGUILayout.LabelField("Version comes from the global Player Settings, whatever profile is active.", EditorStyles.miniLabel);
            EditorGUILayout.Space(4);

            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            using (new EditorGUI.DisabledScope(running))
                DrawProfiles();
            EditorGUILayout.Space(8);
            DrawRun();
            EditorGUILayout.EndScrollView();
        }

        void DrawProfiles()
        {
            EditorGUILayout.LabelField("Profiles", EditorStyles.boldLabel);
            if (_profiles.Count == 0)
            {
                EditorGUILayout.HelpBox("No build profiles in the project. Make them in File/Build Profiles.", MessageType.Info);
                return;
            }

            var prefs = BuildQueuePreferences.instance;
            for (var i = 0; i < _profiles.Count; i++)
            {
                var profile = _profiles[i];
                if (!profile) continue;
                var guid = BuildProfileInfo.Guid(profile);

                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        var selected = EditorGUILayout.ToggleLeft(
                            $"{profile.name}   ({BuildProfileInfo.PlatformLabel(BuildProfileInfo.Target(profile))})",
                            prefs.IsSelected(guid), EditorStyles.boldLabel);
                        prefs.SetSelected(guid, selected);

                        if (GUILayout.Button("Select", EditorStyles.miniButton, GUILayout.Width(48)))
                        {
                            Selection.activeObject = profile;
                            EditorGUIUtility.PingObject(profile);
                        }
                        using (new EditorGUI.DisabledScope(i == 0))
                            if (GUILayout.Button("▲", EditorStyles.miniButtonLeft, GUILayout.Width(22))) { Swap(i, i - 1); GUIUtility.ExitGUI(); }
                        using (new EditorGUI.DisabledScope(i == _profiles.Count - 1))
                            if (GUILayout.Button("▼", EditorStyles.miniButtonRight, GUILayout.Width(22))) { Swap(i, i + 1); GUIUtility.ExitGUI(); }
                    }

                    var output = BuildOutputSettings.Resolve(profile, _version);
                    EditorGUILayout.LabelField(Relative(output.CreateArchive ? output.ArchivePath : output.ExecutablePath), EditorStyles.miniLabel);
                    DrawWarnings(profile);
                }
            }
        }

        void DrawWarnings(BuildProfile profile)
        {
            if (BuildProfileInfo.IsDevelopment(profile))
                EditorGUILayout.HelpBox("Development build is on.", MessageType.Warning);

            var overrideVersion = BuildProfileInfo.OverrideVersion(profile);
            if (overrideVersion != null && overrideVersion != _version)
                EditorGUILayout.HelpBox($"Player Settings override has version {overrideVersion}; the queue builds it as {_version}.", MessageType.Warning);

            var settings = BuildOutputSettings.For(profile);
            if (settings)
            {
                var key = "Greeny.BuildQueue.Foldout." + BuildProfileInfo.Guid(profile);
                var open = EditorGUILayout.Foldout(SessionState.GetBool(key, false), "Build Output", true);
                SessionState.SetBool(key, open);
                if (open)
                {
                    if (!_editors.TryGetValue(settings, out var editor) || !editor)
                        _editors[settings] = editor = UnityEditor.Editor.CreateEditor(settings);
                    using (new EditorGUI.IndentLevelScope())
                    using (var check = new EditorGUI.ChangeCheckScope())
                    {
                        editor.OnInspectorGUI();
                        if (check.changed)
                        {
                            EditorUtility.SetDirty(settings);
                            EditorUtility.SetDirty(profile);
                            AssetDatabase.SaveAssetIfDirty(profile);
                        }
                    }
                }
            }
            else
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.HelpBox("No Build Output settings: the defaults are used.", MessageType.Info);
                    if (GUILayout.Button("Add", GUILayout.Width(48), GUILayout.Height(38)))
                    {
                        BuildOutputSettings.AddTo(profile);
                        GUIUtility.ExitGUI();
                    }
                }
            }
        }

        void DrawRun()
        {
            var state = BuildQueueRunner.State;
            var running = BuildQueueRunner.IsRunning;

            if (!running)
            {
                var selected = SelectedProfiles();
                using (new EditorGUI.DisabledScope(selected.Count == 0 || EditorApplication.isPlaying || EditorApplication.isCompiling))
                {
                    var label = selected.Count == 0 ? "Start Queue" : $"Start Queue ({string.Join(" → ", selected.Select(p => p.name))})";
                    if (GUILayout.Button(label, GUILayout.Height(30)))
                    {
                        BuildQueueRunner.Start(selected, _version);
                        GUIUtility.ExitGUI();
                    }
                }
            }

            if (state == null || state.entries.Count == 0) return;

            EditorGUILayout.Space(6);
            EditorGUILayout.LabelField(running ? $"Running  v{state.version}" : $"Last run  v{state.version}", EditorStyles.boldLabel);
            foreach (var entry in state.entries)
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.LabelField(StatusIcon(entry.status), GUILayout.Width(20));
                    EditorGUILayout.LabelField(entry.profileName, GUILayout.Width(140));
                    EditorGUILayout.LabelField(Detail(state, entry), EditorStyles.miniLabel);
                }
                if (entry.status == BuildQueueEntryStatus.Failed && !string.IsNullOrEmpty(entry.message))
                    EditorGUILayout.HelpBox(entry.message, MessageType.Error);
            }

            EditorGUILayout.Space(4);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (running)
                {
                    using (new EditorGUI.DisabledScope(state.cancelRequested))
                        if (GUILayout.Button(state.cancelRequested ? "Cancelling after current…" : "Cancel after current"))
                            BuildQueueRunner.Cancel();
                }
                else
                {
                    var folder = state.entries.Select(e => e.buildFolder).FirstOrDefault(f => !string.IsNullOrEmpty(f));
                    using (new EditorGUI.DisabledScope(folder == null))
                        if (GUILayout.Button("Open Output Folder"))
                            EditorUtility.RevealInFinder(Path.GetDirectoryName(Path.GetDirectoryName(folder)));
                    using (new EditorGUI.DisabledScope(!File.Exists(state.logPath)))
                        if (GUILayout.Button("Open Report"))
                            EditorUtility.OpenWithDefaultApp(state.logPath);
                    if (GUILayout.Button("Clear", GUILayout.Width(60)))
                        BuildQueueRunner.Clear();
                }
            }
        }

        void Swap(int a, int b)
        {
            (_profiles[a], _profiles[b]) = (_profiles[b], _profiles[a]);
            SaveOrder();
        }

        static string StatusIcon(BuildQueueEntryStatus status) => status switch
        {
            BuildQueueEntryStatus.Pending => "·",
            BuildQueueEntryStatus.Running => "▶",
            BuildQueueEntryStatus.Succeeded => "✔",
            BuildQueueEntryStatus.Failed => "✖",
            _ => "–",
        };

        static string Detail(BuildQueueState state, BuildQueueState.Entry entry)
        {
            switch (entry.status)
            {
                case BuildQueueEntryStatus.Running:
                    var elapsed = TimeSpan.FromTicks(DateTime.UtcNow.Ticks - entry.startedTicks).TotalSeconds;
                    return $"{state.phase}  {BuildQueueFormat.Duration(elapsed)}";
                case BuildQueueEntryStatus.Succeeded:
                    return $"{BuildQueueFormat.Duration(entry.totalSeconds)}  {BuildQueueFormat.Size(entry.bytes)}  {Relative(entry.archivePath ?? entry.buildFolder)}";
                case BuildQueueEntryStatus.Failed:
                    return entry.totalSeconds > 0 ? BuildQueueFormat.Duration(entry.totalSeconds) : string.Empty;
                default:
                    return entry.status.ToString();
            }
        }

        static string Relative(string path)
        {
            if (string.IsNullOrEmpty(path)) return string.Empty;
            var project = Path.GetDirectoryName(Application.dataPath) + Path.DirectorySeparatorChar;
            var full = Path.GetFullPath(path);
            return full.StartsWith(project, StringComparison.OrdinalIgnoreCase) ? full.Substring(project.Length).Replace('\\', '/') : full;
        }
    }
}
