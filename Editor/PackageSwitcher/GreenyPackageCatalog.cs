using System;
using System.Collections.Generic;
using System.Linq;

namespace Greeny.EditorTools
{
    public enum GreenyPackageGroup
    {
        /// <summary>Works without the rest of the framework.</summary>
        Tools,
        /// <summary>Installed as one set: Greeny Core's Reflex installer references all of them.</summary>
        Framework,
        /// <summary>Optional, picked one by one.</summary>
        Extra
    }

    public sealed class GreenyPackage
    {
        public string Name { get; }
        public string DisplayName { get; }
        public string Description { get; }
        public GreenyPackageGroup Group { get; }
        /// <summary>Null when the package has no repository, so it can only be installed from the local folder.</summary>
        public string GitUrl { get; }
        /// <summary>An extra that only compiles next to the whole framework.</summary>
        public bool NeedsFramework { get; }

        internal GreenyPackage(string name, string displayName, string description, GreenyPackageGroup group, string repository,
            bool needsFramework = false)
        {
            Name = GreenyPackageSwitcher.Prefix + name;
            DisplayName = displayName;
            Description = description;
            Group = group;
            GitUrl = repository == null ? null : $"https://github.com/JibbeGreen/{repository}.git";
            NeedsFramework = needsFramework || group == GreenyPackageGroup.Framework;
        }
    }

    /// <summary>A git package the Greeny packages use but can't declare (package.json doesn't allow git dependencies).</summary>
    public sealed class ThirdPartyPackage
    {
        public string Name { get; }
        public string Assembly { get; }
        /// <summary>GUID of the package's asmdef. A copy under Assets only counts as installed when it has the same one.</summary>
        public string AsmdefGuid { get; }
        public string Url { get; }
        /// <summary>Also needed when only the Tools packages are installed.</summary>
        public bool UsedByTools { get; }

        internal ThirdPartyPackage(string name, string assembly, string asmdefGuid, string url, bool usedByTools = false)
        {
            Name = name;
            Assembly = assembly;
            AsmdefGuid = asmdefGuid;
            Url = url;
            UsedByTools = usedByTools;
        }
    }

    /// <summary>Every installable package, and what has to be installed together.</summary>
    public static class GreenyPackageCatalog
    {
        public const string EditorTools = GreenyPackageSwitcher.Prefix + "editortools";
        public const string NuGetForUnity = "com.github-glitchenzo.nugetforunity";

        const GreenyPackageGroup Tools = GreenyPackageGroup.Tools;
        const GreenyPackageGroup Framework = GreenyPackageGroup.Framework;
        const GreenyPackageGroup Extra = GreenyPackageGroup.Extra;

        public static readonly IReadOnlyList<GreenyPackage> Packages = new[]
        {
            new GreenyPackage("editortools", "Editor Tools", "Scene switcher, level editor, character designer, build queue, dev console and this window.", Tools, "EditorTools"),
            new GreenyPackage("utils", "Utils", "Extensions, idle animations and Blender-style modifiers.", Tools, "GreenyUtils"),
            new GreenyPackage("patterns", "Programming Patterns", "Event bus, state machine, mediator, commands, SOAP and more.", Tools, "ProgrammingPatterns"),
            new GreenyPackage("stats", "Stats", "Stats and modifiers.", Tools, "GreenyStats"),

            new GreenyPackage("achievements", "Achievements", "ScriptableObject achievements.", Framework, "GreenyAchievements"),
            new GreenyPackage("actors", "Actors", "Pawns, controllers, abilities and possession.", Framework, "ActorSystem"),
            new GreenyPackage("ai", "AI", "GOAP agents, perception and navigation.", Framework, "GreenyAI"),
            new GreenyPackage("audio", "Audio", "Pooled audio and mixer control.", Framework, "GreenyAudio"),
            new GreenyPackage("camera", "Camera", "Cinemachine camera management and shake.", Framework, "Greeny-Camera"),
            new GreenyPackage("combat", "Combat", "Weapons, destruction and blood.", Framework, "GreenyCombat"),
            new GreenyPackage("core", "Core", "Managers, health, pooling, time and the Reflex installers.", Framework, "GreenyCore"),
            new GreenyPackage("gameflow", "Game Flow", "Game states and pausing.", Framework, "GreenyGameFlow"),
            new GreenyPackage("input", "Input", "Input reading and device glyphs.", Framework, "GreenyInput"),
            new GreenyPackage("interaction", "Interaction", "Interactables, prompts and pickups.", Framework, "GreenyInteract"),
            new GreenyPackage("inventory", "Inventory", "Items and inventories.", Framework, "GreenyInventory"),
            new GreenyPackage("localization", "Localization", "Language switching.", Framework, "GreenyLocalization"),
            new GreenyPackage("persistence", "Persistence", "Saving, loading and settings.", Framework, "GreenyPersistence"),
            new GreenyPackage("proui", "Pro UI", "Menus, HUD and UI elements.", Framework, "ProUI"),
            new GreenyPackage("quests", "Quests", "Quests and objectives.", Framework, "GreenyQuests"),
            new GreenyPackage("scenemanagement", "Scene Management", "Bootstrapper, scene groups and the loading screen.", Framework, "GreenySceneManagement"),

            new GreenyPackage("dungeongen", "Dungeon Generation", "Room-based dungeon generation. Needs the full framework.", Extra, "GreenyDungeonGen", needsFramework: true),
            new GreenyPackage("creatorkit", "Creator Kit", "Recording cameras, clean view and capture output.", Extra, null),
        };

        public static readonly IReadOnlyList<ThirdPartyPackage> ThirdParty = new[]
        {
            new ThirdPartyPackage(NuGetForUnity, "NuGetForUnity", "d9149a4e0ef435c45b10905a79471258", "https://github.com/GlitchEnzo/NuGetForUnity.git?path=/src/NuGetForUnity", usedByTools: true),
            new ThirdPartyPackage("com.cysharp.unitask", "UniTask", "f51ebe6a0ceec4240a699833d6309b23", "https://github.com/Cysharp/UniTask.git?path=src/UniTask/Assets/Plugins/UniTask"),
            new ThirdPartyPackage("com.cysharp.zlinq", "ZLinq.Unity", "c71612acbe346a344abbc0dcfdf4f0bd", "https://github.com/Cysharp/ZLinq.git?path=src/ZLinq.Unity/Assets/ZLinq.Unity", usedByTools: true),
            new ThirdPartyPackage("com.eflatun.scenereference", "Eflatun.SceneReference", "caca889fed6088d40b22c2d7e2909c31", "https://github.com/starikcetin/Eflatun.SceneReference.git#5.0.0"),
            new ThirdPartyPackage("com.gitamend.improvedtimers", "ImprovedTimers", "91d419664d8c89c4b8871250445a9bf5", "https://github.com/adammyhre/Unity-Improved-Timers.git"),
            new ThirdPartyPackage("com.gitamend.unityutils", "UnityUtils", "3fdfe6dde2c72ef439fd6cb6d5dca5c8", "https://github.com/adammyhre/Unity-Utils.git", usedByTools: true),
            new ThirdPartyPackage("com.gustavopsantos.reflex", "Reflex", "1530a967b84cfb44dbdd5e8a1989764f", "https://github.com/gustavopsantos/reflex.git?path=/Assets/Reflex/#14.3.1"),
            new ThirdPartyPackage("com.kylewbanks.scenerefattribute", "KBCore.Refs", "33759803a11f4d538227861a78aba30b", "https://github.com/KyleBanks/scene-ref-attribute.git"),
        };

        public static GreenyPackage Find(string name) => Packages.FirstOrDefault(p => p.Name == name);

        public static IEnumerable<string> NamesIn(params GreenyPackageGroup[] groups) =>
            Packages.Where(p => groups.Contains(p.Group)).Select(p => p.Name);

        /// <summary>
        /// The selection plus everything it can't compile without: the whole framework as soon as one of its packages (or
        /// an extra that needs it) is picked. Unknown packages are kept, so new local packages need no catalog entry.
        /// </summary>
        public static HashSet<string> WithRequired(IEnumerable<string> selection)
        {
            var names = new HashSet<string>(selection, StringComparer.Ordinal);
            if (NeedsFramework(names)) names.UnionWith(NamesIn(Tools, Framework));
            return names;
        }

        public static bool NeedsFramework(IEnumerable<string> names) => names.Any(n => Find(n)?.NeedsFramework ?? false);

        public static bool UsesThirdParty(IEnumerable<string> names) =>
            names.Any(n => n != EditorTools && Find(n)?.Group != Extra) || NeedsFramework(names);
    }
}
