using System.IO;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.Build.Profile;

namespace Greeny.Editor.BuildQueue
{
    /// <summary>
    /// Read-only queries about a <see cref="BuildProfile"/> that Unity keeps internal: its build target,
    /// development flag, compression and Player Settings override. Reads the serialized asset, never writes.
    /// </summary>
    public static class BuildProfileInfo
    {
        const string PlayerSettingsOverrideType = "BuildProfilePlayerSettings";
        static readonly Regex BundleVersionLine = new Regex(@"^\s{2}bundleVersion:\s*(.*?)\s*$", RegexOptions.Multiline);

        public static string Guid(BuildProfile profile) =>
            profile ? AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(profile)) : string.Empty;

        public static BuildProfile Load(string guid)
        {
            if (string.IsNullOrEmpty(guid)) return null;
            var path = AssetDatabase.GUIDToAssetPath(guid);
            return string.IsNullOrEmpty(path) ? null : AssetDatabase.LoadAssetAtPath<BuildProfile>(path);
        }

        public static BuildTarget Target(BuildProfile profile)
        {
            var prop = new SerializedObject(profile).FindProperty("m_BuildTarget");
            return prop != null ? (BuildTarget)prop.intValue : BuildTarget.NoTarget;
        }

        public static bool IsDevelopment(BuildProfile profile)
        {
            var prop = new SerializedObject(profile).FindProperty("m_PlatformBuildProfile.m_Development");
            return prop != null && prop.boolValue;
        }

        /// <summary>Compression option name as Unity shows it ("None", "Lz4", "Lz4HC"), or null if the platform has none.</summary>
        public static string Compression(BuildProfile profile)
        {
            var prop = new SerializedObject(profile).FindProperty("m_PlatformBuildProfile.m_CompressionType");
            if (prop == null || prop.propertyType != SerializedPropertyType.Enum) return null;
            var names = prop.enumNames;
            return prop.enumValueIndex >= 0 && prop.enumValueIndex < names.Length ? names[prop.enumValueIndex] : null;
        }

        public static bool HasPlayerSettingsOverride(BuildProfile profile) => PlayerSettingsOverride(profile) != null;

        /// <summary>The version stored in the profile's Player Settings override, or null when it has none.</summary>
        public static string OverrideVersion(BuildProfile profile)
        {
            var settings = PlayerSettingsOverride(profile);
            return settings ? new SerializedObject(settings).FindProperty("bundleVersion")?.stringValue : null;
        }

        static UnityEngine.Object PlayerSettingsOverride(BuildProfile profile)
        {
            if (!profile) return null;
            foreach (var asset in AssetDatabase.LoadAllAssetsAtPath(AssetDatabase.GetAssetPath(profile)))
                if (asset && asset.GetType().Name == PlayerSettingsOverrideType)
                    return asset;
            return null;
        }

        /// <summary>
        /// The global Player Settings version, whatever profile is active. <see cref="PlayerSettings.bundleVersion"/>
        /// returns the active profile's override when it has one, so in that case the project file is read instead.
        /// </summary>
        public static string GlobalVersion()
        {
            var active = BuildProfile.GetActiveBuildProfile();
            if (!active || !HasPlayerSettingsOverride(active))
                return PlayerSettings.bundleVersion;

            const string file = "ProjectSettings/ProjectSettings.asset";
            if (File.Exists(file))
            {
                var match = BundleVersionLine.Match(File.ReadAllText(file));
                if (match.Success) return match.Groups[1].Value;
            }
            return PlayerSettings.bundleVersion;
        }

        public static string PlatformLabel(BuildTarget target) => target switch
        {
            BuildTarget.StandaloneWindows or BuildTarget.StandaloneWindows64 => "Windows",
            BuildTarget.StandaloneLinux64 => "Linux",
            BuildTarget.StandaloneOSX => "macOS",
            _ => target.ToString(),
        };

        public static string ExecutableExtension(BuildTarget target) => target switch
        {
            BuildTarget.StandaloneWindows or BuildTarget.StandaloneWindows64 => ".exe",
            BuildTarget.StandaloneLinux64 => ".x86_64",
            BuildTarget.StandaloneOSX => ".app",
            BuildTarget.Android => ".apk",
            _ => string.Empty,
        };

        /// <summary>Targets whose archives need Unix permissions (executable bit) stored in the zip.</summary>
        public static bool UsesUnixPermissions(BuildTarget target) =>
            target == BuildTarget.StandaloneLinux64 || target == BuildTarget.StandaloneOSX;
    }
}
