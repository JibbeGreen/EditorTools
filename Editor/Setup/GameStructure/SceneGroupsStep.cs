using System;
using System.Collections.Generic;
using System.Linq;
using Eflatun.SceneReference;
using Greeny.Core;
using Greeny.SceneManagement;
using UnityEditor;
using UnityEngine;

namespace Greeny.EditorTools.Setup.GameStructure
{
    /// <summary>Scene groups for the main menu and the first level. The package's own samples point at another project's scenes.</summary>
    public sealed class SceneGroupsStep : ISetupStep
    {
        public const string StepId = "scenegroups";
        const string Folder = SetupContext.DataFolder + "/SceneGroups";

        public string Id => StepId;
        public string Title => "Scene groups";
        public string Description => "SG_MainMenu, loaded by the Bootstrapper, and SG_Level01 (Gameplay, UI and Level01), loaded by the Play button.";
        public int Order => 400;
        public IReadOnlyList<string> DependsOn => new[] { ScenesStep.StepId };

        /// <summary>In the order the scene loader needs: index 0 loads at startup, index 1 starts the game.</summary>
        internal static SceneGroupConfig[] Load() =>
            new[] { "SG_MainMenu", "SG_Level01" }.Select(n => AssetDatabase.LoadAssetAtPath<SceneGroupConfig>(PathOf(n))).ToArray();

        static string PathOf(string name) => $"{Folder}/{name}.asset";

        public SetupStepState GetState(SetupContext context)
        {
            int missing = Load().Count(g => g == null);
            return missing == 0 ? SetupStepState.Done : missing == 1 ? SetupStepState.Partial : SetupStepState.Missing;
        }

        public void Run(SetupContext context)
        {
            SetupContext.EnsureFolder(Folder);
            Create("SG_MainMenu", "Main Menu", GameState.mainMenu,
                (CoreScenes.Bootstrapper, SceneType.ActiveScene), (CoreScenes.MainMenu, SceneType.MainMenu));
            Create("SG_Level01", "Level01", GameState.gamePlay,
                (CoreScenes.Gameplay, SceneType.ActiveScene), (CoreScenes.Level01, SceneType.Environment), (CoreScenes.UI, SceneType.UserInterface));
        }

        static void Create(string assetName, string groupName, GameState state, params (string scene, SceneType type)[] scenes)
        {
            if (SetupContext.AssetExists(PathOf(assetName))) return;

            var config = ScriptableObject.CreateInstance<SceneGroupConfig>();
            config.GameState = state;
            config.Group = new SceneGroup
            {
                GroupName = groupName,
                Scenes = scenes.Select(s => new SceneData { Reference = Reference(s.scene), SceneType = s.type }).ToList()
            };
            AssetDatabase.CreateAsset(config, PathOf(assetName));
        }

        static SceneReference Reference(string scene)
        {
            var asset = AssetDatabase.LoadAssetAtPath<SceneAsset>(CoreScenes.PathOf(scene));
            return asset != null ? new SceneReference(asset) : throw new InvalidOperationException($"{CoreScenes.PathOf(scene)} is missing.");
        }
    }
}
