using System;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace Greeny.Editor.LevelEditing
{
    /// <summary>
    /// Switches Unity's window layout with the tool: activating the Level Editor loads the chosen saved layout (one
    /// that contains the Level Editor window), exiting it loads the layout you came from
    /// (the last saved layout used outside the Level Editor, Personal by default).
    /// </summary>
    internal static class LevelEditorWindowLayout
    {
        private const string LayoutPref = "Greeny.LevelEditor.windowLayout";
        private const string InLayoutKey = "Greeny.LevelEditor.inEditorLayout";
        private const string DefaultLayoutName = "Level Editor";
        private const string HomePref = "Greeny.LevelEditor.homeLayout";
        private const string SnapshotOfPref = "Greeny.LevelEditor.snapshotOf";
        private const string DefaultHomeName = "Personal";

        // Steps run from EditorApplication.update (delayCall chains get lost when a layout load recreates the windows).
        private static readonly System.Collections.Generic.List<(double At, Action Run)> s_steps = new();
        private static double s_busyUntil;

        /// <summary>True while a layout switch is running: the tool events it causes are ignored.</summary>
        private static bool Switching => s_steps.Count > 0 || EditorApplication.timeSinceStartup < s_busyUntil;

        private static void Schedule(double p_delay, Action p_run)
        {
            s_steps.Add((EditorApplication.timeSinceStartup + p_delay, p_run));
            s_busyUntil = Math.Max(s_busyUntil, EditorApplication.timeSinceStartup + p_delay + 1.0);
            EditorApplication.update -= Poll;
            EditorApplication.update += Poll;
        }

        private static void Poll()
        {
            double now = EditorApplication.timeSinceStartup;
            for (int i = 0; i < s_steps.Count; i++)
            {
                if (s_steps[i].At > now) continue;
                Action run = s_steps[i].Run;
                s_steps.RemoveAt(i--);
                try { run(); }
                catch (Exception e) { Debug.LogWarning("[Level Editor] Layout switch step failed: " + e.Message); }
                s_busyUntil = EditorApplication.timeSinceStartup + 1.0; // the load just happened: ignore its tool events a bit longer
            }
            if (s_steps.Count == 0 && now >= s_busyUntil) EditorApplication.update -= Poll;
        }

        private static readonly Type s_windowLayout = typeof(UnityEditor.Editor).Assembly.GetType("UnityEditor.WindowLayout");

        /// <summary>Name of the layout to switch to; empty = don't switch.</summary>
        public static string Selected
        {
            get => LevelPrefs.GetString(LayoutPref, "");
            set => LevelPrefs.SetString(LayoutPref, value ?? "");
        }

        private static string LayoutFolder
        {
            get
            {
                try
                {
                    var path = s_windowLayout?.GetProperty("layoutsModePreferencesPath", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null) as string;
                    if (!string.IsNullOrEmpty(path)) return path;
                }
                catch { /* fall through */ }
                return Path.Combine(UnityEditorInternal.InternalEditorUtility.unityPreferencesFolder, "Layouts", "default");
            }
        }

        private static string PathOf(string p_name) => Path.Combine(LayoutFolder, p_name + ".wlt");

        private static string SnapshotPath => Path.GetFullPath(Path.Combine(Application.dataPath, "..", "UserSettings", "GreenyLevelEditor", "PreviousLayout.wlt"));

        public static string[] Available() =>
            Directory.Exists(LayoutFolder)
                ? Directory.GetFiles(LayoutFolder, "*.wlt").Select(Path.GetFileNameWithoutExtension).OrderBy(n => n).ToArray()
                : Array.Empty<string>();

        private static bool InLayout
        {
            get => SessionState.GetBool(InLayoutKey, false);
            set => SessionState.SetBool(InLayoutKey, value);
        }

        private static bool Save(string p_path)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(p_path));
                MethodInfo save = s_windowLayout?.GetMethod("SaveWindowLayout", BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(string), typeof(bool) }, null);
                if (save == null) return false;
                save.Invoke(null, new object[] { p_path, false });
                return File.Exists(p_path);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Level Editor] Couldn't save the window layout: " + e.Message);
                return false;
            }
        }

        private static string LastLoadedName()
        {
            try { return s_windowLayout?.GetProperty("lastLoadedLayoutName", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null) as string; }
            catch { return null; }
        }

        private static void SetLastLoadedName(string p_name)
        {
            try { s_windowLayout?.GetProperty("lastLoadedLayoutName", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.SetValue(null, p_name); }
            catch { /* only affects the name Unity shows for the current layout */ }
        }

        /// <summary>Layout to go back to on exit: the last saved layout used outside the Level Editor (default Personal).</summary>
        private static string Home
        {
            get => LevelPrefs.GetString(HomePref, DefaultHomeName);
            set => LevelPrefs.SetString(HomePref, value ?? DefaultHomeName);
        }

        /// <summary>Saved layout the snapshot was taken from (empty = no valid snapshot).</summary>
        private static string SnapshotOf
        {
            get => LevelPrefs.GetString(SnapshotOfPref, "");
            set => LevelPrefs.SetString(SnapshotOfPref, value ?? "");
        }

        /// <summary>A layout that can be a home: saved in the layouts folder and not the Level Editor one.</summary>
        private static bool IsHomeCandidate(string p_name) =>
            !string.IsNullOrEmpty(p_name) && p_name != Selected && p_name != DefaultLayoutName && File.Exists(PathOf(p_name));

        /// <summary>
        /// True when the windows on screen are the Level Editor layout. After a restart Unity can forget the last loaded
        /// layout name, so an open palette window counts too: the snapshot must never be taken from the editor layout.
        /// </summary>
        private static bool InEditorLayoutNow(string p_selected) =>
            LastLoadedName() == p_selected || EditorWindow.HasOpenInstances<LevelEditorPaletteWindow>();

        /// <summary>The tool was activated: switch to the chosen layout, or just make sure the palette window exists.</summary>
        public static void OnToolActivated()
        {
            string name = Selected;
            if (string.IsNullOrEmpty(name))
            {
                LevelEditorPaletteWindow.EnsureOpen();
                return;
            }
            if (Switching || InLayout || !File.Exists(PathOf(name))) return;

            if (InEditorLayoutNow(name))
            {
                InLayout = true; // already in it (for example after restarting Unity); keep the home layout and snapshot
                return;
            }

            // Remember where we came from. The snapshot keeps unsaved changes to that layout.
            string last = LastLoadedName();
            if (IsHomeCandidate(last)) Home = last;
            SnapshotOf = Save(SnapshotPath) ? Home : "";
            InLayout = true;
            Schedule(0.1, () => EditorUtility.LoadWindowLayout(PathOf(name)));
            Schedule(0.8, () =>
            {
                if (!LevelEditor.Painting) LevelEditor.SetPainting(true); // loading a layout can recreate the Scene views
                LevelEditorLayout.Request();
            });
        }

        /// <summary>The tool was exited: go back to the layout you came from (never the Level Editor one).</summary>
        public static void OnToolDeactivated()
        {
            if (Switching || !InLayout) return;
            InLayout = false;

            string home = Home;
            if (!IsHomeCandidate(home)) home = IsHomeCandidate(DefaultHomeName) ? DefaultHomeName : null;

            if (home != null && SnapshotOf == home && File.Exists(SnapshotPath))
            {
                // Same layout, with the changes you had made to it; keep Unity showing its real name.
                Schedule(0.1, () =>
                {
                    EditorUtility.LoadWindowLayout(SnapshotPath);
                    SetLastLoadedName(home);
                });
                Schedule(0.6, () => SetLastLoadedName(home)); // in case the load finished on a later frame
            }
            else if (home != null)
                Schedule(0.1, () => EditorUtility.LoadWindowLayout(PathOf(home)));
            else if (File.Exists(SnapshotPath))
                Schedule(0.1, () => EditorUtility.LoadWindowLayout(SnapshotPath));
        }

        /// <summary>Settings row: pick the layout, or save the current window arrangement as the Level Editor layout.</summary>
        public static void DrawGUI()
        {
            string[] names = Available();
            string[] options = new[] { "None" }.Concat(names).ToArray();
            int index = Mathf.Max(0, Array.IndexOf(names, Selected) + 1);
            int pick = EditorGUILayout.Popup(new GUIContent("Editor Layout", "Unity window layout to switch to while the tool is active; your own layout is restored when you exit. None = don't switch."), index, options);
            if (pick != index) Selected = pick == 0 ? "" : names[pick - 1];

            if (GUILayout.Button(new GUIContent("Save Current Layout As \"Level Editor\"", "Arrange your windows (with the Level Editor palette window docked), then click: the layout is saved and selected."), EditorStyles.miniButton)
                && Save(PathOf(DefaultLayoutName)))
            {
                Selected = DefaultLayoutName;
                try { s_windowLayout?.GetMethod("ReloadWindowLayoutMenu", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.Invoke(null, null); }
                catch { /* the layout shows in Window > Layouts after the next restart */ }
            }
        }
    }
}
