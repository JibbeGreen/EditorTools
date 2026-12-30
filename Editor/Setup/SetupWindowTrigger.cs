using System.Linq;
using UnityEditor;
using UnityEditor.PackageManager;
using UnityEngine;

namespace Greeny.EditorTools.Setup
{
    /// <summary>Opens the setup window in a new project, and when a Greeny package is added to an existing one.</summary>
    static class SetupWindowTrigger
    {
        [InitializeOnLoadMethod]
        static void Init()
        {
            if (Application.isBatchMode || AssetDatabase.IsAssetImportWorkerProcess()) return;
            Events.registeredPackages += OnPackagesRegistered;
            if (!SetupPreferences.instance.introduced) EditorApplication.delayCall += Introduce;
        }

        static void Introduce()
        {
            if (!CanOpen) return;
            var preferences = SetupPreferences.instance;
            preferences.introduced = true;
            preferences.Save();
            if (preferences.showWhenAdded && !IsExistingGame) GreenySetupWindow.Open();
        }

        static void OnPackagesRegistered(PackageRegistrationEventArgs args)
        {
            // Packages this window installed itself don't need to announce themselves again.
            var greeny = args.added.Select(p => p.name).Where(n => n.StartsWith("com.greeny.")).ToList();
            bool added = greeny.Count(n => !GreenyPackageInstaller.TakeRequest(n)) > 0;
            if (added && CanOpen && SetupPreferences.instance.showWhenAdded) GreenySetupWindow.Open();
        }

        static bool CanOpen => !EditorApplication.isPlayingOrWillChangePlaymode && !GreenyPackageInstaller.IsInstalling;

        /// <summary>The project already has the core structure, so there is nothing to introduce.</summary>
        static bool IsExistingGame =>
            SetupContext.AssetExists(SetupContext.ResourcesFolder + "/ReflexSettings.asset")
            || AssetDatabase.FindAssets("Bootstrapper t:SceneAsset", new[] { "Assets" }).Length > 0;
    }
}
