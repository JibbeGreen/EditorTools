# Greeny Editor Tools

Editor-only tools by Greeny. Nothing in this package ends up in a build.

| Assembly | Contents |
| --- | --- |
| `Greeny.EditorTools.SceneSwitcher` | Scene dropdown in the main toolbar. Lists the build scenes; other assemblies add sections to it. |
| `Greeny.EditorTools.SceneGroups` | Adds every `SceneGroupConfig` to the dropdown. Only compiled when `com.greeny.scenemanagement` is installed. |
| `SceneSwitcher.PlayTest` | Play mode straight into a scene group or the latest save. Needs `com.greeny.scenemanagement` and `com.greeny.persistence`. |
| `Greeny.EditorTools.TimeScale` | Game speed slider and presets in the main toolbar. |
| `Greeny.EditorTools.LockInspector` | Edit > Toggle Inspector Lock (Ctrl/Cmd+L). |
| `Greeny.EditorTools.DevConsole` | In-game developer console (F1 in play mode). Compiled only in the editor (`UNITY_EDITOR` define constraint). |
| `Greeny.EditorTools.LevelEditor` | Scene view level editor for modular pieces (**Tools/Greeny/Level Editor**), with a dockable palette window (Window/Greeny/Level Editor Palette) and optional window layout switching. Needs `com.greeny.utils`; set up with a Level Editor Profile asset. |
| `Greeny.EditorTools.PhysicsPlacement` | Drag objects with collisions (props get shoved) or drop them under gravity, using a stepped simulation in a preview scene. **Physics Placement** tool, **G** drops the selection. Shared with the Level Editor's Physics toggle. |
| `Greeny.EditorTools.MindDesigner` | Editor for GOAP domains (**Tools/Greeny/Mind Designer**): a ladder of goals with a what-if simulator, a live view and a health check. Needs `com.greeny.ai` and `com.greeny.actors`. |
| `Greeny.EditorTools.BuildQueue` | Builds a queue of build profiles one after another and zips each build (**Tools/Greeny/Build/Build Queue**). |
| `Greeny.EditorTools.PackageSwitcher` | Installs Greeny packages with the third-party packages they need, and switches them between local and git sources (**Tools/Greeny Packages**). |
| `Greeny.EditorTools.Setup` | Setup window (**Tools/Greeny/Setup**): package presets, requirements and project setup steps. Compiles without any other Greeny package. |
| `Greeny.EditorTools.Setup.GameStructure` | The setup steps that build scenes, dependency injection and menus. Only compiled when the full framework is installed. |

## Installation

Add this git repository URL to your Unity project's Packages/manifest.json:

```json
"dependencies": {
    "com.greeny.editortools": "https://github.com/JibbeGreen/EditorTools.git"
}
```

Then open **Tools/Greeny/Setup** to add the other packages. In a new project the window opens by itself.

Add this package first. Most other Greeny packages depend on each other, and Unity can't resolve those dependencies from git; the setup window adds them together.

## Setup window

**Tools/Greeny/Setup**, or **Greeny Setup** in the main toolbar. It opens by itself the first time a project loads this package (unless the project already has a Bootstrapper scene or ReflexSettings) and whenever a `com.greeny.*` package is added. Switch that off with **Show when Greeny packages are added** (per user, per project).

### Packages

Pick a preset, tick extras and press **Install**. A dialog lists the changes first. Packages already in the manifest are left alone.

| Preset | Installs |
| --- | --- |
| Full framework | Every package the Reflex installers in Greeny Core reference. They only compile as one set |
| Tools only | Editor Tools, Utils, Programming Patterns and Stats |

* Extras: Dungeon Generation (adds the full framework) and Creator Kit (local folder only). Packages in the local folder that the catalog doesn't know are listed as extras too.
* Source: git, or the local folder when it exists. The default follows the Greeny packages already in the manifest.
* The third-party packages a preset needs are installed too. When ZLinq's NuGet DLL is missing, NuGetForUnity goes first and the rest follows after the reload.
* A third-party copy under `Assets` that clashes with its package is moved to the recycle bin. The window lists these folders first.

### Requirements

DOTween (every preset), DOTween's ASMDEF and Odin Inspector (full framework) come from the Asset Store. Import them before the packages: Unity can't reload assemblies while there are compile errors.

### Project Setup

Set the game's name and assembly prefix, tick steps and press **Run setup**. Steps only add what is missing, so running them again is safe; steps that others depend on are run too. The steps after *Folders* need the full framework.

| Step | Adds |
| --- | --- |
| TextMesh Pro resources | Default font, shaders and settings |
| Folders | A folder per feature in `Assets/<Game>`, plus `Assets/Data`, `Scenes` and `Resources` |
| Localization | Localization settings with an English locale |
| Package samples | The manager, installer and menu prefabs, in `Assets/Samples` |
| Scenes | Bootstrapper, MainMenu, Gameplay, UI and Level01, in the build with the Bootstrapper first |
| Scene groups | `SG_MainMenu` and `SG_Level01` |
| Dependency injection | Variants of the scene loader and global installer in `Assets/<Game>/Core`, and `Resources/ReflexSettings` |
| Scene contents | A Reflex scope in every scene, gameplay managers, camera, in-game menus and a main menu with a Play button |
| Events assembly | `<Prefix>.Events`, for events shared between features |

It doesn't add a player character: place yours in the Gameplay scene.

Add your own step by implementing `ISetupStep` in any Editor assembly that references `Greeny.EditorTools.Setup`, with a public parameterless constructor. The window finds it through `TypeCache`.

```csharp
public sealed class QuestFolderStep : ISetupStep
{
    const string Folder = "Assets/Data/Quests/Main";

    public string Id => "questfolder";
    public string Title => "Main quest folder";
    public string Description => "A folder for the main quest line.";
    public int Order => 150;                                             // lowest first
    public IReadOnlyList<string> DependsOn => new[] { FoldersStep.StepId };

    public SetupStepState GetState(SetupContext context) =>
        AssetDatabase.IsValidFolder(Folder) ? SetupStepState.Done : SetupStepState.Missing;

    public void Run(SetupContext context) => SetupContext.EnsureFolder(Folder);   // throw to fail
}
```

From code or the `unity` CLI: `SetupRunner.Start(ids, askToSave: false)` and `GreenyPackageInstaller.Install(plan)`.

## Package Switcher

**Tools/Greeny Packages/Install All Packages** installs everything the current source offers, without the window.

**Use Local Packages** and **Use Git Packages** switch all installed Greeny packages. **Set Local Folder...** sets the local folder (per user). Git URLs can be overridden per project in `ProjectSettings/GreenyPackageSources.json`.

## Build Queue

**Tools/Greeny/Build/Build Queue** builds several build profiles in a row, so you can queue Windows and Linux and walk away. **Tools/Greeny/Build/Run Build Queue** starts the saved selection without opening the window.

* Tick the profiles to build and order them with the arrows. The selection is saved per user in `UserSettings/Greeny/BuildQueuePreferences.asset`.
* The version is the global Player Settings version, even while a profile with a Player Settings override is active. Each queued profile is built at that version (an override with another version is updated).
* Each profile can carry a **Build Output** component, added and edited in the window (**Add**, then the **Build Output** foldout). Fields: output root (default `Builds`), platform label (default from the target), name template (default `{product}_v{version}_{platform}`), executable name, zip on/off, keep the raw folder, and folders to leave out of the zip (default `*DoNotShip*`, `*DontShip*`). Tokens: `{product}` (product name, spaces become `-`), `{version}`, `{platform}`, `{target}`.
* Output: `Builds/<Platform>/<Name>/` and `Builds/<Platform>/<Name>.zip`; the zip holds one root folder named like the zip. Linux and macOS zips store Unix permissions (executables `0755`), so the game still launches after unzip or a Steam upload.
* A failed profile doesn't stop the queue. When it ends, the original profile is reactivated and a report goes to `Builds/BuildQueue_<timestamp>.log`.
* **Cancel after current** stops once the running build and its steps finish. The queue's state is kept in `Library/Greeny/BuildQueueState.json`, so it carries on across the domain reload of a platform switch. If the Editor closes mid-run, the run is marked interrupted and not resumed.
* Unity 6.7 only shows build profile setting foldouts from Unity's own packages, so **Build Output** doesn't appear in the Build Profiles window. Use the Build Queue window to edit it.

From code or the `unity` CLI:

```csharp
BuildQueueRunner.Start(new[] { windowsProfile, linuxProfile });   // version defaults to the global one
BuildQueueRunner.Cancel();                                        // after the current build
```

Post-build steps: implement `IBuildQueueStep` (`Order`, `Name`, `AppliesTo`, `Run`) in any Editor assembly, with a public parameterless constructor. The queue finds it through `TypeCache` and runs it after a successful build, lowest `Order` first. The built-in `ArchiveBuildStep` (zip) has `Order` 100. `BuildArchiver.CreateArchive` can also be called on its own.

## Lock Inspector

**Edit > Toggle Inspector Lock** (Ctrl/Cmd+L) locks or unlocks every open Inspector and flips the Transform's
*Constrain Proportions* toggle of the inspected objects. Rebind it under **Edit > Shortcuts > Main Menu > Edit**.

## Time scale

A slider and a speed button in the middle of the main toolbar change the game's speed in Play mode. Right-click the
toolbar to move or hide it (**Greeny/Time Scale**).

* The slider has 1x in the centre: left goes down to 0x (frozen), right goes up to 10x. The button opens presets,
  including **1x (reset)**, and turns orange when the speed isn't 1x.
* The speed is kept between play sessions until Unity restarts, and can be set before pressing Play.
* With `com.greeny.core` installed it goes through `TimeManager`: it multiplies with the game's own slow motion, and
  pausing still works. Without it, `Time.timeScale` is set directly.
* Before Unity 6000.7 only the presets button is available.

## Scene switcher

The dropdown sits in the middle of the main toolbar and shows the active scene. Right-click the toolbar to move or
hide it (**Greeny/Scene Switcher**).

| Entry | Does |
| --- | --- |
| *Group name* | Opens the scene that contains the `Bootstrapper` component, then the group's scenes. The scene marked `ActiveScene` becomes active. Ticked when the whole group is open |
| Load Bootstrapper On Play | On: Play starts from the Bootstrapper and goes to the main menu. Off: Play runs the open scenes as they are |
| Scenes > *scene* | Opens the Bootstrapper plus that scene (set as active). Lists the enabled build scenes, then scenes only used by scene groups |

The Bootstrapper is only added when `com.greeny.scenemanagement` is installed; without it, groups and the toggle are
hidden and **Scenes** opens the single scene. Play Test stays in the menu bar (**Play Test/...**) for CLI use.

Groups are the `SceneGroupConfig` assets in the project, labelled with their `GroupName` (the asset name is added when
two groups share a name). Nothing is hardcoded, so the tool works the same in every project.

Add your own entries from an editor assembly:

```csharp
[InitializeOnLoad]
static class MyScenes
{
    static MyScenes() => SceneSwitcher.AddMenuSection(50, menu =>
        menu.AddItem("Tools/Lighting Test", false, SceneSwitcher.CanOpenScenes,
            () => SceneSwitcher.OpenScenes("Assets/Scenes/LightingTest.unity")));
}
```

## Developer console

Press **F1** in play mode. Type a command and press **Enter**.

While you type, a suggestion list pops up above the input for the command name or the argument under
construction, and the hint line below shows the command's usage with the current argument highlighted
(red when an argument is invalid). A grey preview shows the rest of the highlighted suggestion.

| Key | Action |
| --- | --- |
| Enter | Run the command |
| Tab / Shift+Tab | Accept the highlighted suggestion; press again to cycle through the list. A single match adds a space so the next argument's list opens |
| Right arrow (at the end) | Accept the grey preview |
| Up / Down | Move through the suggestion list; when it's closed, browse history. Text typed before browsing filters the history (`sp` + Up = earlier `spawn` commands) |
| Esc | Hide the suggestion list, or close the console when it's already hidden |
| F1 | Close |

History is stored per project in EditorPrefs, so it survives play sessions and editor restarts (newest last,
duplicates moved to the end, 200 entries).

While the console is open the keyboard and mouse are disconnected from the Input System, so typing never
moves the player or fires hotkeys. The cursor is unlocked and restored on close.

Built-in commands: `help [command]`, `clear`, `history [list|clear] [count]`, `timescale [value]`.

### Game commands (`Greeny.EditorTools.DevConsole.Commands`)

| Command | Does |
| --- | --- |
| `heal [amount=full] [target=@p]` | Restore health (`heal`, `heal 25`, `heal @t`, `heal 25 guard`) |
| `kill [target=@p]` | Kill instantly, even when invincible |
| `damage <amount> [target=@p]` | Deal damage (respects invincibility) |
| `clearinventory [target=@p] [item]` (`clearinv`) | Empty an inventory, or remove one item; the item list suggests what the target carries |
| `spawn <character> [count=1]` | Spawn a character prefab (any prefab with an `Actor` on its root) under the crosshair, or 3 m in front of the player |
| `characters [filter]` | List the prefabs `spawn` can create |
| `give <item> [amount]`, `items [filter]`, `noclip` | Items and free camera |

Targets work like chat-command selectors and default to the player (the possessed character):
`@p` player, `@e` everyone, `@o` everyone but the player, `@n` nearest to the player, `@t` under the crosshair,
`@r` someone random, or a name (`guard`; `guard*` hits every match). Names with spaces can be typed without quotes
when the target is the last argument.

Spawned characters get fresh save ids, their prefab GUID (so the save system can respawn them elsewhere) and Reflex
injection from the active scene's container, the same way `DisplacedActors` respawns actors.

### Adding commands

Mark any static method, in any assembly, with `[DevCommand]`. Wrap it in `#if UNITY_EDITOR`, because the
console doesn't exist in builds.

```csharp
#if UNITY_EDITOR
using Greeny.EditorTools;

public static class MyCommands
{
    // bool and enum parameters get suggestions automatically.
    [DevCommand("godmode", "Toggle invincibility.")]
    private static void GodMode(bool p_on) { /* ... */ }

    // Suggestions for one parameter. Returning a value prints it.
    [DevCommand("load", "Load a level by name.")]
    private static string Load([DevSuggestions(nameof(LevelNames))] string p_level) { /* ... */ return $"Loading {p_level}"; }
    private static IEnumerable<string> LevelNames() => new[] { "Level01", "Level02" };

    // Suggestions for any argument, depending on what was typed before it.
    [DevCommand("tp", "Teleport to a marker in a level.", Usage = "tp <level> <marker>", Suggestions = nameof(TpSuggestions))]
    private static void Teleport(string p_level, string p_marker) { /* ... */ }
    private static IEnumerable<string> TpSuggestions(int p_argIndex, IReadOnlyList<string> p_args) =>
        p_argIndex == 0 ? LevelNames() : MarkersIn(p_args[0]);
}
#endif
```

Suggestion sources, checked in this order:

* `[DevCommand(Suggestions = "M")]`: `M()` lists the first argument, `M(int p_argIndex, IReadOnlyList<string> p_args)` any
  argument (`p_args` = the arguments before it). Return `null` to fall through to the parameter's own suggestions.
* `[DevSuggestions("M")]` on a parameter: `M()` or `M(IReadOnlyList<string> p_args)`. On a trailing `string[]` it covers
  every remaining argument.
* `bool` and enum parameters: their values.

Matches that start with the typed text come first, then ones that contain it. Values with spaces are quoted when accepted.

Supported parameter types: `string`, `int`, `float`, `double`, `bool` (`true/false/on/off/1/0`) and enums.
Parameters with default values are optional. A trailing `string` receives the rest of the line; a trailing
`string[]` receives all remaining arguments. Use `"double quotes"` for arguments with spaces.
`Usage` overrides the generated usage line; each space-separated part is highlighted while that argument is typed.

Commands can also be added at runtime with `DevCommandRegistry.Register(name, description, args => ..., suggestions, usage)`,
where `suggestions` is a `Func<IEnumerable<string>>` (first argument) or a `DevSuggestionProvider` (any argument).
Print output with `DevConsole.Log`, `DevConsole.LogWarning` and `DevConsole.LogError`. `DevConsole.History` and
`DevConsole.ClearHistory()` expose the history.

`FreeFlyCamera` is a ready-made fly controller (WASD, E/Q, Shift, Ctrl, mouse, scroll) for noclip-style commands.
