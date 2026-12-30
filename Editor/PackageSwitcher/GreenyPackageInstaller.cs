using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.Compilation;
using UnityEditor.PackageManager;
using UnityEngine;

namespace Greeny.EditorTools
{
    /// <summary>
    /// Adds Greeny packages to the manifest, plus the third-party packages they need.
    /// <para>
    /// ZLinq's core DLL only exists on NuGet, and Unity doesn't reload assemblies while there are compile errors. So when
    /// the DLL is missing, NuGetForUnity is installed first, it restores the DLL, and the rest follows after the reload.
    /// </para>
    /// </summary>
    public static class GreenyPackageInstaller
    {
        const string InstallMenu = GreenyPackageSwitcher.MenuRoot + "Install All Packages";
        const string PendingKey = "GreenyPackageInstaller.Pending";
        const string PendingLocalKey = "GreenyPackageInstaller.PendingLocal";
        const string RestoreTriedKey = "GreenyPackageInstaller.RestoreTried";
        const string RequestedKey = "GreenyPackageInstaller.Requested";

        const string NuGetRestoreMenu = "NuGet/Restore Packages";
        const string ZLinqDll = "ZLinq.dll";
        const string ZLinqVersion = "1.5.6";

        static string ManifestPath => GreenyPackageSwitcher.ManifestPath;

        /// <summary>Raised when an install starts, finishes or fails.</summary>
        public static event Action Changed;

        /// <summary>True while an install waits for NuGetForUnity and its reload.</summary>
        public static bool IsInstalling => SessionState.GetString(PendingKey, "").Length > 0;

        public static bool HasLocalFolder => Directory.Exists(GreenyPackageSwitcher.LocalRoot);
        public static string LocalFolder => GreenyPackageSwitcher.LocalRoot;

        /// <summary>
        /// Follows the Greeny packages already in the manifest (this package itself is normally one of them), and otherwise
        /// uses the local folder when it exists.
        /// </summary>
        public static bool PrefersLocal
        {
            get
            {
                if (!HasLocalFolder) return false;
                var entries = GreenyPackageSwitcher.ReadEntries(File.ReadAllText(ManifestPath));
                return entries.Count == 0 || entries.Values.Any(GreenyPackageSwitcher.IsLocal);
            }
        }

        // ------------------------------------------------------------ Queries

        // In the manifest, or embedded in the Packages folder.
        public static bool IsInstalled(string name) => IsInstalled(File.ReadAllText(ManifestPath), name);

        static bool IsInstalled(string manifest, string name) =>
            manifest.Contains($"\"{name}\"") || Directory.Exists(Path.Combine(Path.GetDirectoryName(ManifestPath), name));

        public static bool HasOdin => HasPrecompiled("Sirenix.OdinInspector.Attributes.dll");
        public static bool HasDOTween => HasPrecompiled("DOTween.dll");
        public static bool HasDOTweenModules => HasAssembly("DOTween.Modules");
        public static bool HasZLinq => HasPrecompiled(ZLinqDll);

        /// <summary>
        /// True once for each package this installer added itself, so its registration can be told apart from one the user added.
        /// </summary>
        public static bool TakeRequest(string name)
        {
            var requested = SessionState.GetString(RequestedKey, "").Split('|').ToList();
            if (!requested.Remove(name)) return false;
            SessionState.SetString(RequestedKey, string.Join("|", requested));
            return true;
        }

        /// <summary>Works out what installing <paramref name="selection"/> (with everything it needs) would change.</summary>
        public static GreenyInstallPlan CreatePlan(IEnumerable<string> selection, bool local)
        {
            var names = GreenyPackageCatalog.WithRequired(selection);
            string manifest = File.ReadAllText(ManifestPath);
            var available = Available(local);
            var missing = names.Where(n => !IsInstalled(manifest, n)).ToList();

            bool framework = GreenyPackageCatalog.NeedsFramework(names);
            bool anyThirdParty = GreenyPackageCatalog.UsesThirdParty(names);
            var thirdParty = GreenyPackageCatalog.ThirdParty.Where(p => framework || (anyThirdParty && p.UsedByTools)).ToList();

            return new GreenyInstallPlan
            {
                Names = names,
                Local = local,
                Greeny = missing.Where(available.ContainsKey).ToDictionary(n => n, n => available[n]),
                Unavailable = missing.Where(n => !available.ContainsKey(n)).ToList(),
                ThirdParty = thirdParty
                    .Where(p => !IsInstalled(manifest, p.Name) && (!HasAssembly(p.Assembly) || IsForeignCopy(p)))
                    .ToDictionary(p => p.Name, p => p.Url),
                Conflicts = thirdParty.Where(IsForeignCopy).Select(AssemblyFolder).ToList(),
                NeedsZLinqDll = anyThirdParty && !HasZLinq,
                MissingPlugins = MissingPlugins(anyThirdParty, framework),
            };
        }

        /// <summary>Packages the source offers, with their manifest value.</summary>
        static Dictionary<string, string> Available(bool local)
        {
            if (local)
                return GreenyPackageSwitcher.FindLocalPackages(GreenyPackageSwitcher.LocalRoot)
                    .ToDictionary(kv => kv.Key, kv => GreenyPackageSwitcher.ToFileUrl(kv.Value));

            var urls = GreenyPackageCatalog.Packages.Where(p => p.GitUrl != null).ToDictionary(p => p.Name, p => p.GitUrl);
            // ProjectSettings/GreenyPackageSources.json overrides the built-in repositories per project.
            foreach (var source in GreenyPackageSwitcher.LoadSources().packages.Where(s => !string.IsNullOrEmpty(s.gitUrl)))
                urls[source.name] = source.gitUrl;
            return urls;
        }

        /// <summary>Every package the source offers.</summary>
        public static IEnumerable<string> AvailableNames(bool local) => Available(local).Keys;

        static List<string> MissingPlugins(bool tools, bool framework)
        {
            var missing = new List<string>();
            if (tools && !HasDOTween) missing.Add("DOTween");
            if (framework && !HasDOTweenModules) missing.Add("DOTween's ASMDEF");
            if (framework && !HasOdin) missing.Add("Odin Inspector");
            return missing;
        }

        // A copy under Assets with another asmdef GUID can't be referenced by the Greeny packages, so the package replaces it.
        static bool IsForeignCopy(ThirdPartyPackage package)
        {
            string path = CompilationPipeline.GetAssemblyDefinitionFilePathFromAssemblyName(package.Assembly);
            return !string.IsNullOrEmpty(path) && path.StartsWith("Assets/") && AssetDatabase.AssetPathToGUID(path) != package.AsmdefGuid;
        }

        static string AssemblyFolder(ThirdPartyPackage package) =>
            Path.GetDirectoryName(CompilationPipeline.GetAssemblyDefinitionFilePathFromAssemblyName(package.Assembly)).Replace('\\', '/');

        static bool HasAssembly(string name) =>
            !string.IsNullOrEmpty(CompilationPipeline.GetAssemblyDefinitionFilePathFromAssemblyName(name));

        static bool HasPrecompiled(string dll) => CompilationPipeline.GetPrecompiledAssemblyNames().Contains(dll);

        // ------------------------------------------------------------ Install

        [MenuItem(InstallMenu, priority = -20)]
        static void InstallAll()
        {
            bool local = PrefersLocal;
            InstallWithDialog(CreatePlan(AvailableNames(local), local));
        }

        /// <summary>Lists the changes and installs when the user agrees.</summary>
        public static bool InstallWithDialog(GreenyInstallPlan plan)
        {
            if (plan.IsEmpty)
            {
                EditorUtility.DisplayDialog("Greeny Packages", "These packages are already installed.", "OK");
                return false;
            }
            if (!EditorUtility.DisplayDialog("Install Greeny packages?", Describe(plan), "Install", "Cancel")) return false;
            return Install(plan);
        }

        public static string Describe(GreenyInstallPlan plan)
        {
            string message = $"Source: {(plan.Local ? LocalFolder : "git")}\n\n"
                + $"Greeny packages ({plan.Greeny.Count}):\n{NameList(plan.Greeny.Keys)}\n\n"
                + $"Third-party packages ({plan.ThirdParty.Count}):\n{NameList(plan.ThirdParty.Keys)}";
            if (plan.NeedsZLinqDll) message += $"\n\nNuGet: ZLinq {ZLinqVersion}";
            if (plan.Conflicts.Count > 0)
                message += $"\n\nThese copies clash with the packages and will be moved to the recycle bin:\n{string.Join("\n", plan.Conflicts)}";
            if (plan.Unavailable.Count > 0)
                message += $"\n\nNot available from this source, skipped: {NameList(plan.Unavailable)}";
            if (plan.MissingPlugins.Count > 0)
                message += $"\n\nNot in this project. Import these first or expect compile errors: {string.Join(", ", plan.MissingPlugins)}";
            return message;
        }

        /// <summary>Installs without asking. Returns false when nothing was started.</summary>
        public static bool Install(GreenyInstallPlan plan)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogWarning("[Greeny Packages] Can't install packages in Play mode.");
                return false;
            }
            if (IsInstalling || plan.IsEmpty) return false;

            SessionState.EraseBool(RestoreTriedKey);
            if (!plan.NeedsZLinqDll)
            {
                AddPackages(plan);
                return true;
            }

            AddZLinqToPackagesConfig();
            SessionState.SetString(PendingKey, string.Join("|", plan.Names));
            SessionState.SetBool(PendingLocalKey, plan.Local);

            if (plan.ThirdParty.TryGetValue(GreenyPackageCatalog.NuGetForUnity, out string url))
            {
                Debug.Log("[Greeny Packages] Installing NuGetForUnity first; the other packages follow automatically.");
                AddToManifest(new Dictionary<string, string> { [GreenyPackageCatalog.NuGetForUnity] = url });
            }
            else
            {
                ContinueInstall();
            }
            Changed?.Invoke();
            return true;
        }

        [InitializeOnLoadMethod]
        static void ResumeAfterReload()
        {
            if (AssetDatabase.IsAssetImportWorkerProcess() || !IsInstalling) return;
            EditorApplication.delayCall += ContinueInstall;
        }

        static void ContinueInstall()
        {
            if (!IsInstalling) return;

            if (!HasZLinq)
            {
                // A reload can happen before NuGetForUnity itself is there; wait for the next one.
                if (!HasAssembly("NuGetForUnity")) return;

                if (!SessionState.GetBool(RestoreTriedKey, false))
                {
                    SessionState.SetBool(RestoreTriedKey, true);
                    EditorApplication.ExecuteMenuItem(NuGetRestoreMenu);
                    AssetDatabase.Refresh();
                }

                if (!HasZLinq)
                {
                    // Importing the DLL normally reloads the domain, which resumes the install.
                    if (EditorApplication.isCompiling || EditorApplication.isUpdating) return;

                    SessionState.EraseString(PendingKey);
                    Debug.LogError("[Greeny Packages] NuGetForUnity could not restore ZLinq. Install it via "
                        + "NuGet > Manage NuGet Packages, then install the Greeny packages again.");
                    Changed?.Invoke();
                    return;
                }
            }

            var plan = CreatePlan(SessionState.GetString(PendingKey, "").Split('|'), SessionState.GetBool(PendingLocalKey, false));
            SessionState.EraseString(PendingKey);
            AddPackages(plan);
        }

        static void AddPackages(GreenyInstallPlan plan)
        {
            // Only now, together with the manifest: removing them earlier could break compilation and block the reload.
            foreach (string folder in plan.Conflicts)
            {
                if (AssetDatabase.MoveAssetToTrash(folder)) Debug.Log($"[Greeny Packages] Moved {folder} to the recycle bin.");
                else Debug.LogError($"[Greeny Packages] Could not remove {folder}; delete it by hand, it clashes with the package.");
            }

            SessionState.SetString(RequestedKey, SessionState.GetString(RequestedKey, "") + "|" + string.Join("|", plan.Greeny.Keys));
            AddToManifest(plan.Greeny.Concat(plan.ThirdParty).ToDictionary(kv => kv.Key, kv => kv.Value));
            Changed?.Invoke();
        }

        static void AddToManifest(Dictionary<string, string> packages)
        {
            if (packages.Count == 0)
            {
                Debug.Log("[Greeny Packages] Nothing left to install.");
                return;
            }

            string manifest = File.ReadAllText(ManifestPath);
            Match open = Regex.Match(manifest, "\"dependencies\"\\s*:\\s*\\{");
            if (!open.Success)
            {
                Debug.LogError($"[Greeny Packages] No dependencies block in {ManifestPath}.");
                return;
            }

            int at = open.Index + open.Length;
            bool empty = manifest.Substring(at).TrimStart().StartsWith("}");
            string newLine = manifest.Contains("\r\n") ? "\r\n" : "\n";
            string entries = string.Join("," + newLine, packages
                .OrderBy(kv => kv.Key, StringComparer.Ordinal)
                .Select(kv => $"    \"{kv.Key}\": \"{kv.Value}\""));

            File.WriteAllText(ManifestPath, manifest.Insert(at, newLine + entries + (empty ? newLine : ",")));
            Debug.Log($"[Greeny Packages] Added {packages.Count} packages. Resolving...\n  " + string.Join("\n  ", packages.Keys));
            Client.Resolve();
        }

        static void AddZLinqToPackagesConfig()
        {
            string path = Path.Combine(Application.dataPath, "packages.config");
            string entry = $"  <package id=\"ZLinq\" version=\"{ZLinqVersion}\" manuallyInstalled=\"true\" />\n";
            if (!File.Exists(path))
            {
                File.WriteAllText(path, $"<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<packages>\n{entry}</packages>");
                return;
            }

            string config = File.ReadAllText(path);
            if (config.Contains("id=\"ZLinq\"")) return;
            config = Regex.Replace(config, "<packages\\s*/>", "<packages>\n</packages>");
            File.WriteAllText(path, config.Replace("</packages>", entry + "</packages>"));
        }

        static string NameList(IEnumerable<string> names)
        {
            string prefix = GreenyPackageSwitcher.Prefix;
            string list = string.Join(", ", names.Select(n => n.StartsWith(prefix) ? n.Substring(prefix.Length) : n).OrderBy(n => n));
            return list.Length > 0 ? list : "none";
        }
    }
}
