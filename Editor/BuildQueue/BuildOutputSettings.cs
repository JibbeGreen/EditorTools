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
    /// Build profile component (stored inside the profile asset, edited in the Build Queue window) that says where a
    /// profile's build goes and how it is packaged. Profiles without one use the field defaults.
    /// Tokens in <see cref="nameTemplate"/> and <see cref="executableName"/>: {product}, {version}, {platform}, {target}.
    /// </summary>
    public sealed class BuildOutputSettings : ScriptableObject
    {
        public const string DefaultOutputRoot = "Builds";
        public const string DefaultNameTemplate = "{product}_v{version}_{platform}";
        public const string DefaultExecutableName = "{product}";
        public static readonly string[] DefaultExcludePatterns = { "*DoNotShip*", "*DontShip*" };

        [Tooltip("Folder the platform folders go in. Project-relative or absolute.")]
        public string outputRoot = DefaultOutputRoot;

        [Tooltip("Platform folder and {platform} token. Empty = derived from the build target (Windows, Linux, macOS).")]
        public string platformLabel = string.Empty;

        [Tooltip("Name of the build folder and the zip. Tokens: {product}, {version}, {platform}, {target}.")]
        public string nameTemplate = DefaultNameTemplate;

        [Tooltip("Executable file name without extension. Tokens: {product}, {version}, {platform}, {target}.")]
        public string executableName = DefaultExecutableName;

        [Tooltip("Zip the build after it succeeds.")]
        public bool createArchive = true;

        [Tooltip("Keep the unzipped build folder next to the zip.")]
        public bool keepRawFolder = true;

        [Tooltip("Top-level folders of the build left out of the zip (wildcards * and ?).")]
        public List<string> excludeFolderPatterns = new List<string>(DefaultExcludePatterns);

        // No [BuildProfileSettingsProvider] on purpose: Unity 6.7 only accepts providers from Unity-registry packages.
        // It ignores ones from Assets code and warns "Unsupported package registry type" for local/git packages.
        // The component itself works on any profile; the Build Queue window adds and edits it.

        /// <summary>The profile's component, or null when it has none.</summary>
        public static BuildOutputSettings For(BuildProfile profile)
        {
            if (!profile) return null;
            try { return profile.GetComponent<BuildOutputSettings>(); }
            catch (Exception) { return null; }
        }

        /// <summary>Adds a component with default values to the profile and saves it. Returns the existing one if present.</summary>
        public static BuildOutputSettings AddTo(BuildProfile profile, string label = null)
        {
            var existing = For(profile);
            if (existing) return existing;

            var settings = CreateInstance<BuildOutputSettings>();
            settings.name = nameof(BuildOutputSettings);
            settings.platformLabel = label ?? string.Empty;
            profile.AddComponent(settings);
            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssetIfDirty(profile);
            return For(profile);
        }

        /// <summary>Paths for a profile's build at <paramref name="version"/>, using the profile's component or the defaults.</summary>
        public static ResolvedBuildOutput Resolve(BuildProfile profile, string version)
        {
            var settings = For(profile);
            var target = BuildProfileInfo.Target(profile);

            var label = Fallback(settings ? settings.platformLabel : null, BuildProfileInfo.PlatformLabel(target));
            var product = (PlayerSettings.productName ?? "Game").Trim().Replace(' ', '-');
            string Expand(string template) => SanitizeFileName(template
                .Replace("{product}", product)
                .Replace("{version}", version ?? "0")
                .Replace("{platform}", label)
                .Replace("{target}", target.ToString()));

            var root = Fallback(settings ? settings.outputRoot : null, DefaultOutputRoot);
            var rootFull = Path.GetFullPath(Path.IsPathRooted(root) ? root : Path.Combine(ProjectFolder, root));
            var name = Expand(Fallback(settings ? settings.nameTemplate : null, DefaultNameTemplate));
            var exe = Expand(Fallback(settings ? settings.executableName : null, DefaultExecutableName));
            var platformFolder = Path.Combine(rootFull, SanitizeFileName(label));
            var buildFolder = Path.Combine(platformFolder, name);

            return new ResolvedBuildOutput
            {
                Target = target,
                PlatformLabel = label,
                Name = name,
                OutputRoot = rootFull,
                PlatformFolder = platformFolder,
                BuildFolder = buildFolder,
                ExecutablePath = Path.Combine(buildFolder, exe + BuildProfileInfo.ExecutableExtension(target)),
                ArchivePath = Path.Combine(platformFolder, name + ".zip"),
                CreateArchive = !settings || settings.createArchive,
                KeepRawFolder = !settings || settings.keepRawFolder,
                ExcludeFolderPatterns = settings && settings.excludeFolderPatterns != null
                    ? settings.excludeFolderPatterns.Where(p => !string.IsNullOrWhiteSpace(p)).ToArray()
                    : DefaultExcludePatterns,
            };
        }

        static string ProjectFolder => Path.GetDirectoryName(Application.dataPath);

        static string Fallback(string value, string fallback) => string.IsNullOrWhiteSpace(value) ? fallback : value.Trim();

        static string SanitizeFileName(string value)
        {
            foreach (var c in Path.GetInvalidFileNameChars()) value = value.Replace(c, '_');
            return value;
        }
    }

    /// <summary>Absolute paths and packaging options for one profile's build.</summary>
    public sealed class ResolvedBuildOutput
    {
        public BuildTarget Target;
        public string PlatformLabel;
        /// <summary>Name of the build folder, the zip and the folder inside the zip.</summary>
        public string Name;
        public string OutputRoot;
        public string PlatformFolder;
        public string BuildFolder;
        public string ExecutablePath;
        public string ArchivePath;
        public bool CreateArchive;
        public bool KeepRawFolder;
        public IReadOnlyList<string> ExcludeFolderPatterns;

        /// <summary>True when <paramref name="path"/> lies strictly inside the output root (safe to delete).</summary>
        public bool IsInsideOutputRoot(string path)
        {
            var root = OutputRoot.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            var full = Path.GetFullPath(path);
            return full.Length > root.Length && full.StartsWith(root, StringComparison.OrdinalIgnoreCase);
        }
    }
}
