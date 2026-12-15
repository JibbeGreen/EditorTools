using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Greeny.Editor.LevelEditing
{
    /// <summary>A planned ceiling height change: validated up front, applied as one undo step.</summary>
    internal sealed class CeilingMovePlan
    {
        public struct RowOp { public Transform T; public float Y; public float ScaleY; }
        public struct NewRun { public WallRun Template; public string Name; public Vector3 Position; public float ScaleX, ScaleY; public int Count; }
        public struct NewCorner { public WallCorner Template; public string Name; public Vector3 Position; public float ScaleY; }
        public struct Box { public Vector3 Center, Size; public bool Removed; }

        public CeilingRoom Room;
        public float Delta;
        public float NewHeight;
        public int RowsChange;
        public bool Valid = true;
        public string Message;
        public readonly List<Transform> Moves = new();
        public readonly List<RowOp> Rescales = new();
        public readonly List<NewRun> Creates = new();
        public readonly List<NewCorner> NewCorners = new();
        public readonly List<Transform> Destroys = new();
        public readonly List<Box> Boxes = new();
    }

    /// <summary>
    /// Raises or lowers a room's ceiling. The walls grow by whole rows of the kit wall stacked on top of each other,
    /// with the top row scaled in Y to meet the ceiling; lowering removes or squashes rows again.
    /// </summary>
    internal static class CeilingMove
    {
        private const float MinHeight = 1f, Eps = 0.02f;

        /// <summary>The smallest sensible drag increment.</summary>
        internal static float SnapStep(float p_grid) => Mathf.Max(0.25f, p_grid);

        /// <summary>Rows needed to cover <paramref name="p_avail"/> metres, and the Y scale of the top one.</summary>
        internal static int RowsFor(float p_avail, float p_rowHeight, out float p_topScale)
        {
            p_topScale = 1f;
            if (p_avail <= Eps) return 0;
            int rows = Mathf.Max(1, Mathf.CeilToInt(p_avail / p_rowHeight - Eps));
            p_topScale = Mathf.Clamp((p_avail - (rows - 1) * p_rowHeight) / p_rowHeight, 0.01f, 1f);
            return rows;
        }

        internal static CeilingMovePlan Plan(CeilingRoom p_room, float p_delta)
        {
            var plan = new CeilingMovePlan { Room = p_room, Delta = p_delta };
            if (Mathf.Abs(p_delta) < 0.001f) return Fail(plan, null);
            float h = p_room.RowHeight, floor = p_room.FloorY;
            float height = p_room.Height + p_delta;
            plan.NewHeight = height;
            if (p_room.Base.Count == 0) return Fail(plan, "This ceiling has no wall runs around it to resize.");
            if (height < MinHeight) return Fail(plan, $"The ceiling can't go below {MinHeight:0.#} m.");
            foreach (RoomOpening o in p_room.Openings)
                if (height < o.Top - floor - Eps)
                    return Fail(plan, $"{o.T.name} is {o.Top - floor:0.##} m tall; the ceiling can't go below it.");

            string blocker = FindBlocker(p_room, p_room.CeilingY + p_delta);
            if (blocker != null) return Fail(plan, blocker);

            int oldRows = RowsFor(p_room.Height, h, out _);
            int rows = RowsFor(height, h, out _);
            plan.RowsChange = rows - oldRows;
            var destroyed = new HashSet<Transform>();

            // Base columns: the base run is row 1, upper rows are copies of it.
            foreach (WallRun b in p_room.Base)
            {
                var existing = new List<WallRun>();
                foreach (WallRun t in p_room.Tiers) if (SameColumn(t, b, b.Lo, b.Hi)) existing.Add(t);
                StackRun(plan, b, b.T.position.y, 0f, height, existing, b.Lo, b.Hi, b.T.name, b.Count, b.T.localScale.x, true, destroyed);
            }

            // Above every opening: a plain wall as wide as the piece.
            foreach (RoomOpening o in p_room.Openings)
            {
                WallRun template = TemplateFor(p_room, o);
                if (template == null) return Fail(plan, "No wall run on that side to copy above " + o.T.name + ".");
                float start = o.Top - floor;
                if (Mathf.Abs(start - h) < 0.1f) start = h;
                var existing = new List<WallRun>();
                foreach (WallRun t in p_room.Tiers) if (SameColumn(t, template, o.Lo, o.Hi)) existing.Add(t);

                float width = o.Hi - o.Lo;
                float snapped = Mathf.Round(width * 4f) / 4f;
                if (Mathf.Abs(snapped - width) < 0.15f) width = snapped;
                float mid = (o.Lo + o.Hi) * 0.5f;
                StackRun(plan, template, template.T.position.y, start, height, existing, mid - width * 0.5f, mid + width * 0.5f,
                    $"{template.T.name} (Over {o.T.name}", 0, 1f, false, destroyed);
            }

            // Corners rise with the walls.
            foreach (WallCorner c in p_room.Corners)
            {
                var existing = new List<WallCorner>();
                foreach (WallCorner t in p_room.CornerTiers)
                    if (Mathf.Abs(t.P.x - c.P.x) <= 0.2f && Mathf.Abs(t.P.z - c.P.z) <= 0.2f && Vector3.Dot(t.N1, c.N1) > 0.99f && Vector3.Dot(t.N2, c.N2) > 0.99f) existing.Add(t);
                int count = RowsFor(height, h, out float top);
                for (int k = 1; k <= count; k++)
                {
                    float scale = k == count ? top : 1f;
                    float y = c.T.position.y + (k - 1) * h;
                    if (k == 1) { AddRescale(plan, c.T, y, scale); continue; }
                    WallCorner found = existing.Find(t => Mathf.RoundToInt((t.Bottom - c.Bottom) / h) == k - 1);
                    if (found != null) AddRescale(plan, found.T, y, scale);
                    else
                    {
                        plan.NewCorners.Add(new CeilingMovePlan.NewCorner
                        {
                            Template = c, Name = $"{c.T.name} (Row {k})", ScaleY = scale,
                            Position = new Vector3(c.T.position.x, y, c.T.position.z),
                        });
                        plan.Boxes.Add(new CeilingMovePlan.Box { Center = new Vector3(c.P.x, floor + (k - 1) * h + h * scale * 0.5f, c.P.z), Size = new Vector3(0.4f, h * scale, 0.4f) });
                    }
                }
                foreach (WallCorner t in existing)
                    if (Mathf.RoundToInt((t.Bottom - c.Bottom) / h) >= count && destroyed.Add(t.T))
                    {
                        plan.Destroys.Add(t.T);
                        plan.Boxes.Add(new CeilingMovePlan.Box { Center = new Vector3(t.P.x, (t.Bottom + t.Top) * 0.5f, t.P.z), Size = new Vector3(0.4f, t.Top - t.Bottom, 0.4f), Removed = true });
                    }
            }

            plan.Moves.Add(p_room.Ceiling.T);
            plan.Moves.AddRange(p_room.Fixtures);

            string rowText = plan.RowsChange == 0 ? "" : plan.RowsChange > 0 ? $"+{plan.RowsChange} rows, " : $"{plan.RowsChange} rows, ";
            plan.Message = $"Ceiling {height:0.##} m: {rowText}{plan.Rescales.Count} scaled";
            return plan;
        }

        /// <summary>Stacks rows for one wall column: <paramref name="p_start"/> is the height above the floor the first row stands at.</summary>
        private static void StackRun(CeilingMovePlan p_plan, WallRun p_template, float p_baseY, float p_start, float p_height,
            List<WallRun> p_existing, float p_lo, float p_hi, string p_name, int p_count, float p_scaleX, bool p_baseIsRow1, HashSet<Transform> p_destroyed)
        {
            CeilingRoom room = p_plan.Room;
            float h = room.RowHeight;
            int rows = RowsFor(p_height - p_start, h, out float top);
            float rowZeroY = room.FloorY + p_start;

            for (int k = 1; k <= rows; k++)
            {
                float scale = k == rows ? top : 1f;
                float y = p_baseY + p_start + (k - 1) * h;
                if (k == 1 && p_baseIsRow1) { AddRescale(p_plan, p_template.T, y, scale); continue; }

                WallRun found = p_existing.Find(t => Mathf.RoundToInt((t.Bottom - rowZeroY) / h) == k - 1);
                if (found != null)
                {
                    AddRescale(p_plan, found.T, y, scale);
                    continue;
                }
                p_plan.Creates.Add(NewWall(p_template, p_name, k, y, scale, p_lo, p_hi, p_count, p_scaleX, p_baseIsRow1));
                AddBox(p_plan, p_template, p_lo, p_hi, room.FloorY + p_start + (k - 1) * h, h * scale, false);
            }
            foreach (WallRun t in p_existing)
                if (Mathf.RoundToInt((t.Bottom - rowZeroY) / h) >= rows && p_destroyed.Add(t.T))
                {
                    p_plan.Destroys.Add(t.T);
                    AddBox(p_plan, t, t.Lo, t.Hi, t.Bottom, t.Top - t.Bottom, true);
                }
        }

        private static CeilingMovePlan.NewRun NewWall(WallRun p_template, string p_name, int p_row, float p_y, float p_scaleY,
            float p_lo, float p_hi, int p_count, float p_scaleX, bool p_sameAsTemplate)
        {
            Vector3 position = p_template.T.position;
            position.y = p_y;
            int count = p_count;
            float scaleX = p_scaleX;
            if (!p_sameAsTemplate)
            {
                // A new run as wide as the opening, started at its low edge.
                float width = p_hi - p_lo;
                count = Mathf.Max(1, Mathf.RoundToInt(width / p_template.U));
                scaleX = width / (count * p_template.U);
                float start = p_template.DirSign > 0f ? p_lo : p_hi;
                float along = start - p_template.DirSign * p_template.MinX * scaleX;
                if (p_template.AlongX) position.x = along; else position.z = along;
            }
            string name = p_sameAsTemplate ? $"{p_name} (Row {p_row})" : $"{p_name} Row {p_row})";
            return new CeilingMovePlan.NewRun { Template = p_template, Name = name, Position = position, ScaleX = scaleX, ScaleY = p_scaleY, Count = count };
        }

        private static void AddRescale(CeilingMovePlan p_plan, Transform p_t, float p_y, float p_scaleY)
        {
            if (Mathf.Abs(p_t.position.y - p_y) < 1e-3f && Mathf.Abs(p_t.localScale.y - p_scaleY) < 1e-3f) return;
            p_plan.Rescales.Add(new CeilingMovePlan.RowOp { T = p_t, Y = p_y, ScaleY = p_scaleY });
        }

        private static void AddBox(CeilingMovePlan p_plan, WallRun p_run, float p_lo, float p_hi, float p_bottom, float p_size, bool p_removed)
        {
            Vector3 center = p_run.AlongX
                ? new Vector3((p_lo + p_hi) * 0.5f, p_bottom + p_size * 0.5f, p_run.Line)
                : new Vector3(p_run.Line, p_bottom + p_size * 0.5f, (p_lo + p_hi) * 0.5f);
            Vector3 size = p_run.AlongX ? new Vector3(p_hi - p_lo, p_size, 0.2f) : new Vector3(0.2f, p_size, p_hi - p_lo);
            p_plan.Boxes.Add(new CeilingMovePlan.Box { Center = center, Size = size, Removed = p_removed });
        }

        /// <summary>Is <paramref name="p_tier"/> an upper row of the column of <paramref name="p_base"/> spanning lo..hi?</summary>
        private static bool SameColumn(WallRun p_tier, WallRun p_base, float p_lo, float p_hi) =>
            p_tier.AlongX == p_base.AlongX && Mathf.Abs(p_tier.Line - p_base.Line) <= WallGraph.LineTol &&
            Vector3.Dot(p_tier.Normal, p_base.Normal) > 0.5f &&
            Mathf.Min(p_tier.Hi, p_hi) - Mathf.Max(p_tier.Lo, p_lo) >= 0.5f * Mathf.Min(p_hi - p_lo, p_tier.Hi - p_tier.Lo);

        /// <summary>The base run an opening's wall is copied from: same side, nearest along the wall.</summary>
        private static WallRun TemplateFor(CeilingRoom p_room, RoomOpening p_opening)
        {
            WallRun best = null;
            float bestDist = float.MaxValue;
            float mid = (p_opening.Lo + p_opening.Hi) * 0.5f;
            foreach (WallRun r in p_room.Base)
            {
                if (r.AlongX != p_opening.AlongX || Mathf.Abs(r.Line - p_opening.Line) > WallGraph.PerimeterTol || Vector3.Dot(r.Normal, p_opening.Normal) < 0.5f) continue;
                float d = Mathf.Max(0f, Mathf.Max(r.Lo - mid, mid - r.Hi));
                if (d < bestDist) { bestDist = d; best = r; }
            }
            return best;
        }

        /// <summary>Something else (another floor's slab or walls) in the way of the ceiling's new height.</summary>
        private static string FindBlocker(CeilingRoom p_room, float p_newCeilingY)
        {
            if (p_newCeilingY <= p_room.CeilingY) return null;
            return WallGraph.BlockerAbove(p_room, p_newCeilingY);
        }

        private static CeilingMovePlan Fail(CeilingMovePlan p_plan, string p_message)
        {
            p_plan.Valid = false;
            p_plan.Message = p_message;
            return p_plan;
        }

        internal static void Apply(CeilingMovePlan p_plan)
        {
            if (!p_plan.Valid) return;

            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Change Ceiling Height");

            foreach (Transform t in p_plan.Moves)
            {
                Undo.RecordObject(t, "Change Ceiling Height");
                t.position += Vector3.up * p_plan.Delta;
            }
            foreach (CeilingMovePlan.RowOp r in p_plan.Rescales)
            {
                Undo.RecordObject(r.T, "Change Ceiling Height");
                Vector3 p = r.T.position;
                p.y = r.Y;
                r.T.position = p;
                Vector3 s = r.T.localScale;
                s.y = r.ScaleY;
                r.T.localScale = s;
            }

            foreach (CeilingMovePlan.NewRun n in p_plan.Creates)
            {
                Transform source = n.Template.T;
                var go = new GameObject(n.Name);
                Undo.RegisterCreatedObjectUndo(go, "Change Ceiling Height");
                go.transform.SetParent(source.parent, false);
                go.transform.SetPositionAndRotation(n.Position, source.rotation);
                go.transform.localScale = new Vector3(n.ScaleX, n.ScaleY, source.localScale.z);
                go.layer = source.gameObject.layer;
                GameObjectUtility.SetStaticEditorFlags(go, GameObjectUtility.GetStaticEditorFlags(source.gameObject));
                LevelEditor.CloneArray(go, n.Template.Mod, n.Count).Rebuild();
                go.transform.SetSiblingIndex(source.GetSiblingIndex() + 1);
            }
            foreach (CeilingMovePlan.NewCorner n in p_plan.NewCorners)
            {
                Transform source = n.Template.T;
                GameObject prefab = PrefabUtility.GetCorrespondingObjectFromSource(source.gameObject);
                if (prefab == null) continue;
                var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, source.parent);
                Undo.RegisterCreatedObjectUndo(instance, "Change Ceiling Height");
                instance.name = n.Name;
                instance.transform.SetPositionAndRotation(n.Position, source.rotation);
                Vector3 s = source.localScale;
                s.y = n.ScaleY;
                instance.transform.localScale = s;
                if (instance.layer != source.gameObject.layer)
                    foreach (Transform t in instance.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = source.gameObject.layer;
                GameObjectUtility.SetStaticEditorFlags(instance, GameObjectUtility.GetStaticEditorFlags(source.gameObject));
                instance.transform.SetSiblingIndex(source.GetSiblingIndex() + 1);
            }
            foreach (Transform t in p_plan.Destroys)
                if (t != null) Undo.DestroyObjectImmediate(t.gameObject);

            Undo.CollapseUndoOperations(group);
            WallGraph.MarkDirty();
        }
    }
}
