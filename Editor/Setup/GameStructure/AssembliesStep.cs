using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;

namespace Greeny.EditorTools.Setup.GameStructure
{
    /// <summary>
    /// The game's first assembly, for events that features share. Features get their own assemblies as they are made;
    /// they reference this one instead of each other. Last, because it makes Unity recompile.
    /// </summary>
    public sealed class AssembliesStep : ISetupStep
    {
        public string Id => "assemblies";
        public string Title => "Events assembly";
        public string Description => "An assembly for events shared between features, so they don't need to reference each other.";
        public int Order => 900;
        public IReadOnlyList<string> DependsOn => new[] { FoldersStep.StepId };

        static string Folder(SetupContext context) => context.GameFolder + "/Events";

        public SetupStepState GetState(SetupContext context) =>
            AssetDatabase.IsValidFolder(Folder(context)) && AssetDatabase.FindAssets("t:AssemblyDefinitionAsset", new[] { Folder(context) }).Any()
                ? SetupStepState.Done
                : SetupStepState.Missing;

        public void Run(SetupContext context)
        {
            string name = context.Prefix + ".Events";
            string script = $"{Folder(context)}/GameEvents.cs";
            if (!File.Exists(script)) File.WriteAllText(script, Script(name));
            File.WriteAllText($"{Folder(context)}/{name}.asmdef", Definition(name));
            AssetDatabase.Refresh();
        }

        static string Script(string name) => string.Join("\n",
            "using Patterns;",
            "",
            $"namespace {name}",
            "{",
            "    // Events shared between features. Raise with EventBus<LevelStartedEvent>.Raise(...),",
            "    // listen with an EventBinding<LevelStartedEvent>.",
            "    public struct LevelStartedEvent : IEvent",
            "    {",
            "        public string Level;",
            "    }",
            "}",
            "");

        static string Definition(string name) => string.Join("\n",
            "{",
            $"    \"name\": \"{name}\",",
            $"    \"rootNamespace\": \"{name}\",",
            "    \"references\": [",
            "        \"Patterns.EventBus\"",
            "    ],",
            "    \"autoReferenced\": true",
            "}",
            "");
    }
}
