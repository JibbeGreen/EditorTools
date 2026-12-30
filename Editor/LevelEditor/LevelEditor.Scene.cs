using System.Collections.Generic;
using Greeny.Utilities.Modifiers;
using UnityEditor;
using UnityEngine;

namespace Greeny.Editor.LevelEditing
{
    internal sealed partial class LevelEditor
    {
        private const string GeneratedRootPrefix = "__ArrayGenerated_";
        private const float InnerArm = 1.125f; // MOD_Wall_Standard_Corner_Inner arm length (see Level02ModularBuilder)
        private static readonly Vector3 InnerLinesLocal = new(-0.125f, 0f, 0.125f);
        private static readonly int s_controlHash = "Greeny.LevelEditor".GetHashCode();

        private static readonly Color GhostColor = new(0.3f, 0.85f, 1f, 0.45f);
        private static readonly Color InsertColor = new(1f, 0.85f, 0.25f, 0.55f);
        private static readonly Color EraseColor = new(1f, 0.3f, 0.25f, 1f);

        /// <summary>One thing to create: a single prefab instance, or a run driven by one or two ArrayModifiers.</summary>
        private sealed class Spec
        {
            public GameObject Prefab;
            public string Name;
            public Vector3 Position;
            public Quaternion Rotation = Quaternion.identity;
            public Vector3 Scale = Vector3.one;
            public bool Array;
            public Vector3 Offset1;
            public int Count1 = 1;
            public Vector3 Offset2;
            public int Count2; // 0 = no second array
            public int Layer = -1;
            public string Group; // child (created on demand) of the commit parent
        }

        /// <summary>A piece cut into an existing wall run.</summary>
        private sealed class InsertPlan
        {
            public Transform Run;
            public ArrayModifier Modifier;
            public GameObject Piece;
            public Vector3 Start, Dir;   // world start of the run footprint, direction pieces run in
            public float StepLocal;      // local step of the run (before its x scale)
            public float SourceMinX;     // run prefab footprint min x
            public float Total, S, W;    // run length, opening start, opening width (world metres)
        }

        private bool _dragging;
        private Vector3 _dragStart, _dragEnd, _cursor;
        private bool _hasCursor, _free;
        private GameObject _hoverObject;
        private double _lastPick;
        private Material _ghostMaterial;
        private string _status;

        private void CancelDrag()
        {
            _dragging = false;
            LevelEditorExtensions.CancelDrag();
            CancelMove();
        }

        // ------------------------------------------------------------------
        // Scene GUI (called by LevelEditorTool while it is the active tool)
        // ------------------------------------------------------------------

        internal void OnToolGUI(SceneView p_view)
        {
            if (EditorApplication.isPlaying) return;

            Event e = Event.current;
            int id = GUIUtility.GetControlID(s_controlHash, FocusType.Passive);
            bool select = _mode == Mode.Select;

            _free = e.control || e.command;
            Ray ray = HandleUtility.GUIPointToWorldRay(e.mousePosition);
            _mouseRay = ray;
            _mouseRayTime = EditorApplication.timeSinceStartup;
            // Place on the floor under the mouse (not the bare Level Height plane): locked while dragging.
            if (!_dragging && !_moving && !LevelEditorExtensions.IsDragging && e.type is EventType.MouseMove or EventType.MouseDown)
                _surfaceY = _snapSurface && TryFloorHeight(ray, out float floorY) ? floorY : null;
            _hasCursor = new Plane(Vector3.up, new Vector3(0f, BaseY, 0f)).Raycast(ray, out float distance) && distance > 0f;
            if (_hasCursor)
            {
                Vector3 raw = ray.GetPoint(distance);
                _cursorRaw = raw;
                _cursor = _free ? raw : SnapXZ(raw);
                _cursor.y = BaseY;
            }

            if (e.type is EventType.MouseMove or EventType.MouseDown || (e.type == EventType.MouseDrag && !_dragging && !_moving))
            {
                if (e.type == EventType.MouseDown || EditorApplication.timeSinceStartup - _lastPick > 0.05)
                {
                    _hoverObject = HandleUtility.PickGameObject(e.mousePosition, false);
                    _lastPick = EditorApplication.timeSinceStartup;
                }
            }

            // Move gizmo for the selection: its controls win over the default control below when hovered.
            if (select && !_moving && !LevelEditorExtensions.IsDragging) DrawMoveGizmo();

            // In Select mode, empty space is left to Unity (rect selection); pieces are ours.
            if (e.type == EventType.Layout && (!select || _moving || LevelEditorExtensions.WantsPointer || ResolveTarget(_hoverObject) != null))
                HandleUtility.AddDefaultControl(id);

            if (e.type is EventType.MouseMove or EventType.MouseDown or EventType.MouseDrag) LevelEditorExtensions.PointerEvent(LevelEditorContext.Instance, e, ray);

            switch (e.type)
            {
                case EventType.MouseDown when e.button == 0 && !e.alt && HandleUtility.nearestControl == id:
                    GUIUtility.hotControl = id;
                    if (select) OnSelectClick(e);
                    else OnClick(e.shift, ray);
                    e.Use();
                    break;

                case EventType.MouseDrag when GUIUtility.hotControl == id:
                    if (_dragging && _hasCursor) _dragEnd = _cursor;
                    if (_moving) UpdateMove();
                    LevelEditorExtensions.Drag(LevelEditorContext.Instance, ray);
                    e.Use();
                    p_view.Repaint();
                    break;

                case EventType.MouseUp when GUIUtility.hotControl == id:
                    GUIUtility.hotControl = 0;
                    if (_dragging)
                    {
                        _dragging = false;
                        CommitDrag();
                    }
                    LevelEditorExtensions.DragEnd(LevelEditorContext.Instance);
                    if (_moving) EndMove();
                    e.Use();
                    break;

                case EventType.MouseMove:
                    p_view.Repaint();
                    break;

                case EventType.ScrollWheel when !e.alt && LevelEditorExtensions.Scroll(LevelEditorContext.Instance, e.delta.y):
                    e.Use();
                    p_view.Repaint();
                    break;

                case EventType.KeyDown when e.keyCode == KeyCode.Escape:
                    if (_dragging || _moving || PhysicsMoving || LevelEditorExtensions.IsDragging)
                    {
                        CancelDrag();
                        GUIUtility.hotControl = 0;
                    }
                    else if (!select) SetMode(Mode.Select); // stop placing
                    else break;                              // Select: Esc leaves the tool alone
                    e.Use();
                    break;

                case EventType.KeyDown or EventType.KeyUp when e.keyCode is KeyCode.LeftControl or KeyCode.RightControl or KeyCode.LeftShift or KeyCode.RightShift:
                    p_view.Repaint();
                    break;

                case EventType.Repaint:
                    if (select)
                    {
                        DrawSelectPreview();
                        LevelEditorExtensions.DrawScene(LevelEditorContext.Instance);
                    }
                    else
                    {
                        DrawGrid();
                        DrawPreview(e.shift, ray);
                    }
                    DrawHud(p_view);
                    break;
            }
        }

        /// <summary>Top of the floor (Ground layer, active scene) under the ray, so pieces sit on it instead of on the level plane.</summary>
        private static bool TryFloorHeight(Ray p_ray, out float p_y)
        {
            p_y = 0f;
            int groundLayer = GroundLayer;
            if (groundLayer < 0) return false;
            int ground = 1 << groundLayer;
            UnityEngine.SceneManagement.Scene scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            RaycastHit[] hits = Physics.RaycastAll(p_ray, 500f, ground, QueryTriggerInteraction.Ignore);
            System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
            foreach (RaycastHit hit in hits)
            {
                if (hit.collider.gameObject.scene != scene || hit.normal.y < 0.7f) continue;
                p_y = Mathf.Round(hit.point.y * 100f) / 100f;
                return true;
            }
            return false;
        }

        private void OnClick(bool p_shift, Ray p_ray)
        {
            if (p_shift || _mode == Mode.Erase)
            {
                Erase(ResolveTarget(_hoverObject));
                return;
            }

            // Extensions (for example vent ducts snapping to holes) get the click first.
            if (LevelEditorExtensions.Click(LevelEditorContext.Instance, false)) return;

            switch (_mode)
            {
                case Mode.Place when IsSurfacePiece(_current):
                    PlaceSurfacePiece(p_ray);
                    break;
                case Mode.Place:
                case Mode.Fill:
                case Mode.Room:
                    if (!_hasCursor || (_mode != Mode.Room && _current == null)) break;
                    _dragging = true;
                    _dragStart = _dragEnd = _cursor;
                    break;
                case Mode.Insert:
                    if (TryPlanInsert(p_ray, out InsertPlan plan)) CommitInsert(plan);
                    break;
            }
        }

        private void CommitDrag()
        {
            switch (_mode)
            {
                case Mode.Place when _current != null:
                    if (!IsRow(_dragStart, _dragEnd)) Commit(new List<Spec> { SingleSpec(_current, _dragStart) }, "Place " + _current.name, CategoryOf(_current));
                    else Commit(new List<Spec> { RowSpec(_current, _dragStart, _dragEnd) }, "Paint " + _current.name + " Row", CategoryOf(_current));
                    break;
                case Mode.Fill when _current != null:
                    Commit(new List<Spec> { FillSpec(_current, _yaw, _dragStart, _dragEnd, BaseY + PieceY(_current)) }, "Fill " + _current.name, CategoryOf(_current));
                    break;
                case Mode.Room:
                    List<Spec> room = RoomSpecs(_dragStart, _dragEnd, out string name);
                    if (room.Count > 0) Commit(room, "Paint Room", "Rooms", name);
                    break;
            }
        }

        // ------------------------------------------------------------------
        // Plans
        // ------------------------------------------------------------------

        private Vector3 SnapXZ(Vector3 p)
        {
            float g = Mathf.Max(0.01f, _gridSize);
            p.x = Mathf.Round((p.x - _gridOffset.x) / g) * g + _gridOffset.x;
            p.z = Mathf.Round((p.z - _gridOffset.y) / g) * g + _gridOffset.y;
            return p;
        }

        /// <summary>Yaw that turns local +x (the direction runs are laid in) onto <paramref name="p_dir"/>.</summary>
        private static Quaternion RunRotation(Vector3 p_dir) => Quaternion.Euler(0f, Mathf.Atan2(-p_dir.z, p_dir.x) * Mathf.Rad2Deg, 0f);

        private Spec SingleSpec(GameObject p_prefab, Vector3 p_at)
        {
            p_at.y = BaseY + PieceY(p_prefab);
            return new Spec
            {
                Prefab = p_prefab, Name = p_prefab.name, Position = p_at,
                Rotation = Quaternion.Euler(0f, _yaw, 0f), Layer = LayerFor(p_prefab),
            };
        }

        private Spec LineSpec(GameObject p_prefab, Vector3 p_a, Vector3 p_b)
        {
            PieceInfo info = PieceInfo.Get(p_prefab);
            float step = PieceStep(p_prefab) > 0f ? PieceStep(p_prefab) : info.StepX;

            Vector3 d = p_b - p_a;
            d.y = 0f;
            bool alongX = Mathf.Abs(d.x) >= Mathf.Abs(d.z);
            Vector3 dir = d.sqrMagnitude < 0.0001f
                ? Quaternion.Euler(0f, _yaw, 0f) * Vector3.right
                : alongX ? (d.x >= 0f ? Vector3.right : Vector3.left) : (d.z >= 0f ? Vector3.forward : Vector3.back);
            float distance = alongX ? Mathf.Abs(d.x) : Mathf.Abs(d.z);
            int count = Mathf.Max(1, Mathf.RoundToInt(distance / step));

            Vector3 start = p_a;
            if (_flip)
            {
                start = p_a + dir * (count * step);
                dir = -dir;
            }

            Vector3 pivot = start - dir * info.Bounds.min.x;
            pivot.y = BaseY + PieceY(p_prefab);
            return new Spec
            {
                Prefab = p_prefab, Name = $"{p_prefab.name} ×{count}", Position = pivot, Rotation = RunRotation(dir),
                Array = true, Offset1 = new Vector3(step, 0f, 0f), Count1 = count, Layer = LayerFor(p_prefab),
            };
        }

        /// <summary>A click (or a drag shorter than half a grid cell) places one piece; a longer drag lays a row.</summary>
        private bool IsRow(Vector3 p_a, Vector3 p_b)
        {
            if (PlacesSingly(_current)) return false;
            Vector3 d = p_b - p_a;
            d.y = 0f;
            return d.magnitude >= Mathf.Max(0.05f, _gridSize) * 0.5f;
        }

        private static bool IsWallPiece(GameObject p) =>
            p != null && (p.name.Contains(Profile.wallNameToken) || LayerFor(p) == WallLayer);

        /// <summary>
        /// A row from a drag: walls become a wall run (laid along the drag, facing set by F); anything else keeps its
        /// rotation and repeats along the drag's axis, spaced by its footprint (or its Spacing setting).
        /// </summary>
        private Spec RowSpec(GameObject p_prefab, Vector3 p_a, Vector3 p_b)
        {
            if (IsWallPiece(p_prefab)) return LineSpec(p_prefab, p_a, p_b);

            Spec spec = SingleSpec(p_prefab, p_a);
            Vector3 d = p_b - p_a;
            d.y = 0f;
            bool alongX = Mathf.Abs(d.x) >= Mathf.Abs(d.z);
            Vector3 dir = alongX ? (d.x >= 0f ? Vector3.right : Vector3.left) : (d.z >= 0f ? Vector3.forward : Vector3.back);

            // World footprint of the rotated piece along the row's axis.
            Bounds b = PieceInfo.Get(p_prefab).Bounds;
            float min = float.MaxValue, max = float.MinValue;
            for (int i = 0; i < 8; i++)
            {
                Vector3 c = spec.Rotation * new Vector3((i & 1) == 0 ? b.min.x : b.max.x, 0f, (i & 2) == 0 ? b.min.z : b.max.z);
                float v = alongX ? c.x : c.z;
                min = Mathf.Min(min, v);
                max = Mathf.Max(max, v);
            }
            float step = PieceStep(p_prefab) > 0f ? PieceStep(p_prefab) : Mathf.Max(0.05f, PieceInfo.SnapLength(max - min));
            int count = Mathf.Max(1, Mathf.RoundToInt((alongX ? Mathf.Abs(d.x) : Mathf.Abs(d.z)) / step) + 1);

            spec.Array = true;
            spec.Count1 = count;
            spec.Offset1 = Quaternion.Inverse(spec.Rotation) * (dir * step);
            spec.Name = $"{p_prefab.name} ×{count}";
            return spec;
        }

        /// <summary>World tile size (x, z) a fill of <paramref name="p_prefab"/> steps by at yaw 0; zero when there is none.</summary>
        private static Vector2 FillTile(GameObject p_prefab)
        {
            if (p_prefab == null) return Vector2.zero;
            float spacing = PieceStep(p_prefab);
            if (spacing > 0f) return new Vector2(spacing, spacing);
            Bounds b = PieceInfo.Get(p_prefab).Bounds;
            return new Vector2(PieceInfo.SnapLength(b.size.x), PieceInfo.SnapLength(b.size.z));
        }

        /// <summary>Tiles the rectangle spanned from <paramref name="p_a"/> towards <paramref name="p_b"/> (counted in whole tiles from a).</summary>
        private Spec FillSpec(GameObject p_prefab, float p_yaw, Vector3 p_a, Vector3 p_b, float p_y)
        {
            PieceInfo info = PieceInfo.Get(p_prefab);
            Quaternion q = Quaternion.Euler(0f, p_yaw, 0f);

            // World-space footprint of the rotated tile, relative to its pivot.
            Bounds b = info.Bounds;
            Vector2 min = new(float.MaxValue, float.MaxValue), max = new(float.MinValue, float.MinValue);
            for (int i = 0; i < 4; i++)
            {
                Vector3 c = q * new Vector3((i & 1) == 0 ? b.min.x : b.max.x, 0f, (i & 2) == 0 ? b.min.z : b.max.z);
                min = Vector2.Min(min, new Vector2(c.x, c.z));
                max = Vector2.Max(max, new Vector2(c.x, c.z));
            }

            float spacing = PieceStep(p_prefab);
            float wx = spacing > 0f ? spacing : PieceInfo.SnapLength(max.x - min.x);
            float wz = spacing > 0f ? spacing : PieceInfo.SnapLength(max.y - min.y);

            float dx = p_b.x - p_a.x, dz = p_b.z - p_a.z;
            int nx = Mathf.Max(1, Mathf.RoundToInt(Mathf.Abs(dx) / wx));
            int nz = Mathf.Max(1, Mathf.RoundToInt(Mathf.Abs(dz) / wz));
            float x0 = dx >= 0f ? p_a.x : p_a.x - nx * wx;
            float z0 = dz >= 0f ? p_a.z : p_a.z - nz * wz;

            Quaternion inverse = Quaternion.Inverse(q);
            return new Spec
            {
                Prefab = p_prefab, Name = $"{p_prefab.name} {nx}×{nz}",
                Position = new Vector3(x0 - min.x, p_y, z0 - min.y), Rotation = q,
                Array = true, Offset1 = inverse * new Vector3(wx, 0f, 0f), Count1 = nx,
                Offset2 = inverse * new Vector3(0f, 0f, wz), Count2 = nz > 1 ? nz : 0,
                Layer = LayerFor(p_prefab),
            };
        }

        private List<Spec> RoomSpecs(Vector3 p_a, Vector3 p_b, out string p_name)
        {
            var specs = new List<Spec>();
            float g = Mathf.Max(0.01f, _gridSize);
            float x0 = Mathf.Min(p_a.x, p_b.x), x1 = Mathf.Max(p_a.x, p_b.x);
            float z0 = Mathf.Min(p_a.z, p_b.z), z1 = Mathf.Max(p_a.z, p_b.z);
            if (x1 - x0 < g) x1 = x0 + g;
            if (z1 - z0 < g) z1 = z0 + g;

            // Floors and ceilings tile in whole pieces while walls stretch: size the room in whole tiles (growing away
            // from where the drag started) so the walls, floor and ceiling all meet.
            Vector2 tile = Vector2.Max(FillTile(_kitFloor), _roomCeiling ? FillTile(_kitCeiling) : Vector2.zero);
            if (tile.x > 0.01f)
            {
                float w = Mathf.Max(1, Mathf.CeilToInt((x1 - x0) / tile.x - 0.02f)) * tile.x;
                if (p_a.x <= p_b.x) x1 = x0 + w; else x0 = x1 - w;
            }
            if (tile.y > 0.01f)
            {
                float d = Mathf.Max(1, Mathf.CeilToInt((z1 - z0) / tile.y - 0.02f)) * tile.y;
                if (p_a.z <= p_b.z) z1 = z0 + d; else z0 = z1 - d;
            }
            p_name = $"Room {x1 - x0:0.##}×{z1 - z0:0.##} ({x0:0.##}, {z0:0.##})";

            var lo = new Vector3(x0, 0f, z0);
            var hi = new Vector3(x1, 0f, z1);
            if (_kitFloor != null)
            {
                Spec floor = FillSpec(_kitFloor, 0f, lo, hi, BaseY);
                floor.Group = "Flooring";
                floor.Layer = GroundLayer;
                specs.Add(floor);
            }
            if (_kitCeiling != null && _roomCeiling)
            {
                Spec ceiling = FillSpec(_kitCeiling, 0f, lo, hi, BaseY + _ceilingHeight);
                ceiling.Group = "Ceiling";
                specs.Add(ceiling);
            }
            if (_kitWall == null) return specs;

            bool corners = _roomCorners && _kitInnerCorner != null;
            float t = corners ? InnerArm : 0f;
            // Taller than one wall: stack rows, the top one scaled in Y to meet the ceiling (as CeilingMove does).
            float rowHeight = Mathf.Max(0.5f, PieceInfo.Get(_kitWall).Bounds.size.y);
            int rows = _roomCeiling ? Mathf.Max(1, CeilingMove.RowsFor(_ceilingHeight, rowHeight, out _)) : 1;
            float topScale = rows > 1 ? CeilingMove.RowsFor(_ceilingHeight, rowHeight, out float s) > 0 ? s : 1f : 1f;
            int wallLayer = WallLayer;

            // Each wall runs so local -z (its face) points into the room.
            AddWall("North", new Vector3(x0 + t, 0f, z1), Vector3.right, x1 - x0 - 2f * t);
            AddWall("East", new Vector3(x1, 0f, z1 - t), Vector3.back, z1 - z0 - 2f * t);
            AddWall("South", new Vector3(x1 - t, 0f, z0), Vector3.left, x1 - x0 - 2f * t);
            AddWall("West", new Vector3(x0, 0f, z0 + t), Vector3.forward, z1 - z0 - 2f * t);

            if (corners)
            {
                AddCorner("NW", new Vector3(x0, 0f, z1), Vector3.back, Vector3.right);
                AddCorner("NE", new Vector3(x1, 0f, z1), Vector3.back, Vector3.left);
                AddCorner("SE", new Vector3(x1, 0f, z0), Vector3.forward, Vector3.left);
                AddCorner("SW", new Vector3(x0, 0f, z0), Vector3.forward, Vector3.right);
            }
            return specs;

            void AddWall(string p_side, Vector3 p_from, Vector3 p_dir, float p_length)
            {
                if (p_length < 0.05f) return;
                PieceInfo info = PieceInfo.Get(_kitWall);
                float step = info.StepX;
                int count = Mathf.Max(1, Mathf.RoundToInt(p_length / step));
                float scale = p_length / (count * step);
                Vector3 pivot = p_from - p_dir * (info.Bounds.min.x * scale);
                for (int row = 1; row <= rows; row++)
                {
                    pivot.y = BaseY + (row - 1) * rowHeight;
                    specs.Add(new Spec
                    {
                        Prefab = _kitWall, Name = row == 1 ? p_side : $"{p_side} (Row {row})", Position = pivot, Rotation = RunRotation(p_dir),
                        Scale = new Vector3(scale, row == rows ? topScale : 1f, 1f), Array = true, Offset1 = new Vector3(step, 0f, 0f), Count1 = count,
                        Layer = wallLayer, Group = "Walls",
                    });
                }
            }

            void AddCorner(string p_label, Vector3 p_point, Vector3 p_normalA, Vector3 p_normalB)
            {
                // The corner's arm normals are local -z and +x; find the yaw that maps them onto this corner's walls.
                Quaternion rot = Quaternion.identity;
                for (int i = 0; i < 4; i++)
                {
                    Quaternion q = Quaternion.Euler(0f, i * 90f, 0f);
                    Vector3 back = q * Vector3.back, right = q * Vector3.right;
                    if ((Close(back, p_normalA) && Close(right, p_normalB)) || (Close(back, p_normalB) && Close(right, p_normalA)))
                    {
                        rot = q;
                        break;
                    }
                }
                Vector3 pivot = p_point - rot * InnerLinesLocal;
                for (int row = 1; row <= rows; row++)
                {
                    pivot.y = BaseY + (row - 1) * rowHeight;
                    specs.Add(new Spec
                    {
                        Prefab = _kitInnerCorner, Name = row == 1 ? "Inner Corner " + p_label : $"Inner Corner {p_label} (Row {row})", Position = pivot, Rotation = rot,
                        Scale = new Vector3(1f, row == rows ? topScale : 1f, 1f), Layer = wallLayer, Group = "Walls",
                    });
                }
            }
        }

        private static bool Close(Vector3 p_a, Vector3 p_b) => (p_a - p_b).sqrMagnitude < 0.01f;

        private bool TryPlanInsert(Ray p_ray, out InsertPlan p_plan)
        {
            p_plan = null;
            _status = null;
            if (_current == null) return false;

            Transform run = ResolveTarget(_hoverObject);
            if (run == null) return false;
            ArrayModifier[] mods = run.GetComponents<ArrayModifier>();
            if (mods.Length != 1 || !TryGetSteps(mods, out Vector3[] steps))
            {
                _status = "Insert: hover a single wall run (one ArrayModifier).";
                return false;
            }

            Vector3 step = steps[0];
            if (step.x <= 0.001f || Mathf.Abs(step.y) > 0.001f || Mathf.Abs(step.z) > 0.001f)
            {
                _status = "Insert: that run doesn't run along its local x.";
                return false;
            }

            PieceInfo source = PieceInfo.Get(mods[0].Prefab);
            PieceInfo piece = PieceInfo.Get(_current);
            Vector3 start = run.TransformPoint(new Vector3(source.Bounds.min.x, 0f, 0f));
            Vector3 stepWorld = run.TransformVector(step);
            float stepLength = stepWorld.magnitude;
            Vector3 dir = stepWorld / stepLength;
            float total = stepLength * mods[0].Count;
            // Opening width: the piece's length, snapped to the grid when a frame overhangs it a little.
            float g = Mathf.Max(0.01f, _gridSize);
            float width = piece.Bounds.size.x;
            float gridWidth = Mathf.Max(g, Mathf.Round(width / g) * g);
            if (Mathf.Abs(gridWidth - width) < 0.25f * g) width = gridWidth;
            if (width > total + 0.01f)
            {
                _status = $"Insert: {_current.name} ({width:0.##} m) is longer than the run ({total:0.##} m).";
                return false;
            }

            // Where on the run the mouse points: intersect with the vertical plane through the run's line.
            var plane = new Plane(Vector3.Cross(dir, Vector3.up).normalized, start);
            Vector3 hit = plane.Raycast(p_ray, out float d) && d > 0f ? p_ray.GetPoint(d) : _cursor;
            float s = Vector3.Dot(hit - start, dir) - width * 0.5f;
            if (!_free)
            {
                Vector3 snapped = SnapXZ(start + dir * s);
                s = Vector3.Dot(snapped - start, dir);
            }
            s = Mathf.Clamp(s, 0f, total - width);

            p_plan = new InsertPlan
            {
                Run = run, Modifier = mods[0], Piece = _current, Start = start, Dir = dir,
                StepLocal = step.x, SourceMinX = source.Bounds.min.x, Total = total, S = s, W = width,
            };
            return true;
        }

        /// <summary>
        /// Per-modifier offsets (in the run's local space) of a stack of ArrayModifiers, mirroring how ArrayModifier
        /// computes them (relative offsets scale the source bounds; later modifiers copy the previous row).
        /// </summary>
        internal static bool TryGetSteps(ArrayModifier[] p_mods, out Vector3[] p_steps)
        {
            p_steps = new Vector3[p_mods.Length];
            if (p_mods.Length == 0 || p_mods[0].Prefab == null) return false;

            Vector3 size = PieceInfo.Get(p_mods[0].Prefab).Bounds.size;
            for (int i = 0; i < p_mods.Length; i++)
            {
                ArrayModifier m = p_mods[i];
                if (m.ArrayFitType != ArrayModifier.FitType.FixedCount || m.UseObjectOffset || !m.IsUniform) return false;
                Vector3 s = Vector3.zero;
                if (m.UseRelativeOffset) s += Vector3.Scale(size, m.RelativeOffset);
                if (m.UseConstantOffset) s += m.ConstantOffset;
                p_steps[i] = s;
                size += new Vector3(Mathf.Abs(s.x), Mathf.Abs(s.y), Mathf.Abs(s.z)) * (m.Count - 1);
            }
            return true;
        }

        // ------------------------------------------------------------------
        // Drawing
        // ------------------------------------------------------------------

        private Material GhostMaterial
        {
            get
            {
                if (_ghostMaterial != null) return _ghostMaterial;
                Shader shader = Shader.Find("Hidden/Greeny/LevelEditorGhost") ?? Shader.Find("Hidden/Internal-Colored");
                _ghostMaterial = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
                return _ghostMaterial;
            }
        }

        private void DrawGrid()
        {
            if (!_hasCursor) return;
            float g = Mathf.Max(0.01f, _gridSize);
            const int half = 10;
            Vector3 c = SnapXZ(_cursor);
            float y = BaseY + 0.01f;
            Handles.zTest = UnityEngine.Rendering.CompareFunction.LessEqual;
            for (int i = -half; i <= half; i++)
            {
                float fade = 1f - Mathf.Abs(i) / (half + 1f);
                Handles.color = new Color(1f, 1f, 1f, 0.22f * fade);
                Handles.DrawLine(new Vector3(c.x + i * g, y, c.z - half * g), new Vector3(c.x + i * g, y, c.z + half * g));
                Handles.DrawLine(new Vector3(c.x - half * g, y, c.z + i * g), new Vector3(c.x + half * g, y, c.z + i * g));
            }
            Handles.zTest = UnityEngine.Rendering.CompareFunction.Always;
            Handles.color = new Color(0.3f, 0.85f, 1f, 1f);
            float r = g * 0.15f;
            Handles.DrawLine(_cursor + new Vector3(-r, 0.01f, 0f), _cursor + new Vector3(r, 0.01f, 0f));
            Handles.DrawLine(_cursor + new Vector3(0f, 0.01f, -r), _cursor + new Vector3(0f, 0.01f, r));
        }

        private void DrawPreview(bool p_shift, Ray p_ray)
        {
            _status = null;
            if (p_shift || _mode == Mode.Erase)
            {
                Transform target = ResolveTarget(_hoverObject);
                if (target != null)
                {
                    DrawBounds(target, EraseColor);
                    _status = "Erase " + target.name;
                }
                return;
            }

            LevelEditorExtensions.DrawScene(LevelEditorContext.Instance);

            switch (_mode)
            {
                case Mode.Place when IsSurfacePiece(_current) && !LevelEditorExtensions.SuppressesPlacementGhost(LevelEditorContext.Instance):
                    DrawSurfacePreview(p_ray);
                    break;

                case Mode.Place when _current != null && _hasCursor && !LevelEditorExtensions.SuppressesPlacementGhost(LevelEditorContext.Instance):
                {
                    if (!_dragging || !IsRow(_dragStart, _dragEnd))
                    {
                        DrawSpecs(new List<Spec> { SingleSpec(_current, _dragging ? _dragStart : _cursor) }, GhostColor);
                        _status = PlacesSingly(_current) ? $"{_current.name}: click to place" : $"{_current.name}: click to place, drag for a row";
                        break;
                    }
                    Spec spec = RowSpec(_current, _dragStart, _dragEnd);
                    DrawSpecs(new List<Spec> { spec }, GhostColor);
                    float length = spec.Count1 * (spec.Rotation * spec.Offset1).magnitude;
                    _status = $"{spec.Count1} × {_current.name}  ({length:0.##} m)";
                    Handles.Label(_dragEnd + Vector3.up * 3.3f, $"{spec.Count1} · {length:0.##} m", EditorStyles.whiteBoldLabel);
                    break;
                }

                case Mode.Fill when _current != null && _hasCursor:
                {
                    Vector3 a = _dragging ? _dragStart : _cursor, b = _dragging ? _dragEnd : _cursor;
                    Spec spec = FillSpec(_current, _yaw, a, b, BaseY + PieceY(_current));
                    DrawSpecs(new List<Spec> { spec }, GhostColor);
                    _status = $"{spec.Count1} × {Mathf.Max(1, spec.Count2)} {_current.name}";
                    break;
                }

                case Mode.Room when _hasCursor:
                    if (!_dragging)
                    {
                        _status = "Drag a rectangle to paint a room.";
                        break;
                    }
                    List<Spec> room = RoomSpecs(_dragStart, _dragEnd, out string name);
                    DrawSpecs(room, GhostColor);
                    _status = name;
                    break;

                case Mode.Insert:
                    if (TryPlanInsert(p_ray, out InsertPlan plan)) DrawInsert(plan);
                    else _status ??= _current == null ? "Pick a door/window wall piece." : "Hover a wall run to cut " + _current.name + " into it.";
                    break;
            }
        }

        private void DrawInsert(InsertPlan p_plan)
        {
            Quaternion rot = p_plan.Run.rotation;
            PieceInfo piece = PieceInfo.Get(p_plan.Piece);
            Vector3 pivot = InsertPivot(p_plan, piece);
            DrawSpecs(new List<Spec> { new() { Prefab = p_plan.Piece, Position = pivot, Rotation = rot } }, InsertColor);

            Vector3 a = p_plan.Start + p_plan.Dir * p_plan.S, b = a + p_plan.Dir * p_plan.W;
            Handles.color = EraseColor;
            Handles.DrawAAPolyLine(4f, a + Vector3.up * 0.05f, b + Vector3.up * 0.05f);
            Handles.color = InsertColor;
            Handles.DrawAAPolyLine(2f, p_plan.Start + Vector3.up * 0.05f, p_plan.Start + p_plan.Dir * p_plan.Total + Vector3.up * 0.05f);
            float right = p_plan.Total - p_plan.S - p_plan.W;
            _status = $"Insert {p_plan.Piece.name} into {p_plan.Run.name}  ({p_plan.S:0.##} m | {p_plan.W:0.##} m | {right:0.##} m)";
        }

        /// <summary>Inserted pieces are centred on the opening (door-wall pivots are centred; frames may overhang).</summary>
        private static Vector3 InsertPivot(InsertPlan p_plan, PieceInfo p_piece) =>
            p_plan.Start + p_plan.Dir * (p_plan.S + p_plan.W * 0.5f - p_piece.Bounds.center.x);

        private void DrawSpecs(List<Spec> p_specs, Color p_color)
        {
            Material material = GhostMaterial;
            material.SetColor("_Color", p_color);
            int budget = 4000;

            foreach (Spec spec in p_specs)
            {
                PieceInfo info = PieceInfo.Get(spec.Prefab);
                if (info == null) continue;
                Matrix4x4 root = Matrix4x4.TRS(spec.Position, spec.Rotation, spec.Scale);
                int n1 = spec.Array ? spec.Count1 : 1, n2 = spec.Array ? Mathf.Max(1, spec.Count2) : 1;

                if (n1 * n2 * info.Meshes.Count <= budget && material.SetPass(0))
                {
                    for (int i = 0; i < n1; i++)
                    for (int j = 0; j < n2; j++)
                    {
                        Matrix4x4 element = root * Matrix4x4.Translate(spec.Offset1 * i + spec.Offset2 * j);
                        foreach ((Mesh mesh, Matrix4x4 local) in info.Meshes)
                            for (int sub = 0; sub < mesh.subMeshCount; sub++)
                                Graphics.DrawMeshNow(mesh, element * local, sub);
                    }
                    budget -= n1 * n2 * info.Meshes.Count;
                }

                // Outline of the whole run.
                Bounds b = info.Bounds;
                Bounds all = b;
                all.Encapsulate(new Bounds(b.center + spec.Offset1 * (n1 - 1) + spec.Offset2 * (n2 - 1), b.size));
                Handles.matrix = root;
                Handles.color = new Color(p_color.r, p_color.g, p_color.b, 0.9f);
                Handles.DrawWireCube(all.center, all.size);
                if (spec.Layer == WallLayer && spec.Prefab != _kitInnerCorner)
                {
                    // Arrow out of the wall's face (local -z).
                    Vector3 mid = new(all.center.x, 0.05f, b.min.z);
                    Handles.DrawAAPolyLine(3f, mid, mid + Vector3.back * 0.6f);
                    Handles.DrawAAPolyLine(3f, mid + Vector3.back * 0.6f + new Vector3(-0.15f, 0f, 0.15f), mid + Vector3.back * 0.6f, mid + Vector3.back * 0.6f + new Vector3(0.15f, 0f, 0.15f));
                }
                Handles.matrix = Matrix4x4.identity;
            }
        }

        private static void DrawBounds(Transform p_target, Color p_color)
        {
            Renderer[] renderers = p_target.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0) return;
            Bounds b = renderers[0].bounds;
            foreach (Renderer r in renderers) b.Encapsulate(r.bounds);
            Handles.color = p_color;
            Handles.DrawWireCube(b.center, b.size);
            Handles.color = new Color(p_color.r, p_color.g, p_color.b, 0.12f);
            Handles.DrawWireCube(b.center, b.size * 1.01f);
        }

        private string[] _hudLines = new string[4];
        private string _hudKey;
        private static GUIStyle s_hudStyle;

        /// <summary>Scene repaint: refresh the status overlay only when its text changed (repainting it every frame would loop).</summary>
        private void DrawHud(SceneView p_view)
        {
            string piece = _mode == Mode.Select ? $"{SelectedTargets().Count} selected"
                : _mode == Mode.Room ? "Room Kit"
                : _current != null ? _current.name : "<color=#ff8080>no piece selected</color>";
            _hudLines[0] = $"<b>LEVEL EDITOR</b>  ·  {_mode}  ·  {piece}";
            _hudLines[1] = $"yaw {_yaw:0}°{(_flip ? " (flipped)" : "")}  ·  {(_snapSurface && _surfaceY.HasValue ? "floor" : "level")} y {BaseY:0.##}  ·  grid {_gridSize:0.##} m{(_free ? "  ·  <color=#ffd060>FREE</color>" : "")}";
            _hudLines[2] = _status ?? "";
            _hudLines[3] = _mode == Mode.Select
                ? "<color=#a0a0a0>LMB select/drag-move · double-click: piece of a run · palette click: swap · Shift/Ctrl+LMB add · R rotate · F 180° · V vent hole at mouse</color>"
                : "<color=#a0a0a0>LMB place · drag row · Shift+LMB erase · R rotate · F flip · 1–6 mode · [ ] piece · PgUp/PgDn level · I pick · Ctrl free · Esc back to Select</color>";

            string key = string.Join("\n", _hudLines);
            if (key == _hudKey) return;
            _hudKey = key;
            LevelEditorStatusOverlay.RepaintAll();
        }

        /// <summary>Body of the status overlay (movable / dockable like any Scene view overlay).</summary>
        internal void DrawHudGUI(float p_width)
        {
            s_hudStyle ??= new GUIStyle(EditorStyles.miniLabel) { richText = true, wordWrap = true, normal = { textColor = Color.white } };
            if (_hudKey == null) return;
            foreach (string line in _hudLines)
                if (!string.IsNullOrEmpty(line))
                    GUILayout.Label(line, s_hudStyle, GUILayout.MaxWidth(p_width));
        }

        // ------------------------------------------------------------------
        // Array resize handles (any selected run, whichever tool is active; hooked up by LevelEditorTool)
        // ------------------------------------------------------------------

        internal static void DrawArrayHandles()
        {
            if (EditorApplication.isPlaying || (s_instance != null && (s_instance._dragging || s_instance._moving))) return;
            var done = new HashSet<Transform>();
            int shown = 0;
            foreach (Transform selected in Selection.transforms)
            {
                Transform run = selected.GetComponent<ArrayModifier>() != null ? selected : ResolveTarget(selected.gameObject);
                if (run == null || !done.Add(run) || ++shown > 16) continue;
                ArrayModifier[] mods = run.GetComponents<ArrayModifier>();
                if (mods.Length == 0 || !TryGetSteps(mods, out Vector3[] steps)) continue;
                DrawRunHandles(run, mods, steps);
            }
        }

        private static void DrawRunHandles(Transform p_run, ArrayModifier[] p_mods, Vector3[] p_steps)
        {
            Vector3 center = PieceInfo.Get(p_mods[0].Prefab).Bounds.center;
            Vector3 mid = center;
            for (int j = 0; j < p_mods.Length; j++) mid += p_steps[j] * (p_mods[j].Count - 1) * 0.5f;

            for (int k = 0; k < p_mods.Length; k++)
            {
                Vector3 step = p_steps[k];
                if (step.sqrMagnitude < 1e-6f) continue;
                int count = p_mods[k].Count;
                Vector3 first = mid - step * (count - 1) * 0.5f; // centre of the first element along k
                Vector3 last = first + step * (count - 1);

                Vector3 stepWorld = p_run.TransformVector(step);
                float length = stepWorld.magnitude;
                Vector3 dir = stepWorld / length;
                Handles.color = k == 0 ? new Color(1f, 0.6f, 0.15f) : new Color(0.3f, 0.85f, 1f);

                // Far end: grows/shrinks the run.
                Vector3 far = p_run.TransformPoint(last + step * 0.5f);
                float size = HandleUtility.GetHandleSize(far) * 0.16f;
                EditorGUI.BeginChangeCheck();
                Vector3 moved = Handles.Slider(far, dir, size, Handles.ConeHandleCap, 0f);
                if (EditorGUI.EndChangeCheck())
                {
                    int next = Mathf.Max(1, Mathf.RoundToInt(Vector3.Dot(moved - p_run.TransformPoint(first), dir) / length + 0.5f));
                    if (next != count) SetCount(p_mods, k, next);
                }

                // Near end: grows/shrinks from the start (moves the run's pivot).
                Vector3 near = p_run.TransformPoint(first - step * 0.5f);
                EditorGUI.BeginChangeCheck();
                Vector3 movedNear = Handles.Slider(near, -dir, size, Handles.ConeHandleCap, 0f);
                if (EditorGUI.EndChangeCheck())
                {
                    int next = Mathf.Max(1, Mathf.RoundToInt(Vector3.Dot(p_run.TransformPoint(last) - movedNear, dir) / length + 0.5f));
                    if (next != count)
                    {
                        Undo.RecordObject(p_run, "Resize Array");
                        p_run.position -= stepWorld * (next - count);
                        SetCount(p_mods, k, next);
                    }
                }

                Handles.Label(far + Vector3.up * size * 2f, $"{count} ({count * length:0.##} m)", EditorStyles.whiteMiniLabel);
            }
        }

        private static void SetCount(ArrayModifier[] p_mods, int p_index, int p_count)
        {
            var so = new SerializedObject(p_mods[p_index]);
            so.FindProperty("_count").intValue = p_count;
            so.ApplyModifiedProperties();
            p_mods[0].Rebuild();
        }

        // ------------------------------------------------------------------
        // Targets
        // ------------------------------------------------------------------

        /// <summary>
        /// The object a click on <paramref name="p_picked"/> acts on: the run (ArrayModifier owner) when it is a
        /// generated array element, else the outermost prefab instance, else the object itself.
        /// </summary>
        private static Transform ResolveTarget(GameObject p_picked)
        {
            if (p_picked == null) return null;
            Transform run = null;
            for (Transform t = p_picked.transform; t != null; t = t.parent)
                if (t.name.StartsWith(GeneratedRootPrefix) && t.parent != null) run = t.parent;
            if (run != null) return run;

            Transform extension = LevelEditorExtensions.ResolveTarget(p_picked);
            if (extension != null) return extension;

            GameObject root = PrefabUtility.GetOutermostPrefabInstanceRoot(p_picked);
            return root != null ? root.transform : p_picked.transform;
        }
    }
}
