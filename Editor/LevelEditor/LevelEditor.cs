using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Greeny.Utilities.Modifiers;
using UnityEditor;
using UnityEditor.EditorTools;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Greeny.Editor.LevelEditing
{
    /// <summary>
    /// Scene-view level editor for the modular pieces, driven by <see cref="LevelEditorTool"/> (an EditorTool in the
    /// Scene view's Tools overlay) with its UI in two dockable overlays (<see cref="LevelEditorToolsOverlay"/>,
    /// <see cref="LevelEditorPaletteOverlay"/>). Select and edit existing pieces, place single pieces, drag out runs
    /// (walls), fill rectangles (floors/ceilings), drag out whole rooms, cut doors/windows into wall runs, cut vent
    /// holes (boolean cutter boxes) and lay ducts that snap to them, or erase.
    /// Every run is driven by ArrayModifiers so it stays editable; selected runs get end handles to resize them.
    /// This file: state, settings, palette and overlay GUI. Scene interaction: LevelEditor.Scene.cs,
    /// creating objects: LevelEditor.Build.cs, selection editing: LevelEditor.Select.cs.
    /// </summary>
    internal sealed partial class LevelEditor
    {
        internal enum Mode { Select, Place, Fill, Room, Insert, Erase }

        internal const string Pref = "Greeny.LevelEditor.";

        private static LevelEditorProfile Profile => LevelEditorProfile.Active;
        private static string DefaultFolders => string.Join(";", Profile.folders);

        private static LevelEditor s_instance;
        internal static LevelEditor Instance => s_instance ??= new LevelEditor();

        /// <summary>Raised when anything shown in the overlays changes, so they repaint.</summary>
        internal static event Action Changed;

        // Settings (persisted in EditorPrefs)
        private Mode _mode = Mode.Place;
        private float _gridSize = 1f;
        private Vector2 _gridOffset;
        private float _levelY;
        private bool _snapSurface = true;
        private float? _surfaceY;

        /// <summary>Height things are placed at: the floor under the cursor, else the Level Height.</summary>
        private float BaseY => _snapSurface && _surfaceY.HasValue ? _surfaceY.Value : _levelY;
        private float _levelStep = 3f;
        private float _ceilingHeight = 3f;
        private float _yaw;
        private bool _flip;
        private bool _roomCorners = true;
        private bool _roomCeiling = true;
        private bool _addDoors = true;
        private int _thumbSize = 64;
        private string _folders = DefaultFolders;
        private string _search = "";
        private int _category;
        private bool _showGrid, _showRoom, _showPiece = true, _showSelection = true;
        private Transform _parentOverride;
        private GameObject _current;
        private GameObject _kitFloor, _kitCeiling, _kitWall, _kitInnerCorner, _kitDoor, _kitDoorLong;

        private sealed class Entry
        {
            public string Guid, Path, Category;
            public GameObject Prefab;
            public PaletteGroup Group; // null: a folder piece
        }

        private readonly List<Entry> _entries = new();
        private string[] _categories = { "All" };

        private LevelEditor()
        {
            s_instance = this; // extensions may reach the editor while settings load
            LoadSettings();
            RefreshPalette();
            AssetPreview.SetPreviewTextureCacheSize(512);
            Undo.undoRedoPerformed += RepaintAll;
            Selection.selectionChanged += () =>
            {
                SyncPaletteToSelection();
                RepaintAll();
            };
            EditorApplication.projectChanged += () =>
            {
                LevelEditorProfile.ClearCache();
                PieceInfo.ClearCache();
                PieceThumbnails.Clear();
                RefreshPalette();
                RepaintAll();
            };
        }

        internal static int WallLayer => LayerMask.NameToLayer(Profile.wallLayer);
        internal static int GroundLayer => LayerMask.NameToLayer(Profile.groundLayer);

        internal static bool Painting => ToolManager.activeToolType == typeof(LevelEditorTool);

        internal static void SetPainting(bool p_on)
        {
            if (p_on == Painting) return;
            if (p_on) ToolManager.SetActiveTool<LevelEditorTool>();
            else ToolManager.RestorePreviousPersistentTool();
        }

        internal void OnToolActivated()
        {
            CancelDrag();
            LevelEditorLayout.Request();
            LevelEditorWindowLayout.OnToolActivated();
            RepaintAll();
        }

        internal void OnToolDeactivated()
        {
            CancelDrag();
            SaveSettings();
            LevelEditorLayout.Remember();
            LevelEditorWindowLayout.OnToolDeactivated();
            RepaintAll();
        }

        internal static void RepaintAll()
        {
            Changed?.Invoke();
            SceneView.RepaintAll();
        }

        internal static Texture Icon(string p_name)
        {
            Texture tex = null;
            if (EditorGUIUtility.isProSkin) tex = EditorGUIUtility.FindTexture("d_" + p_name);
            return tex != null ? tex : EditorGUIUtility.FindTexture(p_name);
        }

        // ------------------------------------------------------------------
        // Tools overlay GUI
        // ------------------------------------------------------------------

        internal static readonly (string Icon, string Label, string Tip)[] ModeButtons =
        {
            ("MoveTool", "Select", "1  Select: click/drag pieces and runs to select and move them; double-click picks one piece of a run; V cuts a vent hole under the mouse"),
            ("Grid.PaintTool", "Place", "2  Place: click to place one piece, drag to lay a row (walls: a run)"),
            ("Grid.FillTool", "Fill", "3  Fill: drag a rectangle of tiles (floors, ceilings)"),
            ("Grid.BoxTool", "Room", "4  Room: drag floor + ceiling + walls + corners"),
            ("Prefab Icon", "Insert", "5  Insert: cut a door/window/vent wall into a wall run"),
            ("Grid.EraserTool", "Erase", "6  Erase: click to delete (Shift+click in any mode)"),
        };

        internal void DrawToolsGUI()
        {
            EditorGUIUtility.labelWidth = 96f;
            EditorGUI.BeginChangeCheck();

            EditorGUILayout.LabelField(ModeButtons[(int)_mode].Label + " — " + ModeHelp(_mode), EditorStyles.wordWrappedMiniLabel);

            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button(new GUIContent("-90°", "Rotate -90° (Shift+R)"), EditorStyles.miniButtonLeft)) Rotate(-90f);
                if (GUILayout.Button(new GUIContent("+90°", "Rotate +90° (R)"), EditorStyles.miniButtonMid)) Rotate(90f);
                if (GUILayout.Button(new GUIContent("Flip", "F"), EditorStyles.miniButtonRight)) ToggleFlip();
                GUILayout.Label($"yaw {_yaw:0}°{(_flip ? " flip" : "")}", EditorStyles.miniLabel, GUILayout.Width(70f));
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                _levelY = EditorGUILayout.FloatField(new GUIContent("Level Height", "PgUp / PgDn"), _levelY);
                if (GUILayout.Button("▲", EditorStyles.miniButtonLeft, GUILayout.Width(22f))) StepLevel(1);
                if (GUILayout.Button("▼", EditorStyles.miniButtonRight, GUILayout.Width(22f))) StepLevel(-1);
            }

            if (_mode == Mode.Select)
            {
                DrawSelectionGUI();
                LevelEditorExtensions.DrawSettingsGUI(LevelEditorContext.Instance);
            }
            else DrawCurrentPiece();

            DrawGridSettings();
            DrawRoomSettings();

            if (EditorGUI.EndChangeCheck())
            {
                SaveSettings();
                SceneView.RepaintAll();
            }
        }

        private static string ModeHelp(Mode p_mode) => p_mode switch
        {
            Mode.Select => "click a piece/run to select, double-click for one piece of a run, drag to move. Click a palette piece to swap the selection to it. V cuts a vent hole under the mouse; drag from a dot of a selected hole/duct to lay ducts.",
            Mode.Place => "click places one, drag lays a row (walls: a run; F flips its facing). Ducts snap to vent holes. Esc: back to Select.",
            Mode.Fill => "drag a rectangle of tiles. Set a spacing for lamp grids.",
            Mode.Room => "drag a rectangle: floor, ceiling, walls, corners (Room Kit).",
            Mode.Insert => "click a wall run to cut the piece in; the run splits around it.",
            Mode.Erase => "click a piece or run to delete it.",
            _ => "",
        };

        private void DrawCurrentPiece()
        {
            _showPiece = EditorGUILayout.BeginFoldoutHeaderGroup(_showPiece, _mode == Mode.Room ? "Piece (Room uses the Room Kit)" : "Piece");
            if (_showPiece)
            {
                if (_current == null) EditorGUILayout.LabelField("Pick a piece in the Palette overlay.", EditorStyles.wordWrappedMiniLabel);
                else
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        Texture tex = PieceThumbnails.Get(_current);
                        if (tex == null) tex = AssetPreview.GetMiniThumbnail(_current);
                        GUILayout.Label(tex, GUILayout.Width(40f), GUILayout.Height(40f));
                        using (new EditorGUILayout.VerticalScope())
                        {
                            EditorGUILayout.LabelField(_current.name, EditorStyles.boldLabel);
                            Vector3 size = PieceInfo.Get(_current).Bounds.size;
                            EditorGUILayout.LabelField($"{size.x:0.##} × {size.y:0.##} × {size.z:0.##} m", EditorStyles.miniLabel);
                        }
                    }

                    EditorGUI.BeginChangeCheck();
                    float y = EditorGUILayout.FloatField(new GUIContent("Height Offset", "Placed this far above the level height (ceiling tiles sit at the ceiling)."), PieceY(_current));
                    float step = EditorGUILayout.FloatField(new GUIContent("Spacing", "Distance between pieces in Line/Fill. 0 = the piece's own size."), PieceStep(_current));
                    var mode = (Mode)EditorGUILayout.EnumPopup(new GUIContent("Default Mode", "Mode selected when picking this piece."), DefaultMode(_current));
                    if (EditorGUI.EndChangeCheck())
                    {
                        LevelPrefs.SetFloat(PieceKey(_current, "y"), y);
                        LevelPrefs.SetFloat(PieceKey(_current, "step"), Mathf.Max(0f, step));
                        LevelPrefs.SetInt(PieceKey(_current, "defmode3"), (int)mode);
                    }
                }
            }
            EditorGUILayout.EndFoldoutHeaderGroup();
        }

        private void DrawGridSettings()
        {
            _showGrid = EditorGUILayout.BeginFoldoutHeaderGroup(_showGrid, "Grid & Target");
            if (_showGrid)
            {
                _gridSize = Mathf.Max(0.05f, EditorGUILayout.FloatField("Grid Size", _gridSize));
                _gridOffset = EditorGUILayout.Vector2Field(new GUIContent("Offset (x, z)", "Level01/02 walls run on whole x and .5 z: (0, 0.5) puts wall lines on that grid."), _gridOffset);
                _levelStep = Mathf.Max(0.1f, EditorGUILayout.FloatField("Level Step", _levelStep));
                _snapSurface = EditorGUILayout.Toggle(new GUIContent("Snap To Floors", "Place on the floor (Ground layer) under the cursor instead of the Level Height plane. PgUp/PgDn turn it off."), _snapSurface);
                _parentOverride = (Transform)EditorGUILayout.ObjectField(new GUIContent("Parent", "Empty: '=== ENVIRONMENT ===/Level Editor' in the active scene, grouped per category."), _parentOverride, typeof(Transform), true);
                EditorGUILayout.LabelField(TargetDescription(), EditorStyles.wordWrappedMiniLabel);
                _folders = EditorGUILayout.DelayedTextField(new GUIContent("Palette Folders", "Semicolon separated. Sub-folders become categories."), _folders);
                LevelEditorWindowLayout.DrawGUI();
            }
            EditorGUILayout.EndFoldoutHeaderGroup();
        }

        private void DrawRoomSettings()
        {
            _showRoom = EditorGUILayout.BeginFoldoutHeaderGroup(_showRoom, "Room Kit & Doors");
            if (_showRoom)
            {
                _kitFloor = PrefabField("Floor", _kitFloor);
                _kitCeiling = PrefabField("Ceiling", _kitCeiling);
                _kitWall = PrefabField("Wall", _kitWall);
                _kitInnerCorner = PrefabField("Inner Corner", _kitInnerCorner);
                _ceilingHeight = Mathf.Max(0.5f, EditorGUILayout.FloatField("Ceiling Height", _ceilingHeight));
                _roomCeiling = EditorGUILayout.Toggle("Room Ceiling", _roomCeiling);
                _roomCorners = EditorGUILayout.Toggle(new GUIContent("Room Corners", "Inner corner pieces; the wall runs are trimmed and scaled to fit, like the Level02 builder."), _roomCorners);
                _addDoors = EditorGUILayout.Toggle(new GUIContent("Sliding Doors", "Inserting a *Door* wall also places the sliding door in it."), _addDoors);
                _kitDoor = PrefabField("Door (3 m)", _kitDoor);
                _kitDoorLong = PrefabField("Door (4 m)", _kitDoorLong);
                if (GUILayout.Button("Reset Kit To Defaults", EditorStyles.miniButton)) LoadKitDefaults(true);
            }
            EditorGUILayout.EndFoldoutHeaderGroup();
        }

        private static GameObject PrefabField(string p_label, GameObject p_value) =>
            (GameObject)EditorGUILayout.ObjectField(p_label, p_value, typeof(GameObject), false);

        // ------------------------------------------------------------------
        // Palette API (used by the UI Toolkit overlays)
        // ------------------------------------------------------------------

        /// <summary>Bumped whenever the palette entries (and so the thumbnails) are rebuilt.</summary>
        internal static int Generation { get; private set; }

        internal string[] Categories => _categories;

        internal Mode CurrentMode => _mode;

        internal int CategoryIndex
        {
            get => Mathf.Clamp(_category, 0, _categories.Length - 1);
            set { _category = value; SaveSettings(); RepaintAll(); }
        }

        internal string Search
        {
            get => _search ?? "";
            set { _search = value; SaveSettings(); RepaintAll(); }
        }

        internal int ThumbSize
        {
            get => _thumbSize;
            set { _thumbSize = Mathf.Clamp(value, 36, 128); SaveSettings(); RepaintAll(); }
        }

        internal int CategoryCount(int p_index) =>
            _entries.Count(e => e.Prefab != null && (p_index <= 0 || e.Category == _categories[p_index]));

        internal List<GameObject> VisiblePieces() => Filtered().Select(e => e.Prefab).ToList();

        internal void PaletteClick(GameObject p_prefab) => OnPaletteClick(p_prefab);

        /// <summary>True once after the current piece changed through code: the palette should scroll to it.</summary>
        internal bool TakeScrollRequest()
        {
            bool request = _scrollToCurrent;
            _scrollToCurrent = false;
            return request;
        }

        internal void RefreshCatalog()
        {
            PieceInfo.ClearCache();
            PieceThumbnails.Clear();
            RefreshPalette();
            RepaintAll();
        }

        internal static string ShortName(string p_name)
        {
            foreach (string prefix in Profile.stripPrefixes)
            {
                if (string.IsNullOrEmpty(prefix) || !p_name.StartsWith(prefix)) continue;
                p_name = p_name.Substring(prefix.Length);
                break;
            }
            return p_name.Replace('_', ' ');
        }

        // ------------------------------------------------------------------
        // Palette
        // ------------------------------------------------------------------

        private void RefreshPalette()
        {
            Generation++;
            _entries.Clear();
            foreach (PaletteGroup group in Profile.groups ?? Array.Empty<PaletteGroup>())
            {
                if (group == null || string.IsNullOrWhiteSpace(group.category)) continue;
                string[] groupFolders = (group.folders ?? Array.Empty<string>())
                    .Select(f => f.Trim().TrimEnd('/')).Where(AssetDatabase.IsValidFolder).ToArray();
                if (groupFolders.Length == 0) continue;
                foreach (string guid in AssetDatabase.FindAssets("t:Prefab", groupFolders))
                {
                    if (_entries.Any(e => e.Guid == guid)) continue;
                    string path = AssetDatabase.GUIDToAssetPath(guid);
                    var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                    if (!group.Accepts(prefab)) continue;
                    _entries.Add(new Entry { Guid = guid, Path = path, Prefab = prefab, Category = group.category, Group = group });
                }
            }

            string[] folders = _folders.Split(';').Select(f => f.Trim().TrimEnd('/')).Where(AssetDatabase.IsValidFolder).ToArray();
            if (folders.Length > 0)
            {
                foreach (string guid in AssetDatabase.FindAssets("t:Prefab", folders))
                {
                    string path = AssetDatabase.GUIDToAssetPath(guid);
                    var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                    if (prefab == null || _entries.Any(e => e.Guid == guid)) continue;
                    _entries.Add(new Entry { Guid = guid, Path = path, Prefab = prefab, Category = CategoryFor(path, folders) });
                }
            }
            _entries.Sort((a, b) => string.CompareOrdinal(a.Category + "/" + a.Prefab.name, b.Category + "/" + b.Prefab.name));
            _categories = new[] { "All" }.Concat(_entries.Select(e => e.Category).Distinct()).ToArray();
        }

        private static string CategoryFor(string p_path, string[] p_folders)
        {
            string root = p_folders.Where(f => p_path.StartsWith(f + "/")).OrderByDescending(f => f.Length).FirstOrDefault();
            if (root == null) return "Other";
            string rest = p_path.Substring(root.Length + 1);
            int slash = rest.IndexOf('/');
            return slash > 0 ? rest.Substring(0, slash) : Path.GetFileName(root);
        }

        private List<Entry> Filtered()
        {
            IEnumerable<Entry> list = _entries.Where(e => e.Prefab != null);
            if (_category > 0 && _category < _categories.Length) list = list.Where(e => e.Category == _categories[_category]);
            if (!string.IsNullOrWhiteSpace(_search))
                list = list.Where(e => e.Prefab.name.IndexOf(_search.Trim(), StringComparison.OrdinalIgnoreCase) >= 0);
            return list.ToList();
        }

        /// <summary>Makes <paramref name="p_prefab"/> the palette piece and switches to its placing mode (the ghost shows at once).</summary>
        internal void SelectPiece(GameObject p_prefab)
        {
            if (p_prefab == null) return;
            _current = p_prefab;
            if (_mode != Mode.Room) _mode = DefaultMode(p_prefab);
            CancelDrag();
            RevealInPalette(p_prefab);
            SaveSettings();
            RepaintAll();
        }

        /// <summary>
        /// Palette click: with pieces selected in Select mode it swaps them to the clicked piece (the palette always
        /// shows what is selected, so picking another piece changes it); otherwise it picks the piece for placing.
        /// </summary>
        private void OnPaletteClick(GameObject p_prefab)
        {
            if (LevelEditorExtensions.PaletteClick(LevelEditorContext.Instance, p_prefab))
            {
                RepaintAll();
                return;
            }
            if (_mode == Mode.Select && SelectedTargets().Any(IsSwappable))
            {
                _current = p_prefab;
                ReplaceSelectionWithCurrent();
                SaveSettings();
                RepaintAll();
                return;
            }
            SelectPiece(p_prefab);
        }

        private bool _scrollToCurrent;

        /// <summary>Scrolls the palette to the piece, switching category when the current one hides it.</summary>
        private void RevealInPalette(GameObject p_prefab)
        {
            if (p_prefab == null) return;
            if (!Filtered().Any(e => e.Prefab == p_prefab))
            {
                Entry entry = _entries.FirstOrDefault(e => e.Prefab == p_prefab);
                if (entry != null) _category = 0; // "All" (keeps the search)
            }
            _scrollToCurrent = true;
        }

        /// <summary>In Select mode the palette follows the selection: its piece becomes the current one.</summary>
        private void SyncPaletteToSelection()
        {
            if (!Painting || _mode != Mode.Select) return;
            Transform first = SelectedTargets().FirstOrDefault(IsSwappable);
            GameObject source = first != null ? SourcePrefab(first) : null;
            if (source == null || source == _current) return;
            _current = source;
            RevealInPalette(source);
            LevelPrefs.SetString(Pref + "current", GuidOf(_current));
        }

        internal void CyclePiece(int p_delta)
        {
            List<Entry> visible = Filtered();
            if (visible.Count == 0) return;
            int index = visible.FindIndex(e => e.Prefab == _current);
            index = index < 0 ? 0 : (index + p_delta + visible.Count) % visible.Count;
            SelectPiece(visible[index].Prefab);
        }

        /// <summary>The profile group a palette piece came from (characters, pawns, ...), or null for folder pieces.</summary>
        private PaletteGroup GroupOf(GameObject p_prefab) =>
            p_prefab == null ? null : _entries.FirstOrDefault(e => e.Prefab == p_prefab)?.Group;

        /// <summary>Pieces of a "singles only" group are never laid out in rows.</summary>
        private bool PlacesSingly(GameObject p_prefab) => GroupOf(p_prefab) is { singlesOnly: true };

        private string CategoryOf(GameObject p_prefab)
        {
            Entry entry = _entries.FirstOrDefault(e => e.Prefab == p_prefab);
            if (entry != null) return entry.Category;
            string dir = Path.GetDirectoryName(AssetDatabase.GetAssetPath(p_prefab));
            return string.IsNullOrEmpty(dir) ? "Pieces" : Path.GetFileName(dir);
        }

        // ------------------------------------------------------------------
        // Per-piece settings (defaults guessed from the name / folder)
        // ------------------------------------------------------------------

        private static string PieceKey(GameObject p_prefab, string p_field) =>
            Pref + "piece." + AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(p_prefab)) + "." + p_field;

        internal static bool IsCeilingTile(GameObject p) =>
            p.name.Contains(Profile.ceilingNameToken) && (string.IsNullOrEmpty(Profile.ceilingExcludeToken) || !p.name.Contains(Profile.ceilingExcludeToken));

        private float PieceY(GameObject p) => p == null ? 0f : LevelPrefs.GetFloat(PieceKey(p, "y"), IsCeilingTile(p) ? _ceilingHeight : 0f);

        private static float PieceStep(GameObject p) => p == null ? 0f : LevelPrefs.GetFloat(PieceKey(p, "step"), 0f);

        private static Mode DefaultMode(GameObject p)
        {
            if (p == null) return Mode.Place;
            if (IsSurfacePiece(p)) return Mode.Place; // boolean boxes stick to faces in Place mode
            if (LevelPrefs.HasKey(PieceKey(p, "defmode3")))
            {
                var stored = (Mode)Mathf.Clamp(LevelPrefs.GetInt(PieceKey(p, "defmode3")), 0, (int)Mode.Erase);
                if (stored != Mode.Select) return stored;
            }
            string n = p.name;
            if (IsCeilingTile(p) || n.Contains(Profile.floorNameToken)) return Mode.Fill;
            if (n.Contains(Profile.wallNameToken) && Profile.insertNameTokens.Any(token => !string.IsNullOrEmpty(token) && n.Contains(token))) return Mode.Insert;
            return Mode.Place;
        }

        private static int LayerFor(GameObject p)
        {
            if (p == null) return -1;
            string path = AssetDatabase.GetAssetPath(p);
            if ((!string.IsNullOrEmpty(Profile.wallPathToken) && path.Contains(Profile.wallPathToken)) ||
                (!string.IsNullOrEmpty(Profile.wallNamePrefix) && p.name.StartsWith(Profile.wallNamePrefix))) return WallLayer;
            if (!string.IsNullOrEmpty(Profile.floorPathToken) && path.Contains(Profile.floorPathToken)) return GroundLayer;
            return -1;
        }

        // ------------------------------------------------------------------
        // Persistence
        // ------------------------------------------------------------------

        private void LoadSettings()
        {
            _mode = (Mode)Mathf.Clamp(LevelPrefs.GetInt(Pref + "mode4", (int)Mode.Place), 0, (int)Mode.Erase);
            _gridSize = LevelPrefs.GetFloat(Pref + "grid", 1f);
            _gridOffset = new Vector2(LevelPrefs.GetFloat(Pref + "gridOffX", 0f), LevelPrefs.GetFloat(Pref + "gridOffZ", 0f));
            _levelY = LevelPrefs.GetFloat(Pref + "levelY", 0f);
            _snapSurface = LevelPrefs.GetBool(Pref + "snapSurface", true);
            _levelStep = LevelPrefs.GetFloat(Pref + "levelStep", 3f);
            _ceilingHeight = LevelPrefs.GetFloat(Pref + "ceiling", 3f);
            _yaw = LevelPrefs.GetFloat(Pref + "yaw", 0f);
            _flip = LevelPrefs.GetBool(Pref + "flip", false);
            _roomCorners = LevelPrefs.GetBool(Pref + "corners", true);
            _roomCeiling = LevelPrefs.GetBool(Pref + "roomCeiling", true);
            _addDoors = LevelPrefs.GetBool(Pref + "doors", true);
            _thumbSize = LevelPrefs.GetInt(Pref + "thumb", 64);
            _folders = LevelPrefs.GetString(Pref + "folders", DefaultFolders);
            _search = LevelPrefs.GetString(Pref + "search", "");
            _category = LevelPrefs.GetInt(Pref + "category", 0);
            _current = LoadGuid(LevelPrefs.GetString(Pref + "current", ""));
            _pickPieces = LevelPrefs.GetBool(Pref + "pickPieces", false);
            LoadKitDefaults(false);
            LevelEditorExtensions.SettingsLoaded(LevelEditorContext.Instance);
        }

        private void LoadKitDefaults(bool p_force)
        {
            GameObject Kit(string p_key, GameObject p_default) =>
                (p_force ? null : LoadGuid(LevelPrefs.GetString(Pref + "kit." + p_key, ""))) ?? p_default;

            LevelEditorProfile profile = Profile;
            _kitFloor = Kit("floor", profile.floor);
            _kitCeiling = Kit("ceiling", profile.ceiling);
            _kitWall = Kit("wall", profile.wall);
            _kitInnerCorner = Kit("inner", profile.innerCorner);
            _kitDoor = Kit("door", profile.door);
            _kitDoorLong = Kit("doorLong", profile.doorLong);
        }

        private void SaveSettings()
        {
            LevelPrefs.SetInt(Pref + "mode4", (int)_mode);
            LevelPrefs.SetFloat(Pref + "grid", _gridSize);
            LevelPrefs.SetFloat(Pref + "gridOffX", _gridOffset.x);
            LevelPrefs.SetFloat(Pref + "gridOffZ", _gridOffset.y);
            LevelPrefs.SetFloat(Pref + "levelY", _levelY);
            LevelPrefs.SetBool(Pref + "snapSurface", _snapSurface);
            LevelPrefs.SetFloat(Pref + "levelStep", _levelStep);
            LevelPrefs.SetFloat(Pref + "ceiling", _ceilingHeight);
            LevelPrefs.SetFloat(Pref + "yaw", _yaw);
            LevelPrefs.SetBool(Pref + "flip", _flip);
            LevelPrefs.SetBool(Pref + "corners", _roomCorners);
            LevelPrefs.SetBool(Pref + "roomCeiling", _roomCeiling);
            LevelPrefs.SetBool(Pref + "doors", _addDoors);
            LevelPrefs.SetInt(Pref + "thumb", _thumbSize);
            LevelPrefs.SetString(Pref + "search", _search ?? "");
            LevelPrefs.SetInt(Pref + "category", _category);
            if (LevelPrefs.GetString(Pref + "folders", DefaultFolders) != _folders)
            {
                LevelPrefs.SetString(Pref + "folders", _folders);
                RefreshPalette();
            }
            LevelPrefs.SetString(Pref + "current", GuidOf(_current));
            LevelPrefs.SetString(Pref + "kit.floor", GuidOf(_kitFloor));
            LevelPrefs.SetString(Pref + "kit.ceiling", GuidOf(_kitCeiling));
            LevelPrefs.SetString(Pref + "kit.wall", GuidOf(_kitWall));
            LevelPrefs.SetString(Pref + "kit.inner", GuidOf(_kitInnerCorner));
            LevelPrefs.SetString(Pref + "kit.door", GuidOf(_kitDoor));
            LevelPrefs.SetString(Pref + "kit.doorLong", GuidOf(_kitDoorLong));
            LevelEditorExtensions.SettingsSaved(LevelEditorContext.Instance);
        }

        private static string GuidOf(Object p_asset) => p_asset == null ? "" : AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(p_asset));

        private static GameObject LoadGuid(string p_guid) =>
            string.IsNullOrEmpty(p_guid) ? null : AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(p_guid));

        // ------------------------------------------------------------------
        // Shortcut / button entry points
        // ------------------------------------------------------------------

        internal void SetMode(Mode p_mode)
        {
            _mode = p_mode;
            CancelDrag();
            SaveSettings();
            RepaintAll();
        }

        internal void Rotate(float p_degrees)
        {
            if (_mode == Mode.Select) RotateSelection(p_degrees);
            else if (_dragging && _mode == Mode.Place) _flip = !_flip;
            else _yaw = Mathf.Repeat(_yaw + p_degrees, 360f);
            SaveSettings();
            RepaintAll();
        }

        internal void ToggleFlip()
        {
            if (_mode == Mode.Select) RotateSelection(180f);
            else _flip = !_flip;
            SaveSettings();
            RepaintAll();
        }

        internal void StepLevel(int p_direction)
        {
            if (_snapSurface && _surfaceY.HasValue) _levelY = _surfaceY.Value; // continue from the floor you are over
            _snapSurface = false;
            _levelY += p_direction * _levelStep;
            SaveSettings();
            RepaintAll();
        }

        // ------------------------------------------------------------------
        // Facade for LevelEditorContext (extensions)
        // ------------------------------------------------------------------

        internal bool IsSelectMode => _mode == Mode.Select;
        internal bool IsPlaceMode => _mode == Mode.Place;
        internal GameObject CurrentPiece => _current;
        internal Vector2 GridOffsetXZ => _gridOffset;
        internal float PlacementY => BaseY;
        internal bool FreeSnap => _free;
        internal void SetStatus(string p_status) => _status = p_status;
        internal List<Transform> SelectedTargetList() => SelectedTargets();
        internal Transform GetRootTransform() => GetRoot();
        internal Transform GetRootTransform(UnityEngine.SceneManagement.Scene p_scene) => GetRoot(p_scene);

        internal void HighlightPiece(GameObject p_prefab)
        {
            if (p_prefab == null || p_prefab == _current) return;
            _current = p_prefab;
            RevealInPalette(p_prefab);
            LevelPrefs.SetString(Pref + "current", GuidOf(_current));
            RepaintAll();
        }
        internal Transform FindOrCreateChildTransform(Transform p_parent, string p_name, int p_layer) => FindOrCreateChild(p_parent, p_name, p_layer);

        internal bool TryGetMouseRay(out Ray p_ray)
        {
            p_ray = _mouseRay;
            return _mouseRayTime >= 0 && EditorApplication.timeSinceStartup - _mouseRayTime < 2.0;
        }

        internal void DrawGhostPiece(GameObject p_prefab, Vector3 p_position, Quaternion p_rotation, Vector3 p_scale, int p_count, Vector3 p_offset) =>
            DrawSpecs(new List<Spec>
            {
                new() { Prefab = p_prefab, Position = p_position, Rotation = p_rotation, Scale = p_scale, Array = p_count > 1, Offset1 = p_offset, Count1 = Mathf.Max(1, p_count) },
            }, GhostColor);

        /// <summary>Modifier stack of a run, or none. Exposed for the static handle drawer.</summary>
        private static ArrayModifier[] Modifiers(Transform p_t) => p_t != null ? p_t.GetComponents<ArrayModifier>() : Array.Empty<ArrayModifier>();
    }
}
