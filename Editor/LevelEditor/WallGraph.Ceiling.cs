using System.Collections.Generic;
using UnityEngine;

namespace Greeny.Editor.LevelEditing
{
    /// <summary>A door/window/vent wall piece in the perimeter of a room.</summary>
    internal sealed class RoomOpening
    {
        public Transform T;
        public bool AlongX;
        public float Line;           // wall line on the perpendicular axis
        public float Lo, Hi;         // extent along the wall
        public float Top;            // world Y of the piece's top
        public Vector3 Normal;       // direction the wall faces (into the room)
    }

    /// <summary>
    /// What a ceiling holds up: the wall rows around its footprint (base row, upper rows, corners), the openings in
    /// them and the fixtures that hang from it. Derived from the open scene, never stored.
    /// </summary>
    /// <summary>An axis-aligned room outline in world XZ.</summary>
    internal struct RoomRect
    {
        public float MinX, MaxX, MinZ, MaxZ;
        public float Min(bool p_alongX) => p_alongX ? MinZ : MinX;   // edge on the axis perpendicular to a wall
        public float Max(bool p_alongX) => p_alongX ? MaxZ : MaxX;
        public float Lo(bool p_alongX) => p_alongX ? MinX : MinZ;    // extent along a wall
        public float Hi(bool p_alongX) => p_alongX ? MaxX : MaxZ;

        public bool Contains(Vector3 p_p, float p_margin) =>
            p_p.x >= MinX - p_margin && p_p.x <= MaxX + p_margin && p_p.z >= MinZ - p_margin && p_p.z <= MaxZ + p_margin;
    }

    internal sealed class CeilingRoom
    {
        public WallFill Ceiling;
        public RoomRect Rect;        // the walls' outline (the ceiling's tiles may stop short of it or overhang it)
        public float FloorY, CeilingY;
        public float RowHeight = 3f;
        public readonly List<WallRun> Base = new();
        public readonly List<WallRun> Tiers = new();
        public readonly List<WallCorner> Corners = new();
        public readonly List<WallCorner> CornerTiers = new();
        public readonly List<RoomOpening> Openings = new();
        public readonly List<Transform> Fixtures = new();

        public float Height => CeilingY - FloorY;
        public float MinX => Rect.MinX;
        public float MaxX => Rect.MaxX;
        public float MinZ => Rect.MinZ;
        public float MaxZ => Rect.MaxZ;
        public Vector3 Center => new((MinX + MaxX) * 0.5f, CeilingY, (MinZ + MaxZ) * 0.5f);
    }

    internal static partial class WallGraph
    {
        internal const float PerimeterTol = 0.3f;
        /// <summary>How far a wall line may sit from the ceiling's edge and still bound the room (a tile short or long).</summary>
        private const float WallReach = 1.5f;

        /// <summary>The room a selected transform holds up the ceiling of (the ceiling fill itself or one of its tiles).</summary>
        internal static CeilingRoom CeilingFor(Transform p_t)
        {
            if (p_t == null) return null;
            Refresh(p_t.gameObject.scene);
            foreach (WallFill f in s_fills)
                if ((f.T == p_t || p_t.IsChildOf(f.T)) && IsCeiling(f)) return BuildRoom(f);
            return null;
        }

        private static bool IsCeiling(WallFill p_fill) =>
            LevelEditor.IsCeilingTile(p_fill.Mods[0].Prefab) || FloorBelow(p_fill) != null;

        private static bool SameFootprint(WallFill p_a, WallFill p_b) =>
            Mathf.Abs(p_a.MinX - p_b.MinX) < 0.35f && Mathf.Abs(p_a.MaxX - p_b.MaxX) < 0.35f &&
            Mathf.Abs(p_a.MinZ - p_b.MinZ) < 0.35f && Mathf.Abs(p_a.MaxZ - p_b.MaxZ) < 0.35f;

        private static WallFill FloorBelow(WallFill p_fill)
        {
            WallFill best = null;
            foreach (WallFill o in s_fills)
                if (o != p_fill && o.Y < p_fill.Y - 0.5f && SameFootprint(o, p_fill) && (best == null || o.Y > best.Y)) best = o;
            return best;
        }

        /// <summary>Does this wall run face into the room from one of its edges?</summary>
        private static bool OnPerimeter(WallRun p_run, RoomRect p_rect)
        {
            if (Mathf.Min(p_run.Hi, p_rect.Hi(p_run.AlongX)) - Mathf.Max(p_run.Lo, p_rect.Lo(p_run.AlongX)) < MinOverlap) return false;
            float facing = p_run.AlongX ? p_run.Normal.z : p_run.Normal.x;
            return (Mathf.Abs(p_run.Line - p_rect.Min(p_run.AlongX)) <= PerimeterTol && facing > 0f) ||
                   (Mathf.Abs(p_run.Line - p_rect.Max(p_run.AlongX)) <= PerimeterTol && facing < 0f);
        }

        /// <summary>
        /// The room's outline from its walls: per side, the inward-facing wall line closest to the ceiling's edge.
        /// Floors and ceilings tile in whole pieces, so on rooms whose size isn't a multiple of the tile the ceiling
        /// stops short of a wall or overhangs it; the walls are what the room really is.
        /// </summary>
        private static RoomRect WallRect(WallFill p_ceiling, WallFill p_floor)
        {
            var rect = new RoomRect { MinX = p_ceiling.MinX, MaxX = p_ceiling.MaxX, MinZ = p_ceiling.MinZ, MaxZ = p_ceiling.MaxZ };
            float minX = Side(false, p_ceiling.MinX, 1f), maxX = Side(false, p_ceiling.MaxX, -1f);
            float minZ = Side(true, p_ceiling.MinZ, 1f), maxZ = Side(true, p_ceiling.MaxZ, -1f);
            if (maxX - minX > 0.5f) { rect.MinX = minX; rect.MaxX = maxX; }
            if (maxZ - minZ > 0.5f) { rect.MinZ = minZ; rect.MaxZ = maxZ; }
            return rect;

            float Side(bool p_alongX, float p_edge, float p_inward)
            {
                float best = p_edge, bestDist = WallReach;
                float lo = p_alongX ? p_ceiling.MinX : p_ceiling.MinZ, hi = p_alongX ? p_ceiling.MaxX : p_ceiling.MaxZ;
                foreach (WallRun r in s_runs)
                {
                    if (r.Tier || r.AlongX != p_alongX || (p_alongX ? r.Normal.z : r.Normal.x) * p_inward <= 0f) continue;
                    if (r.Bottom > p_ceiling.Y - 0.5f || (p_floor != null ? r.Bottom < p_floor.Y - PerimeterTol : r.Bottom < p_ceiling.Y - 15f)) continue;
                    if (Mathf.Min(r.Hi, hi) - Mathf.Max(r.Lo, lo) < MinOverlap) continue;
                    float d = Mathf.Abs(r.Line - p_edge);
                    if (d < bestDist) { bestDist = d; best = r.Line; }
                }
                return best;
            }
        }

        /// <summary>A fill or wall from another floor that a ceiling at <paramref name="p_newCeilingY"/> would run into.</summary>
        internal static string BlockerAbove(CeilingRoom p_room, float p_newCeilingY)
        {
            RoomRect c = p_room.Rect;
            foreach (WallFill f in s_fills)
            {
                if (f == p_room.Ceiling || f.Y <= p_room.CeilingY + 0.05f || f.Y >= p_newCeilingY + 0.05f) continue;
                if (f.MinX < c.MaxX - 0.1f && f.MaxX > c.MinX + 0.1f && f.MinZ < c.MaxZ - 0.1f && f.MaxZ > c.MinZ + 0.1f)
                    return $"{f.T.name} is in the way ({f.Y - p_room.FloorY:0.##} m up).";
            }
            foreach (WallRun r in s_runs)
            {
                if (r.Bottom < p_room.CeilingY - 0.1f || r.Bottom >= p_newCeilingY - 0.05f || p_room.Base.Contains(r) || p_room.Tiers.Contains(r)) continue;
                if (r.Line > c.Min(r.AlongX) + 0.4f && r.Line < c.Max(r.AlongX) - 0.4f &&
                    Mathf.Min(r.Hi, c.Hi(r.AlongX)) - Mathf.Max(r.Lo, c.Lo(r.AlongX)) > MinOverlap)
                    return $"{r.T.name} is in the way ({r.Bottom - p_room.FloorY:0.##} m up).";
            }
            return null;
        }

        private static CeilingRoom BuildRoom(WallFill p_ceiling)
        {
            var room = new CeilingRoom { Ceiling = p_ceiling, CeilingY = p_ceiling.Y };
            WallFill below = FloorBelow(p_ceiling);
            room.Rect = WallRect(p_ceiling, below);
            RoomRect rect = room.Rect;

            var candidates = new List<WallRun>();
            float lowest = float.MaxValue;
            foreach (WallRun r in s_runs)
            {
                if (r.Tier || r.Bottom > room.CeilingY - 0.5f || !OnPerimeter(r, rect)) continue;
                if (below != null && r.Bottom < below.Y - PerimeterTol) continue;
                candidates.Add(r);
                lowest = Mathf.Min(lowest, r.Bottom);
            }
            room.FloorY = below != null ? below.Y : candidates.Count > 0 ? lowest : room.CeilingY - 3f;
            foreach (WallRun r in candidates)
                if (Mathf.Abs(r.Bottom - room.FloorY) <= PerimeterTol) room.Base.Add(r);
            if (room.Base.Count > 0) room.RowHeight = Mathf.Max(0.5f, PieceInfo.Get(room.Base[0].Mod.Prefab).Bounds.size.y);

            // Openings first: upper rows rest on them as much as on the base runs.
            var supports = new List<(float Top, float Lo, float Hi, WallRun Run)>();
            foreach (WallRun r in room.Base) supports.Add((r.Top, r.Lo, r.Hi, r));
            for (int i = 0; i < s_pieces.Count; i++)
            {
                Transform t = s_pieces[i];
                Bounds b = s_pieceBounds[i];
                if (Mathf.Abs(b.min.y - room.FloorY) > 0.5f) continue;
                if (b.max.y - room.FloorY < 0.75f * room.RowHeight) continue; // a vent or fitting inside a wall, not a wall module
                if (!TryPerimeterSide(rect, b.center, out bool alongX, out float line, out Vector3 normal)) continue;
                var opening = new RoomOpening
                {
                    T = t, AlongX = alongX, Line = line, Normal = normal, Top = b.max.y,
                    Lo = alongX ? b.min.x : b.min.z, Hi = alongX ? b.max.x : b.max.z,
                };
                room.Openings.Add(opening);
                supports.Add((opening.Top, opening.Lo, opening.Hi, null));
            }

            bool grew = true;
            while (grew)
            {
                grew = false;
                foreach (WallRun r in s_runs)
                {
                    if (!r.Tier || room.Tiers.Contains(r) || !OnPerimeter(r, rect)) continue;
                    bool supported = false;
                    foreach ((float top, float lo, float hi, _) in supports)
                        if (Mathf.Abs(top - r.Bottom) <= 0.15f && Mathf.Min(hi, r.Hi) - Mathf.Max(lo, r.Lo) >= MinOverlap) { supported = true; break; }
                    if (!supported) continue;
                    room.Tiers.Add(r);
                    supports.Add((r.Top, r.Lo, r.Hi, r));
                    grew = true;
                }
            }

            Vector3 center = room.Center;
            foreach (WallCorner c in s_corners)
            {
                if (Mathf.Abs(c.Bottom - room.FloorY) > PerimeterTol || c.Bottom > room.CeilingY - 0.5f) continue;
                if (!rect.Contains(c.P, 0.4f) || rect.Contains(c.P, -0.4f)) continue;
                Vector3 toCenter = center - c.P;
                if (!c.Convex && (Vector3.Dot(toCenter, c.N1) <= 0f || Vector3.Dot(toCenter, c.N2) <= 0f)) continue;
                room.Corners.Add(c);
            }
            foreach (WallCorner t in s_cornerTiers)
                foreach (WallCorner c in room.Corners)
                    if (Mathf.Abs(t.P.x - c.P.x) <= 0.2f && Mathf.Abs(t.P.z - c.P.z) <= 0.2f && Vector3.Dot(t.N1, c.N1) > 0.99f && Vector3.Dot(t.N2, c.N2) > 0.99f)
                    {
                        room.CornerTiers.Add(t);
                        break;
                    }

            foreach (Transform t in s_lights)
                if (rect.Contains(t.position, 0.1f) && Mathf.Abs(t.position.y - room.CeilingY) <= 0.5f && !t.IsChildOf(p_ceiling.T)) room.Fixtures.Add(t);
            foreach (Transform t in s_cutters)
                if (rect.Contains(t.position, 0.1f) && Mathf.Abs(t.position.y - room.CeilingY) <= 0.6f) room.Fixtures.Add(t);
            return room;
        }

        /// <summary>The footprint edge a point lies on (within tolerance) and the direction a wall on it faces.</summary>
        private static bool TryPerimeterSide(RoomRect p_fill, Vector3 p_p, out bool p_alongX, out float p_line, out Vector3 p_normal)
        {
            p_alongX = false; p_line = 0f; p_normal = Vector3.zero;
            if (!p_fill.Contains(p_p, PerimeterTol)) return false;
            float best = PerimeterTol;
            var edges = new (bool X, float Edge, float Value, Vector3 N)[]
            {
                (true, p_fill.MinZ, p_p.z, Vector3.forward), (true, p_fill.MaxZ, p_p.z, Vector3.back),
                (false, p_fill.MinX, p_p.x, Vector3.right), (false, p_fill.MaxX, p_p.x, Vector3.left),
            };
            foreach (var e in edges)
            {
                float d = Mathf.Abs(e.Edge - e.Value);
                if (d > best) continue;
                best = d; p_alongX = e.X; p_line = e.Edge; p_normal = e.N;
            }
            return p_normal != Vector3.zero;
        }
    }
}
