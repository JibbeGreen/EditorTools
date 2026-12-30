## \[Unreleased]

### Mind Designer

* New assembly `Greeny.EditorTools.MindDesigner` with a **Mind Designer** window (**Tools/Greeny/Mind Designer**, or double-click a GOAP domain). Replaces the node graph of Greeny AI. Needs `com.greeny.ai` and `com.greeny.actors`.
* Shows a domain as a ladder of goals, most important first, each with the ways to reach it as conditions and action cards. Nothing to lay out. Drag a goal to change its priority.
* **What if**: flip beliefs and see which goal and plan the game's planner picks. **Live**: follow an agent in play mode.
* **Health check**: unreachable goals, unused actions, missing behaviours, duplicate or unlisted beliefs, tied priorities and parts for another brain, some with a fix button. Add checks with `IGoapCheck`.
* Parts shared between domains say so, with **Make own copy**. Changes can be undone, and are written on Save.

### Time Scale

* New assembly `Greeny.EditorTools.TimeScale` with a **Time Scale** main toolbar control: a slider (0x to 10x, 1x in the centre) and a button with speed presets. Applies in Play mode through `TimeManager`, so it stacks with the game's slow motion and pauses, and is kept between play sessions until Unity restarts.

### Setup window

* New **Greeny Setup** window (**Tools/Greeny/Setup** and the main toolbar). Opens by itself in a new project and when a Greeny package is added; can be switched off per user.
* **Packages**: installs the *Full framework* or *Tools only* preset plus extras, from git or the local folder.
* **Requirements**: shows whether DOTween, its ASMDEF, Odin Inspector and ZLinq are there.
* **Project Setup**: creates the core game structure in steps: folders, localization, samples, scenes, scene groups, Reflex dependency injection, scene contents and an events assembly. Steps are pluggable through `ISetupStep`, only add what is missing, and carry on after a domain reload.

### Package Switcher

* New assembly `Greeny.EditorTools.PackageSwitcher` that installs Greeny packages with the third-party packages they need (`GreenyPackageInstaller`, also **Tools/Greeny Packages/Install All Packages**).
* `GreenyPackageSwitcher` (switch Greeny packages between local and git) moved into this package. **Use Git Packages** falls back to built-in repository URLs when a project has none stored.
* `Greeny.EditorTools.DevConsole.Commands` only compiles when `com.greeny.actors` is installed, so this package can be installed on its own.

### Build Queue

* New assembly `Greeny.EditorTools.BuildQueue` with a **Build Queue** window (**Tools/Greeny/Build/Build Queue**, plus **Run Build Queue** to start the saved selection). Builds the ticked build profiles in order, zips each build without `*_DoNotShip` folders, and writes a report to `Builds/BuildQueue_<timestamp>.log`. A failed profile doesn't stop the queue. The queue resumes across the domain reload of a platform switch, and the original profile is reactivated at the end.
* **Build Output** profile component, edited in the window: output root, platform label, name template (`{product}_v{version}_{platform}`), executable name, zip and raw-folder options, excluded folders. Builds go to `Builds/<Platform>/<Name>/` and `<Name>.zip`.
* Linux and macOS zips keep Unix permissions (executables `0755`, made-by host Unix), so the game launches after unzip or a Steam upload.
* Every profile is built at the global Player Settings version, including profiles with a Player Settings override.
* Post-build steps are pluggable through `IBuildQueueStep`; `BuildQueueRunner.Start`/`Cancel` can be called from scripts and the CLI.

### Level Editor

* **Ceiling height**: select a ceiling in Select mode and drag its up/down arrows (Ctrl for 1 cm steps) or type a **Ceiling Height** in the Selection panel. Raising adds rows of walls and corners on top of the existing ones, with the top row scaled in Y to meet the ceiling; lowering removes or squashes them. Walls get a row above doors and windows, lights and cutters at ceiling height move with it, and it is refused below a door or into another floor. One undo step.
* Pushing a wall now carries its upper rows along, and partner walls resize on every row.
* Room mode stacks rows when **Ceiling Height** is taller than one wall.
* **Physics toggle** in the mode bar (Select mode): moving pieces with the gizmo or by dragging uses physics, so they can't pass through walls or floors and they shove props out of the way. **Drop** (button or **G**; **Shift+G** keeps them upright) lets the selection fall and settle on what is below; Esc reverts. Layout (Wall/Ground layers, runs, pawns) is solid; other props are pushable.

### Physics Placement

* New standalone assembly `Greeny.EditorTools.PhysicsPlacement` (no Level Editor dependency): a **Physics Placement** Scene view tool (drag the selection with collisions, Drop button, Push, Keep Upright, radius) plus **Tools/Greeny/Physics Placement/Drop Selection**. The simulation runs on proxies in a preview scene with its own stepped physics world, so scene objects and prefabs are never given colliders or rigidbodies, and global physics and time settings are untouched. Objects without colliders get temporary convex hulls. One undo step per drag or drop.
* Settings (`UserSettings/Greeny/PhysicsPlacement.asset`): radius, push, gravity, settle threshold, max push size, static layers and obstacle component types.

### Character Designer

* The capability cards moved to a **Capabilities** page: grouped by category, with a description, the `CharacterConfig` values that tune each capability, and one-click fixes for missing requirements.
* New **Abilities** page for `AbilityHolder.abilities`: add, create, reorder, remove and make unique, with each ability's settings inline.
* Drag handles on the stage for Grab, Auto Aim and Rope Swing (click a card's title). Add your own with `CapabilityHandles.Register<T>`.
* `[SerializeReference]` lists (perspective conditions, latch effects) can be edited: `ManagedReferenceList`, `DesignerFields`.

## \[3.3.0] - 2026-12-10

### Character Designer

* New **Character Designer** window (**Window/Greeny/Character Designer**, also **Tools/Greeny** and **Assets/Open in Character Designer**): a game-style character creator with the character on a 3D preview stage (orbit, pan, zoom to the cursor, focus presets such as Head/Torso/Hands, pose dropdown with time scrub, turntable).
* **Roster** of characters grouped by folder plus class templates, with thumbnails. **+ New** makes a prefab variant of a class template in its own folder; **Duplicate** copies a character and its assets.
* Edits go to an isolated copy of the prefab: **Save** (Ctrl+S) writes it, **Revert** restores the prefab and every touched asset and deletes assets made in the session.
* Pages: Identity (name, bio, portrait captured from the stage), Appearance (materials per renderer, colour swatches; recolouring a shared material forks it into the character's folder), Stats, Abilities, Loadout (weapon tiles, shown in hand; starting inventory), Voice (per-line clips with preview and fallbacks; shared profiles locked until made unique), and Mind (allegiance, GOAP behaviour, shared job tags, senses with vision cone / hearing radius drawn on the stage).
* Project setup lives in a **Character Designer Profile** asset (class templates, renderers, palette, focus presets). Projects add pages with `CharacterDesignerPage` and hooks (names, portraits, creation, preview dressing) with `CharacterDesignerExtension`.
* Assemblies: `Greeny.EditorTools.CharacterDesigner` (core, no Greeny dependencies), `.Actors` (needs `com.greeny.actors`) and `.AI` (needs `com.greeny.ai`).

## \[3.2.0] - 2026-12-10

### Level Editor

* New Scene view **Level Editor** (**Tools/Greeny/Level Editor**, an EditorTool with overlays), moved here from Project Parasite. Select, Place, Fill, Room, Insert and Erase modes drive ArrayModifier runs for walls, floors and ceilings.
* Project setup lives in a **Level Editor Profile** asset (Assets/Create/Greeny/Level Editor Profile): palette folders, layer names, room kit and naming rules.
* **LevelEditorExtension** lets a project add its own tools (Project Parasite uses it for vents and ducts). Own assembly `Greeny.EditorTools.LevelEditor`, only compiled when `com.greeny.utils` is installed.
* Settings are stored under `Greeny.LevelEditor.*`; old `PP.LevelEditor.*` keys are still read.
* The piece browser (categories + search, thumbnail palette) is a normal dockable window, **Window/Greeny/Level Editor Palette**. The mode bar stays a Scene view overlay, next to the settings overlay.
* **Editor Layout** (Settings > Grid & Target): pick a saved Unity window layout to switch to when the tool activates; exiting the tool restores the layout you came from. A button saves the current arrangement as the "Level Editor" layout.
* **Move gizmo** (Select mode): Unity's position handle on the selection (Pivot/Center, Local/Global follow the toolbar). X/Z snap to the grid (Ctrl: free), Y moves in centimetres; run pieces are detached first and the drag is one undo step.
* **Surface pieces**: palette prefabs whose root is a `BooleanModifier` (holes, boolean boxes) stick to the wall/floor face under the mouse in Place mode, in whichever loaded scene that face is, and cut it (R turns the box about the face normal).
* Extension hooks `OnScroll`, `OnPaletteClick` and `SurfaceHeight`; `LevelEditorContext.GetRoot(Scene)`, `HighlightPiece` and `TryGetSurface`.
* **Wall push/pull arrows** (Select mode): select a wall and drag the arrows to move the whole wall segment. Back-to-back twins, corners, doors/windows and vent cutters move with it; joining walls grow or shrink at the touching end (count + fractional scale, like Room mode); floors and ceilings on that line grow or shrink by array count (never scaled). The move is previewed, validated (too short, blocked, T-junction, uneven tiling) and applied as one undo step. Connectivity is derived from the scene (`WallGraph`), nothing is stored.

## \[3.1.0] - 2026-12-01

### Lock Inspector

* New **Edit > Toggle Inspector Lock** (Ctrl/Cmd+L): locks/unlocks every open Inspector and flips Constrain Proportions
  on the inspected Transforms. Own assembly `Greeny.EditorTools.LockInspector`.

### Scene switcher

* The **Load Bootstrapper On Play** toggle in the dropdown is now the only place to change it (the Scene Loading menu
  was removed from Greeny Scene Management 1.0.5).

## \[3.0.0] - 2026-11-16

### Scene switcher

* The project-specific **Switch Scene** menu is gone. The switcher no longer contains any scene paths.
* New scene dropdown in the main toolbar (Unity 6.3+), showing the active scene. It lists:
  * every `SceneGroupConfig` in the project (when `com.greeny.scenemanagement` is installed). Opening a group opens the
    scene that contains the `Bootstrapper` (found by component, not build order) plus the group's scenes, with the group's `ActiveScene` set as active.
  * **Load Bootstrapper On Play** toggle (same EditorPref as the Scene Loading menu).
  * **Scenes**: the enabled build scenes, plus scenes only used by scene groups. Opens the Bootstrapper plus that scene.
* Groups are found each time the dropdown opens, so new or renamed groups need no code change or recompile.
* `SceneSwitcher.AddMenuSection` / `AddSceneSource` let other editor assemblies add their own entries.
* Requires `com.greeny.scenemanagement` 1.0.4 or newer for the scene group and Play Test parts.
* `SceneSwitcher.OpenScenes(paths, activeScenePath)` overload, `OpenWithBootstrapper`, `FirstEnabledBuildScenePath`
  and the `BootstrapperScenePath` hook (set by the scene group switcher).
* New optional assembly `Greeny.EditorTools.SceneGroups` (`SceneGroupSwitcher.FindGroups()`, `Open(config)`).

### Play Test

* Removed the hardcoded `Play Test/Level01 (Scene State)` and `Level02` entries. Use `Play Test/Selected Scene Group`
  with a `SceneGroupConfig` selected (also works with `invoke_menu` from the CLI), or `PlayTest.Play("SG_Name")`.

### Breaking

* `SceneSwitcher.LoadMainMenu`, `LoadLevel01`, `LoadLevel02`, `LoadBootstrapperScene` and `LoadUIScene` are removed.
* `SceneSwitcher.OpenScenes` now returns `bool`.

## \[2.1.0] - 2026-11-16

### Developer console

* Suggestion popup above the input for the command name and every argument, with a grey preview of the highlighted entry.
  Tab / Shift+Tab accept and cycle, Up/Down pick, Right arrow accepts the preview, Esc hides the list, mouse click/scroll work.
* Hint line shows the usage with the current argument highlighted, and the first invalid argument in red.
* Per-argument suggestions: `[DevSuggestions]` on parameters, `Suggestions` methods taking `(int, IReadOnlyList<string>)`,
  automatic values for bool and enum parameters, `DevSuggestionProvider` overload of `DevCommandRegistry.Register`.
* History is saved per project in EditorPrefs (survives editor restarts), deduplicated, and filtered by the typed prefix.
  New `history [list|clear] [count]` command, `DevConsole.History` and `DevConsole.ClearHistory()`.
* Game commands: `heal`, `kill`, `damage`, `clearinventory` / `clearinv` with `@p @e @o @n @t @r` / name targets
  (player by default), `spawn <character> [count]` and `characters`.

## \[2.0.0] - 2026-11-16

### Renamed to Greeny Editor Tools

* Package renamed from `com.greeny.sceneswitcher` to `com.greeny.editortools`. Update the key in Packages/manifest.json.
* SceneSwitcher assembly renamed to `Greeny.EditorTools.SceneSwitcher`.

### Added

* In-game developer console (`Greeny.EditorTools.DevConsole`, editor only): F1 in play mode, `[DevCommand]` attribute,
  history, Tab completion, built-in `help`, `clear` and `timescale` commands.
* `FreeFlyCamera` component for noclip-style commands.

## \[1.0.0] - 2026-09-06

### First Release

* Includes sceneswitcher tool logic.

