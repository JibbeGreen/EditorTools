using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.PackageManager.UI;
using PackageInfo = UnityEditor.PackageManager.PackageInfo;

namespace Greeny.EditorTools.Setup.GameStructure
{
    /// <summary>Imports the package samples the core structure is built from: managers, installers, menus and GOAP assets.</summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public sealed class SamplesStep : ISetupStep
    {
        public const string StepId = "samples";

        static readonly (string package, string folder)[] Needed =
        {
            ("com.greeny.achievements", "Manager"),
            ("com.greeny.actors", "Managers"),
            ("com.greeny.actors", "Camera"),
            ("com.greeny.ai", "Managers"),
            ("com.greeny.ai", "GOAP"),
            ("com.greeny.audio", "AudioPool"),
            ("com.greeny.audio", "Mixers"),
            ("com.greeny.audio", "Managers"),
            ("com.greeny.combat", "Managers"),
            ("com.greeny.core", "Managers"),
            ("com.greeny.core", "ProjectInstaller"),
            ("com.greeny.gameflow", "Managers"),
            ("com.greeny.interaction", "Managers"),
            ("com.greeny.interaction", "InteractableUI"),
            ("com.greeny.localization", "Managers"),
            ("com.greeny.persistence", "Managers"),
            ("com.greeny.persistence", "SettingsPrefabs"),
            ("com.greeny.proui", "Managers"),
            ("com.greeny.proui", "UIElementsPro"),
            ("com.greeny.proui", "PauseMenu"),
            ("com.greeny.proui", "SettingsMenu"),
            ("com.greeny.proui", "GameHUD"),
            ("com.greeny.quests", "Managers"),
            ("com.greeny.scenemanagement", "Managers"),
        };

        public string Id => StepId;
        public string Title => "Package samples";
        public string Description => "Imports the manager, installer and menu prefabs from the packages into Assets/Samples. Samples already in the project are left alone.";
        public int Order => 200;
        public IReadOnlyList<string> DependsOn => new[] { TextMeshProStep.StepId };

        public SetupStepState GetState(SetupContext context)
        {
            int present = Needed.Count(n => IsPresent(n.package, n.folder));
            if (present == 0) return SetupStepState.Missing;
            return present == Needed.Length ? SetupStepState.Done : SetupStepState.Partial;
        }

        public void Run(SetupContext context)
        {
            foreach (var (package, folder) in Needed.Where(n => !IsPresent(n.package, n.folder)))
            {
                var info = PackageInfo.FindForPackageName(package)
                    ?? throw new InvalidOperationException($"{package} isn't installed.");
                string path = Path.GetFullPath(SampleFolder(info, folder));
                var sample = Sample.FindByPackage(package, info.version).Where(s => Path.GetFullPath(s.resolvedPath) == path).ToList();
                if (sample.Count == 0) throw new InvalidOperationException($"{package} has no sample in Samples~/{folder}.");
                if (!sample[0].Import()) throw new InvalidOperationException($"Couldn't import '{sample[0].displayName}' of {package}.");
            }
            AssetDatabase.Refresh();
        }

        static string SampleFolder(PackageInfo info, string folder) => Path.Combine(info.resolvedPath, "Samples~", folder);

        // By GUID, so samples imported by an older version or moved elsewhere count too. A second copy would get new GUIDs.
        static bool IsPresent(string package, string folder)
        {
            var info = PackageInfo.FindForPackageName(package);
            string path = info == null ? null : SampleFolder(info, folder);
            if (path == null || !Directory.Exists(path)) return false;
            return Directory.EnumerateFiles(path, "*.meta", SearchOption.AllDirectories)
                .Where(m => !Directory.Exists(m.Substring(0, m.Length - ".meta".Length)))
                .Any(m => AssetWiring.PathOfMeta(m)?.StartsWith("Assets/") ?? false);
        }
    }
}
