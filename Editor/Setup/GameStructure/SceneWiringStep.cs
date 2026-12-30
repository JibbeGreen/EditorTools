using System;
using System.Collections.Generic;
using System.Linq;
using Greeny.Actors;
using Greeny.Actors.Abilities;
using Greeny.AI.Agents;
using Greeny.AI.GOAP;
using Greeny.CameraSystem;
using Greeny.ProUI;
using Greeny.ProUI.GameMenus;
using Greeny.SceneManagement;
using Reflex.Core;
using ReflexProjectInstaller;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Greeny.EditorTools.Setup.GameStructure
{
    /// <summary>
    /// Fills the core scenes: a Reflex scope in each, the gameplay managers and their installer, the in-game menus, and a
    /// main menu that starts the first level. Adds what a scene doesn't have; never touches what it does have.
    /// </summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public sealed class SceneWiringStep : ISetupStep
    {
        public const string StepId = "scenewiring";

        // The script that shows a scene was wired before, and what wires it.
        static readonly (string scene, Type marker, Action<Scene> wire)[] Scenes =
        {
            (CoreScenes.Bootstrapper, typeof(BootstrapperEntryPoint), WireBootstrapper),
            (CoreScenes.MainMenu, typeof(ContainerScope), WireMainMenu),
            (CoreScenes.Gameplay, typeof(GameplayInstaller), WireGameplay),
            (CoreScenes.UI, typeof(UIInstaller), WireUI),
            (CoreScenes.Level01, typeof(ContainerScope), WireLevel),
        };

        public string Id => StepId;
        public string Title => "Scene contents";
        public string Description => "A Reflex scope in every scene, gameplay managers and camera, in-game menus, and a main menu with a Play button.";
        public int Order => 600;
        public IReadOnlyList<string> DependsOn => new[] { LocalizationStep.StepId, SamplesStep.StepId, ScenesStep.StepId, DependencyInjectionStep.StepId };

        static bool IsWired((string scene, Type marker, Action<Scene> wire) entry) =>
            AssetWiring.SceneUses(CoreScenes.PathOf(entry.scene), entry.marker);

        public SetupStepState GetState(SetupContext context)
        {
            int wired = Scenes.Count(IsWired);
            if (wired == 0) return SetupStepState.Missing;
            return wired == Scenes.Length ? SetupStepState.Done : SetupStepState.Partial;
        }

        public void Run(SetupContext context)
        {
            foreach (var entry in Scenes.Where(e => !IsWired(e)))
            {
                var scene = EditorSceneManager.OpenScene(CoreScenes.PathOf(entry.scene), OpenSceneMode.Single);
                entry.wire(scene);
                EditorSceneManager.MarkSceneDirty(scene);
                if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException($"Couldn't save {scene.path}.");
            }
        }

        // ------------------------------------------------------------ Scenes

        static void WireBootstrapper(Scene scene)
        {
            Scope(scene);
            var bootstrapper = Object<Bootstrapper>(scene, "Bootstrapper");
            if (Find<BootstrapperEntryPoint>(scene) == null) bootstrapper.gameObject.AddComponent<BootstrapperEntryPoint>();
        }

        static void WireMainMenu(Scene scene)
        {
            Scope(scene);
            if (Find<Camera>(scene) == null)
            {
                var camera = Object<Camera>(scene, "Main Camera");
                camera.gameObject.tag = "MainCamera";
                camera.gameObject.AddComponent<AudioListener>();
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(0.06f, 0.06f, 0.08f);
            }
            EnsureEventSystem(scene);
            if (Find<MainMenuUI>(scene) != null) return;

            var menu = Object<Canvas>(scene, "Main Menu").gameObject;
            menu.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = menu.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;
            menu.AddComponent<GraphicRaycaster>();

            var title = new GameObject("Title", typeof(RectTransform)).AddComponent<TextMeshProUGUI>();
            title.transform.SetParent(menu.transform, false);
            title.text = PlayerSettings.productName;
            title.fontSize = 96;
            title.alignment = TextAlignmentOptions.Center;
            title.rectTransform.anchoredPosition = new Vector2(0, 200);
            title.rectTransform.sizeDelta = new Vector2(1600, 160);

            var prefab = AssetWiring.LoadSamplePrefab("com.greeny.proui", "UIElementsPro/ButtonPro.prefab");
            var button = (GameObject)PrefabUtility.InstantiatePrefab(prefab, menu.transform);
            button.name = "Play Button";
            SampleRepair.Apply(button);
            ((RectTransform)button.transform).anchoredPosition = Vector2.zero;
            foreach (var label in button.GetComponentsInChildren<TextMeshProUGUI>(true)) label.text = "Play";

            AssetWiring.Assign(menu.AddComponent<MainMenuUI>(), "_playGameButton", button.GetComponent<ButtonPro>());
        }

        static void WireGameplay(Scene scene)
        {
            var scope = Scope(scene);
            if (Find<Camera>(scene) == null) Place(scene, "com.greeny.actors", "Camera/CameraHolder.prefab");

            // Everything is found or made before the installer is added: the installer marks the scene as wired.
            var references = new (string field, Component value)[]
            {
                ("cameraManager", Prefab<CameraManager>(scene, "com.greeny.actors", "Managers/CameraManager.prefab")),
                ("cameraShakeManager", Prefab<CameraShakeManager>(scene, "com.greeny.combat", "Managers/CameraShakeManager.prefab")),
                ("hostManager", Prefab<HostManager>(scene, "com.greeny.actors", "Managers/HostManager.prefab")),
                ("agentManager", Prefab<AgentManager>(scene, "com.greeny.ai", "Managers/AgentManager.prefab")),
                ("actorFacade", Prefab<ActorFacade>(scene, "com.greeny.actors", "Managers/ActorFacade.prefab")),
                ("goapFactory", Prefab<GoapFactory>(scene, "com.greeny.ai", "GOAP/GoapFactory.prefab")),
                ("actorMediator", Object<ActorMediator>(scene, "ActorMediator")),
                ("agentMediator", Object<AgentMediator>(scene, "AgentMediator")),
                ("abilityFactory", Object<AbilitySystemFactory>(scene, "AbilityFactory")),
            };
            var installer = scope.gameObject.AddComponent<GameplayInstaller>();
            foreach (var (field, value) in references) AssetWiring.Assign(installer, field, value);
        }

        static void WireUI(Scene scene)
        {
            var scope = Scope(scene);
            var menus = Prefab<MenuManager>(scene, "com.greeny.proui", "Managers/MenuManager.prefab");
            if (Find<PauseMenu>(scene) == null) Place(scene, "com.greeny.proui", "GameHUD/MenuCanvases.prefab");
            EnsureEventSystem(scene);
            AssetWiring.Assign(scope.gameObject.AddComponent<UIInstaller>(), "menuManager", menus);
        }

        static void WireLevel(Scene scene)
        {
            Scope(scene);
            if (Find<Light>(scene) == null)
            {
                var light = Object<Light>(scene, "Directional Light");
                light.type = LightType.Directional;
                light.shadows = LightShadows.Soft;
                light.transform.rotation = Quaternion.Euler(50, -30, 0);
            }
            if (Find<Renderer>(scene) == null)
            {
                var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
                ground.name = "Ground";
                ground.transform.localScale = new Vector3(5, 1, 5);
                SceneManager.MoveGameObjectToScene(ground, scene);
            }
        }

        // ------------------------------------------------------------ Helpers

        /// <summary>The scene's Reflex scope; every scene may only have one.</summary>
        static ContainerScope Scope(Scene scene) =>
            Prefab<ContainerScope>(scene, "com.greeny.core", "ProjectInstaller/DependencyInjector [Scene].prefab");

        static void EnsureEventSystem(Scene scene)
        {
            if (Find<EventSystem>(scene) != null) return;
            Object<EventSystem>(scene, "EventSystem").gameObject.AddComponent<InputSystemUIInputModule>();
        }

        static T Find<T>(Scene scene) where T : Component =>
            scene.GetRootGameObjects().Select(g => g.GetComponentInChildren<T>(true)).FirstOrDefault(c => c != null);

        /// <summary>The scene's component, or one on a new object.</summary>
        static T Object<T>(Scene scene, string name) where T : Component
        {
            var existing = Find<T>(scene);
            if (existing != null) return existing;
            var gameObject = new GameObject(name);
            SceneManager.MoveGameObjectToScene(gameObject, scene);
            return gameObject.AddComponent<T>();
        }

        /// <summary>The scene's component, or one from a new instance of the sample prefab.</summary>
        static T Prefab<T>(Scene scene, string package, string file) where T : Component
        {
            var existing = Find<T>(scene);
            if (existing != null) return existing;
            var component = Place(scene, package, file).GetComponentInChildren<T>(true);
            return component != null ? component : throw new InvalidOperationException($"{file} has no {typeof(T).Name}.");
        }

        static GameObject Place(Scene scene, string package, string file)
        {
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(AssetWiring.LoadSamplePrefab(package, file), scene);
            SampleRepair.Apply(instance);
            return instance;
        }
    }
}
