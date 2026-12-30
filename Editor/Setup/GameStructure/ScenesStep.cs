using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;

namespace Greeny.EditorTools.Setup.GameStructure
{
    /// <summary>Creates the core scenes, still empty, and puts them in the build with the Bootstrapper first.</summary>
    public sealed class ScenesStep : ISetupStep
    {
        public const string StepId = "scenes";

        public string Id => StepId;
        public string Title => "Scenes";
        public string Description => "Bootstrapper, MainMenu, Gameplay, UI and Level01, added to the build with the Bootstrapper first.";
        public int Order => 300;
        public IReadOnlyList<string> DependsOn => new[] { FoldersStep.StepId };

        static List<string> MissingScenes => CoreScenes.All.Where(s => !SetupContext.AssetExists(CoreScenes.PathOf(s))).ToList();

        public SetupStepState GetState(SetupContext context)
        {
            int missing = MissingScenes.Count;
            if (missing == 0) return SetupStepState.Done;
            return missing == CoreScenes.All.Count ? SetupStepState.Missing : SetupStepState.Partial;
        }

        public void Run(SetupContext context)
        {
            // Only scenes made here are added to the build: the rest of the list is the project's own.
            var created = MissingScenes;
            foreach (string name in created)
            {
                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                EditorSceneManager.SaveScene(scene, CoreScenes.PathOf(name));
            }

            var build = EditorBuildSettings.scenes.ToList();
            foreach (string name in created)
            {
                string path = CoreScenes.PathOf(name);
                build.RemoveAll(s => s.path == path);
                var entry = new EditorBuildSettingsScene(path, true);
                if (name == CoreScenes.Bootstrapper) build.Insert(0, entry);
                else build.Add(entry);
            }
            EditorBuildSettings.scenes = build.ToArray();
        }
    }
}
