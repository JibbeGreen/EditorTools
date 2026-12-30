using System;
using System.Collections.Generic;
using System.Linq;
using Greeny.Achievements;
using Greeny.Interaction;
using Greeny.SceneManagement;
using Reflex.Core;
using ReflexProjectInstaller;
using UnityEditor;
using UnityEngine;

namespace Greeny.EditorTools.Setup.GameStructure
{
    /// <summary>
    /// Reflex: the global installer with the game-wide managers, the scene loader with this project's scene groups, and
    /// the ReflexSettings asset that makes the installer the root scope.
    /// </summary>
    public sealed class DependencyInjectionStep : ISetupStep
    {
        public const string StepId = "injection";
        const string SettingsPath = SetupContext.ResourcesFolder + "/ReflexSettings.asset";
        const string RootScopes = "<RootScopes>k__BackingField";

        public string Id => StepId;
        public string Title => "Dependency injection";
        public string Description => "The Reflex root scope with all game-wide managers, and a scene loader that knows your scene groups. Made as prefab variants, so the samples stay untouched.";
        public int Order => 500;
        public IReadOnlyList<string> DependsOn => new[] { FoldersStep.StepId, SamplesStep.StepId, SceneGroupsStep.StepId };

        static string LoaderPath(SetupContext context) => context.GameFolder + "/Core/SceneLoader.prefab";
        static string InjectorPath(SetupContext context) => context.GameFolder + "/Core/DependencyInjector [Global].prefab";

        public SetupStepState GetState(SetupContext context)
        {
            // Any root scope counts: the project may have set up its own.
            var settings = AssetDatabase.LoadMainAssetAtPath(SettingsPath);
            if (settings == null) return SetupStepState.Missing;
            using var serialized = new SerializedObject(settings);
            var scopes = serialized.FindProperty(RootScopes);
            bool hasScope = scopes != null && Enumerable.Range(0, scopes.arraySize).Any(i => scopes.GetArrayElementAtIndex(i).objectReferenceValue != null);
            return hasScope ? SetupStepState.Done : SetupStepState.Partial;
        }

        public void Run(SetupContext context)
        {
            SetupContext.EnsureFolder(context.GameFolder + "/Core");
            var loader = LoadOrCreate(LoaderPath(context), CreateLoader);
            var injector = LoadOrCreate(InjectorPath(context), path => CreateInjector(path, loader.GetComponent<SceneLoader>()));

            var settings = AssetDatabase.LoadMainAssetAtPath(SettingsPath) as ScriptableObject;
            if (settings == null)
            {
                // Internal in Reflex, which only offers it through its Create menu.
                var type = typeof(ContainerScope).Assembly.GetType("Reflex.Configuration.ReflexSettings", throwOnError: true);
                settings = ScriptableObject.CreateInstance(type);
                SetupContext.EnsureFolder(SetupContext.ResourcesFolder);
                AssetDatabase.CreateAsset(settings, SettingsPath);
            }
            AssetWiring.AssignArray(settings, RootScopes, injector.GetComponent<ContainerScope>());
            AssetDatabase.SaveAssets();
        }

        static GameObject LoadOrCreate(string path, Func<string, GameObject> create)
        {
            var existing = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            return existing != null ? existing : create(path);
        }

        static GameObject CreateLoader(string path) =>
            AssetWiring.CreateVariant(AssetWiring.LoadSamplePrefab("com.greeny.scenemanagement", "Managers/SceneLoader.prefab"), path, instance =>
                SetUpLoader(instance.GetComponent<SceneLoader>()));

        static void SetUpLoader(SceneLoader loader)
        {
            var groups = SceneGroupsStep.Load();
            if (groups.Any(g => g == null)) throw new InvalidOperationException("The scene groups are missing.");
            AssetWiring.AssignArray(loader, "sceneGroupConfigs", groups);
            SampleRepair.FillBackgrounds(loader.gameObject, new Color(0.06f, 0.06f, 0.08f));
        }

        static GameObject CreateInjector(string path, SceneLoader loader) =>
            AssetWiring.CreateVariant(AssetWiring.LoadSamplePrefab("com.greeny.core", "ProjectInstaller/DependencyInjector [Global].prefab"), path, instance =>
            {
                var installer = instance.GetComponent<ProjectInstaller>();
                AssetWiring.Assign(installer, "sceneLoader", loader);
                AssetWiring.Assign(installer, "interactableManager",
                    AssetWiring.LoadSamplePrefab("com.greeny.interaction", "Managers/InteractableManager.prefab").GetComponent<InteractableManager>());

                // Not used (the field above points at the variant), but it would keep references to another game.
                foreach (var nested in instance.GetComponentsInChildren<SceneLoader>(true)) SetUpLoader(nested);

                // The sample lists another game's achievements.
                foreach (var manager in instance.GetComponentsInChildren<AchievementManager>(true))
                    AssetWiring.AssignArray(manager, "achievements");
            });
    }
}
