using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.PackageManager;
using UnityEngine;

namespace Greeny.EditorTools
{
    /// <summary>
    /// Switches all com.greeny.* packages in Packages/manifest.json between local (file:) and git sources.
    /// Git URLs are kept in ProjectSettings/GreenyPackageSources.json (commit this file).
    /// The local packages folder is stored per-user in EditorPrefs.
    /// </summary>
    public static class GreenyPackageSwitcher
    {
        internal const string MenuRoot = "Tools/Greeny Packages/";
        internal const string Prefix = "com.greeny.";
        const string LocalRootPrefKey = "GreenyPackageSwitcher.LocalRoot";
        const string DefaultLocalRoot = @"D:\Resources\Game Development\Packages\Greeny-Packages";

        internal static readonly string ManifestPath = Path.GetFullPath("Packages/manifest.json");
        static readonly string SourcesPath = Path.GetFullPath("ProjectSettings/GreenyPackageSources.json");

        // Matches  "com.greeny.xxx": "value"
        static readonly Regex EntryRegex = new Regex("\"(" + Regex.Escape(Prefix) + "[^\"]+)\"\\s*:\\s*\"([^\"]*)\"");

        internal static string LocalRoot
        {
            get => EditorPrefs.GetString(LocalRootPrefKey, DefaultLocalRoot);
            set => EditorPrefs.SetString(LocalRootPrefKey, value);
        }

        [Serializable] internal class PackageJson { public string name; }
        [Serializable] internal class SourceEntry { public string name; public string gitUrl; }
        [Serializable] internal class SourceList { public List<SourceEntry> packages = new List<SourceEntry>(); }

        // ---------------------------------------------------------------- Menu

        [MenuItem(MenuRoot + "Use Local Packages", priority = 0)]
        static void UseLocal()
        {
            if (!Directory.Exists(LocalRoot))
            {
                EditorUtility.DisplayDialog("Greeny Packages", $"Local packages folder not found:\n{LocalRoot}\n\nSet it via {MenuRoot}Set Local Folder...", "OK");
                return;
            }

            string manifest = File.ReadAllText(ManifestPath);
            var current = ReadEntries(manifest);

            // Remember git URLs before overwriting them.
            var sources = LoadSources();
            foreach (var kv in current.Where(kv => !IsLocal(kv.Value)))
                SetGitUrl(sources, kv.Key, kv.Value);
            SaveSources(sources);

            var localPackages = FindLocalPackages(LocalRoot);
            var missing = new List<string>();

            string updated = EntryRegex.Replace(manifest, m =>
            {
                string name = m.Groups[1].Value;
                if (localPackages.TryGetValue(name, out string dir))
                    return $"\"{name}\": \"{ToFileUrl(dir)}\"";
                missing.Add(name);
                return m.Value;
            });

            Apply(manifest, updated, "local", missing, "No local folder found for");
        }

        [MenuItem(MenuRoot + "Use Git Packages", priority = 1)]
        static void UseGit()
        {
            string manifest = File.ReadAllText(ManifestPath);
            var sources = LoadSources();
            var missing = new List<string>();

            string updated = EntryRegex.Replace(manifest, m =>
            {
                string name = m.Groups[1].Value;
                if (!IsLocal(m.Groups[2].Value)) return m.Value;

                string url = sources.packages.FirstOrDefault(s => s.name == name)?.gitUrl;
                if (string.IsNullOrEmpty(url)) url = GreenyPackageCatalog.Find(name)?.GitUrl;
                if (!string.IsNullOrEmpty(url))
                    return $"\"{name}\": \"{url}\"";
                missing.Add(name);
                return m.Value;
            });

            Apply(manifest, updated, "git", missing, "No git URL stored (add it to ProjectSettings/GreenyPackageSources.json) for");
        }

        [MenuItem(MenuRoot + "Log Status", priority = 20)]
        static void LogStatus()
        {
            var entries = ReadEntries(File.ReadAllText(ManifestPath));
            var lines = entries.Select(kv => $"{(IsLocal(kv.Value) ? "LOCAL" : "GIT  ")}  {kv.Key}  ->  {kv.Value}");
            Debug.Log($"[Greeny Packages] Local root: {LocalRoot}\n" + string.Join("\n", lines));
        }

        [MenuItem(MenuRoot + "Set Local Folder...", priority = 21)]
        static void SetLocalFolder()
        {
            string picked = EditorUtility.OpenFolderPanel("Greeny local packages folder", LocalRoot, "");
            if (string.IsNullOrEmpty(picked)) return;
            LocalRoot = picked;
            Debug.Log($"[Greeny Packages] Local folder set to {picked}");
        }

        // Checkmarks showing the current mode.
        [MenuItem(MenuRoot + "Use Local Packages", true)]
        static bool UseLocalValidate() => ValidateMode(MenuRoot + "Use Local Packages", local: true);

        [MenuItem(MenuRoot + "Use Git Packages", true)]
        static bool UseGitValidate() => ValidateMode(MenuRoot + "Use Git Packages", local: false);

        static bool ValidateMode(string menuPath, bool local)
        {
            try
            {
                var entries = ReadEntries(File.ReadAllText(ManifestPath));
                bool allMatch = entries.Count > 0 && entries.Values.All(v => IsLocal(v) == local);
                Menu.SetChecked(menuPath, allMatch);
            }
            catch { /* manifest unreadable; leave unchecked */ }
            return true;
        }

        // ---------------------------------------------------------------- Helpers

        static void Apply(string original, string updated, string mode, List<string> missing, string missingMsg)
        {
            if (missing.Count > 0)
                Debug.LogWarning($"[Greeny Packages] {missingMsg}:\n  " + string.Join("\n  ", missing));

            if (updated == original)
            {
                Debug.Log($"[Greeny Packages] Already using {mode} packages, nothing changed.");
                return;
            }

            File.WriteAllText(ManifestPath, updated);
            Debug.Log($"[Greeny Packages] Switched com.greeny.* packages to {mode}. Resolving...");
            Client.Resolve();
        }

        internal static Dictionary<string, string> ReadEntries(string manifest)
        {
            var result = new Dictionary<string, string>();
            foreach (Match m in EntryRegex.Matches(manifest))
                result[m.Groups[1].Value] = m.Groups[2].Value;
            return result;
        }

        internal static string ToFileUrl(string dir) => "file:" + dir.Replace('\\', '/');

        internal static bool IsLocal(string value) => value.StartsWith("file:", StringComparison.OrdinalIgnoreCase);

        /// <summary>Scans the root's direct subfolders for package.json files, keyed by package name.</summary>
        internal static Dictionary<string, string> FindLocalPackages(string root)
        {
            var result = new Dictionary<string, string>();
            foreach (string dir in Directory.GetDirectories(root))
            {
                string pkgFile = Path.Combine(dir, "package.json");
                if (!File.Exists(pkgFile)) continue;
                try
                {
                    var pkg = JsonUtility.FromJson<PackageJson>(File.ReadAllText(pkgFile));
                    if (!string.IsNullOrEmpty(pkg?.name) && pkg.name.StartsWith(Prefix))
                        result[pkg.name] = Path.GetFullPath(dir);
                }
                catch (Exception e)
                {
                    Debug.LogWarning($"[Greeny Packages] Could not read {pkgFile}: {e.Message}");
                }
            }
            return result;
        }

        internal static SourceList LoadSources()
        {
            if (!File.Exists(SourcesPath)) return new SourceList();
            return JsonUtility.FromJson<SourceList>(File.ReadAllText(SourcesPath)) ?? new SourceList();
        }

        static void SaveSources(SourceList sources)
        {
            sources.packages = sources.packages.OrderBy(s => s.name).ToList();
            File.WriteAllText(SourcesPath, JsonUtility.ToJson(sources, true));
        }

        static void SetGitUrl(SourceList sources, string name, string url)
        {
            var entry = sources.packages.FirstOrDefault(s => s.name == name);
            if (entry == null) sources.packages.Add(new SourceEntry { name = name, gitUrl = url });
            else entry.gitUrl = url;
        }
    }
}
