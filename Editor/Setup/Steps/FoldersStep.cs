using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;

namespace Greeny.EditorTools.Setup
{
    /// <summary>The project folders: one folder per feature, with its prefabs and art next to each other.</summary>
    public sealed class FoldersStep : ISetupStep
    {
        public const string StepId = "folders";

        static readonly string[] Features = { "Actors", "Audio", "Camera", "Core", "Events", "FX", "Interaction", "Levels", "UI", "Shared" };
        static readonly string[] Data = { "Achievements", "Items", "Quests", "SceneGroups", "Settings" };

        public string Id => StepId;
        public string Title => "Folders";
        public string Description => "One folder per feature in the game's own folder, plus Data, Scenes and Resources. Prefabs and art live together in their feature's folder.";
        public int Order => 100;
        public IReadOnlyList<string> DependsOn => Array.Empty<string>();

        static IEnumerable<string> Folders(SetupContext context) =>
            Features.Select(f => $"{context.GameFolder}/{f}")
                .Concat(Data.Select(d => $"{SetupContext.DataFolder}/{d}"))
                .Append(SetupContext.ScenesFolder)
                .Append(SetupContext.ResourcesFolder);

        public SetupStepState GetState(SetupContext context)
        {
            int existing = Folders(context).Count(AssetDatabase.IsValidFolder);
            if (existing == 0) return SetupStepState.Missing;
            return existing == Folders(context).Count() ? SetupStepState.Done : SetupStepState.Partial;
        }

        public void Run(SetupContext context)
        {
            foreach (string folder in Folders(context)) SetupContext.EnsureFolder(folder);
        }
    }
}
