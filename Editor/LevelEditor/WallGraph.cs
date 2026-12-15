using System.Collections.Generic;
using Greeny.Utilities.Modifiers;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Greeny.Editor.LevelEditing
{
    /// <summary>An axis-aligned wall run (one ArrayModifier stepping along local +x) seen as a 2D segment.</summary>
    internal sealed class WallRun
    {
        public Transform T;
        public ArrayModifier Mod;
        public bool AlongX;          // the run extends along world X (its line coordinate is Z), else along Z
        public float Line;           // coordinate of the wall line on the perpendicular axis
        public float Lo, Hi;         // extent along the run's axis
        public float DirSign;        // +1 when local +x points to increasing coordinates
        public Vector3 Normal;       // world direction the wall faces (local -z)
        public int Count;
        public float U;              // unscaled step (local x)
        public float MinX;           // prefab bounds min x (local, unscaled)
        public float Bottom, Top;    // world Y extent of the row
        public bool Tier;            // sits on top of another run or opening (an upper wall row)

        public float Scale => T.localScale.x;
        public float PerpOf(Vector3 p) => AlongX ? p.z : p.x;
        public float AlongOf(Vector3 p) => AlongX ? p.x : p.z;
    }

    internal sealed class WallCorner
    {
        public Transform T;
        public Vector3 P;            // where the two wall lines cross
        public bool Convex;
        public Vector3 N1, N2;       // normals of the two walls the corner joins (local -z and local +x)
        public float Bottom, Top;    // world Y extent

        /// <summary>Direction (from the crossing) in which the arm for a wall with this normal extends.</summary>
        public Vector3 ArmDir(Vector3 p_normal)
        {
            float sign = Convex ? -1f : 1f;
            if (Vector3.Dot(p_normal, N1) > 0.9f) return N2 * sign;
            if (Vector3.Dot(p_normal, N2) > 0.9f) return N1 * sign;
            return Vector3.zero;
        }
    }

    internal sealed class WallFill
    {
        public Transform T;
        public ArrayModifier[] Mods;
        public Vector3[] Steps;      // local offsets per modifier
        public float MinX, MaxX, MinZ, MaxZ; // world footprint
        public float Y => T.position.y;
    }

    /// <summary>A floor/ceiling edge that lies on a moving wall line.</summary>
    internal sealed class FillEdge
    {
        public WallFill Fill;
        public bool MaxEdge;         // the edge on the line is the footprint's max (else min) on the perpendicular axis
        public int ModIndex;         // the modifier stepping along the perpendicular axis
        public bool StartEdge;       // the edge is the array's start (moving it shifts the pivot)
        public float Tile;           // world tile length along the perpendicular axis
    }

    internal struct WallPartner
    {
        public WallRun Run;
        public bool EndIsHi;
    }

    /// <summary>A wall segment between junctions: its runs, back-to-back twins, corners, openings and neighbours.</summary>
    internal sealed class WallChain
    {
        public bool AlongX;
        public float Line;
        public Vector3 Normal;       // facing of the seed run; moving along it is a positive delta
        public float Lo, Hi;         // extent including corner crossings
        public float Y;
        public readonly List<WallRun> Runs = new();
        public readonly List<WallCorner> Corners = new();
        public readonly List<Transform> Pieces = new();
        public readonly List<Transform> Cutters = new();
        public readonly List<Transform> Tiers = new();     // upper-row runs and corners stacked on this chain
        public readonly List<WallRun> TierRuns = new();
        public readonly List<WallPartner> Partners = new();
        public readonly List<FillEdge> Fills = new();
        public string Error;

        public Vector3 Anchor
        {
            get
            {
                float mid = (Lo + Hi) * 0.5f;
                return AlongX ? new Vector3(mid, Y + 1.5f, Line) : new Vector3(Line, Y + 1.5f, mid);
            }
        }

        public Vector3 AlongAxis => AlongX ? Vector3.right : Vector3.forward;
        public Vector3 PerpAxis => AlongX ? Vector3.forward : Vector3.right;
    }

    /// <summary>
    /// Derived connectivity of the walls in the open scene (nothing is stored): runs as segments, the corners
    /// joining them, back-to-back twins, openings, and the floors/ceilings that touch a wall line.
    /// </summary>
    internal static partial class WallGraph
    {
        public const float LineTol = 0.2f, JointTol = 0.35f, CornerReach = 1.3f, MinOverlap = 0.3f;
        private const float MaxGap = 4f;
        private static readonly Vector3 InnerLinesLocal = new(-0.125f, 0f, 0.125f);
        private static readonly Vector3 OuterLinesLocal = new(1f, 0f, 0f);

        private static readonly List<WallRun> s_runs = new();
        private static readonly List<WallCorner> s_corners = new();
        private static readonly List<WallFill> s_fills = new();
        private static readonly List<Transform> s_pieces = new();
        private static readonly List<Bounds> s_pieceBounds = new();
        private static readonly List<WallCorner> s_cornerTiers = new();
        private static readonly List<Transform> s_lights = new();
        private static readonly List<Transform> s_cutters = new();
        private static bool s_dirty = true, s_hooked;
        private static Scene s_scene;

        internal static int Version { get; private set; }
        internal static void MarkDirty() { s_dirty = true; Version++; }

        internal static IReadOnlyList<WallRun> Runs { get { Refresh(); return s_runs; } }

        private static void Refresh() => Refresh(SceneManager.GetActiveScene());

        private static void Refresh(Scene p_scene)
        {
            if (!s_hooked)
            {
                s_hooked = true;
                EditorApplication.hierarchyChanged += MarkDirty;
                Undo.undoRedoPerformed += MarkDirty;
                ArrayModifier.Rebuilt += _ => MarkDirty();
            }
            if (!s_dirty && p_scene == s_scene) return;
            s_dirty = false;
            s_scene = p_scene;
            Scan();
        }

        private static bool IsGenerated(Transform p_t)
        {
            for (Transform t = p_t; t != null; t = t.parent)
                if (t.name.StartsWith("__ArrayGenerated_")) return true;
            return false;
        }

        private static void Scan()
        {
            s_runs.Clear(); s_corners.Clear(); s_fills.Clear(); s_pieces.Clear(); s_cutters.Clear();
            s_pieceBounds.Clear(); s_cornerTiers.Clear(); s_lights.Clear();
            LevelEditorProfile profile = LevelEditorProfile.Active;
            int wallLayer = LevelEditor.WallLayer;

            foreach (ArrayModifier mod in Object.FindObjectsByType<ArrayModifier>(FindObjectsSortMode.None))
            {
                if (mod.gameObject.scene != s_scene || IsGenerated(mod.transform)) continue;
                ArrayModifier[] mods = mod.GetComponents<ArrayModifier>();
                if (mods[0] != mod || mod.Prefab == null || !LevelEditor.TryGetSteps(mods, out Vector3[] steps)) continue;

                if (mod.gameObject.layer == wallLayer && mods.Length == 1) TryAddRun(mod, steps[0]);
                else TryAddFill(mod.transform, mods, steps);
            }

            foreach (Transform t in Object.FindObjectsByType<Transform>(FindObjectsSortMode.None))
            {
                if (t.gameObject.scene != s_scene) continue;
                if (t.name.Contains("Light") && !IsGenerated(t) &&
                    (t.GetComponent<ArrayModifier>() != null || PrefabUtility.IsOutermostPrefabInstanceRoot(t.gameObject)))
                    s_lights.Add(t);
                if (t.gameObject.layer != wallLayer || IsGenerated(t)) continue;
                if (t.GetComponent<ArrayModifier>() != null || !PrefabUtility.IsOutermostPrefabInstanceRoot(t.gameObject)) continue;
                if (TryAddCorner(t, profile)) continue;
                s_pieces.Add(t);
                s_pieceBounds.Add(WorldBounds(t));
            }

            foreach (BooleanModifier cutter in Object.FindObjectsByType<BooleanModifier>(FindObjectsSortMode.None))
                if (cutter.gameObject.scene == s_scene) s_cutters.Add(cutter.transform);

            ClassifyTiers();
        }

        private static Bounds WorldBounds(Transform p_t)
        {
            var b = new Bounds(p_t.position, Vector3.zero);
            bool any = false;
            foreach (Renderer r in p_t.GetComponentsInChildren<Renderer>())
            {
                if (!any) { b = r.bounds; any = true; }
                else b.Encapsulate(r.bounds);
            }
            return b;
        }

        /// <summary>
        /// Upper wall rows: a run that stands on another run, or on an opening piece, of the same wall line. Tier
        /// corners are taken out of the corner list so chains and rooms only ever see the lowest corner.
        /// </summary>
        private static void ClassifyTiers()
        {
            const float tol = 0.15f;
            foreach (WallRun r in s_runs)
            {
                foreach (WallRun o in s_runs)
                {
                    if (o == r || o.AlongX != r.AlongX || Mathf.Abs(o.Line - r.Line) > LineTol || Vector3.Dot(o.Normal, r.Normal) < 0.5f) continue;
                    if (Mathf.Abs(o.Top - r.Bottom) <= tol && Mathf.Min(o.Hi, r.Hi) - Mathf.Max(o.Lo, r.Lo) >= MinOverlap) { r.Tier = true; break; }
                }
                if (r.Tier) continue;
                for (int i = 0; i < s_pieces.Count; i++)
                {
                    Bounds b = s_pieceBounds[i];
                    float perp = r.AlongX ? b.center.z : b.center.x;
                    float lo = r.AlongX ? b.min.x : b.min.z, hi = r.AlongX ? b.max.x : b.max.z;
                    if (Mathf.Abs(perp - r.Line) <= 0.3f && Mathf.Abs(b.max.y - r.Bottom) <= tol && Mathf.Min(hi, r.Hi) - Mathf.Max(lo, r.Lo) >= MinOverlap) { r.Tier = true; break; }
                }
            }

            var tiers = new List<WallCorner>();
            foreach (WallCorner c in s_corners)
                foreach (WallCorner o in s_corners)
                {
                    if (o == c || Mathf.Abs(o.Top - c.Bottom) > tol || Mathf.Abs(o.P.x - c.P.x) > 0.2f || Mathf.Abs(o.P.z - c.P.z) > 0.2f) continue;
                    if (Vector3.Dot(o.N1, c.N1) < 0.99f || Vector3.Dot(o.N2, c.N2) < 0.99f) continue;
                    tiers.Add(c);
                    break;
                }
            foreach (WallCorner c in tiers) { s_corners.Remove(c); s_cornerTiers.Add(c); }
        }

        private static bool Axis(Vector3 p_v, out bool p_x, out float p_sign)
        {
            p_x = Mathf.Abs(p_v.x) > Mathf.Abs(p_v.z);
            float c = p_x ? p_v.x : p_v.z;
            float other = p_x ? p_v.z : p_v.x;
            p_sign = Mathf.Sign(c);
            return Mathf.Abs(c) > 0.98f * p_v.magnitude && Mathf.Abs(other) < 0.1f * p_v.magnitude;
        }

        private static void TryAddRun(ArrayModifier p_mod, Vector3 p_step)
        {
            Transform t = p_mod.transform;
            if (p_step.x < 0.01f || Mathf.Abs(p_step.y) > 1e-3f || Mathf.Abs(p_step.z) > 1e-3f) return;
            Vector3 stepWorld = t.TransformVector(p_step);
            if (!Axis(stepWorld, out bool alongX, out float sign)) return;
            Vector3 n = t.TransformDirection(Vector3.back);
            if (Mathf.Abs(Vector3.Dot(n, stepWorld.normalized)) > 0.1f) return;

            Bounds b = PieceInfo.Get(p_mod.Prefab).Bounds;
            var run = new WallRun
            {
                T = t, Mod = p_mod, AlongX = alongX, DirSign = sign, Count = p_mod.Count, U = p_step.x, MinX = b.min.x,
                Normal = Mathf.Abs(n.x) > Mathf.Abs(n.z) ? new Vector3(Mathf.Sign(n.x), 0f, 0f) : new Vector3(0f, 0f, Mathf.Sign(n.z)),
            };
            run.Line = run.PerpOf(t.position);
            float start = run.AlongOf(t.position) + sign * b.min.x * t.localScale.x;
            float end = start + sign * p_mod.Count * stepWorld.magnitude;
            run.Lo = Mathf.Min(start, end);
            run.Hi = Mathf.Max(start, end);
            run.Bottom = t.position.y + b.min.y * t.localScale.y;
            run.Top = t.position.y + b.max.y * t.localScale.y;
            s_runs.Add(run);
        }

        private static void TryAddFill(Transform p_t, ArrayModifier[] p_mods, Vector3[] p_steps)
        {
            if (p_mods.Length > 2 || p_t.name.Contains("Light")) return;
            Bounds b = PieceInfo.Get(p_mods[0].Prefab).Bounds;
            Vector3 lmin = b.min, lmax = b.max;
            for (int k = 0; k < p_mods.Length; k++)
            {
                if (p_steps[k].sqrMagnitude < 1e-6f) return;
                Vector3 e = p_steps[k] * (p_mods[k].Count - 1);
                lmin += new Vector3(Mathf.Min(e.x, 0f), Mathf.Min(e.y, 0f), Mathf.Min(e.z, 0f));
                lmax += new Vector3(Mathf.Max(e.x, 0f), Mathf.Max(e.y, 0f), Mathf.Max(e.z, 0f));
            }
            var fill = new WallFill { T = p_t, Mods = p_mods, Steps = p_steps, MinX = float.MaxValue, MinZ = float.MaxValue, MaxX = float.MinValue, MaxZ = float.MinValue };
            for (int i = 0; i < 8; i++)
            {
                Vector3 w = p_t.TransformPoint(new Vector3((i & 1) == 0 ? lmin.x : lmax.x, 0f, (i & 2) == 0 ? lmin.z : lmax.z));
                fill.MinX = Mathf.Min(fill.MinX, w.x); fill.MaxX = Mathf.Max(fill.MaxX, w.x);
                fill.MinZ = Mathf.Min(fill.MinZ, w.z); fill.MaxZ = Mathf.Max(fill.MaxZ, w.z);
            }
            // Only flat, axis-aligned floor/ceiling style fills (not rotated by other than 90 degree steps).
            Vector3 f = p_t.forward;
            if (Mathf.Abs(f.y) > 0.01f || (Mathf.Abs(f.x) > 0.01f && Mathf.Abs(f.z) > 0.01f)) return;
            s_fills.Add(fill);
        }

        private static bool TryAddCorner(Transform p_t, LevelEditorProfile p_profile)
        {
            GameObject source = PrefabUtility.GetCorrespondingObjectFromSource(p_t.gameObject);
            bool inner = source != null && (source == p_profile.innerCorner || source.name.Contains("Corner_Inner"));
            bool outer = source != null && (source == p_profile.outerCorner || source.name.Contains("Corner_Outer"));
            if (!inner && !outer) return false;

            Quaternion rot = p_t.rotation;
            Vector3 n1 = rot * Vector3.back, n2 = rot * Vector3.right;
            if (Mathf.Abs(n1.y) > 0.01f || Mathf.Abs(n2.y) > 0.01f) return true; // a corner, but not one we can reason about
            Bounds cb = PieceInfo.Get(source).Bounds;
            s_corners.Add(new WallCorner
            {
                T = p_t, Convex = outer, N1 = n1, N2 = n2,
                Bottom = p_t.position.y + cb.min.y * p_t.localScale.y, Top = p_t.position.y + cb.max.y * p_t.localScale.y,
                P = p_t.position + rot * (outer ? OuterLinesLocal : InnerLinesLocal),
            });
            return true;
        }

        // ------------------------------------------------------------------
        // Resolving a selection
        // ------------------------------------------------------------------

        /// <summary>The wall run a selected transform stands for (the run itself, or the run an opening sits in).</summary>
        internal static WallRun RunFor(Transform p_t)
        {
            if (p_t == null) return null;
            Refresh(p_t.gameObject.scene);
            foreach (WallRun r in s_runs) if (r.T == p_t) return r;
            foreach (WallRun r in s_runs) if (p_t.IsChildOf(r.T)) return r;

            WallRun best = null;
            float bestDist = float.MaxValue;
            foreach (WallRun r in s_runs)
            {
                float perp = Mathf.Abs(r.PerpOf(p_t.position) - r.Line);
                float along = r.AlongOf(p_t.position);
                if (perp > 0.3f || along < r.Lo - 0.6f || along > r.Hi + 0.6f) continue;
                float d = perp + Mathf.Max(0f, Mathf.Max(r.Lo - along, along - r.Hi));
                if (d < bestDist) { bestDist = d; best = r; }
            }
            return best;
        }

        internal static WallChain BuildChain(WallRun p_seed)
        {
            Refresh(p_seed.T.gameObject.scene);
            p_seed = BaseOf(p_seed);
            var chain = new WallChain { AlongX = p_seed.AlongX, Line = p_seed.Line, Normal = p_seed.Normal, Y = p_seed.T.position.y };
            var onLine = new List<WallRun>();
            foreach (WallRun r in s_runs)
                if (r.AlongX == p_seed.AlongX && Mathf.Abs(r.Line - p_seed.Line) <= LineTol && !r.Tier) onLine.Add(r);

            var groups = new List<List<WallRun>>();
            AddGroup(p_seed);
            float lo = float.MaxValue, hi = float.MinValue;
            Extents(ref lo, ref hi);

            // Back-to-back twins: opposite facing, overlapping.
            bool grew = true;
            while (grew)
            {
                grew = false;
                foreach (WallRun r in onLine)
                {
                    if (chain.Runs.Contains(r) || Vector3.Dot(r.Normal, p_seed.Normal) > -0.5f) continue;
                    if (Mathf.Min(r.Hi, hi) - Mathf.Max(r.Lo, lo) < MinOverlap) continue;
                    AddGroup(r);
                    Extents(ref lo, ref hi);
                    grew = true;
                }
            }

            chain.Lo = lo;
            chain.Hi = hi;
            CollectAttachments(chain, onLine);
            CollectTiers(chain);
            return chain;

            void Extents(ref float p_lo, ref float p_hi)
            {
                p_lo = float.MaxValue; p_hi = float.MinValue;
                foreach (WallRun r in chain.Runs) { p_lo = Mathf.Min(p_lo, r.Lo); p_hi = Mathf.Max(p_hi, r.Hi); }
                foreach (WallCorner c in chain.Corners)
                {
                    float a = chain.AlongX ? c.P.x : c.P.z;
                    p_lo = Mathf.Min(p_lo, a); p_hi = Mathf.Max(p_hi, a);
                }
            }

            void AddGroup(WallRun p_start)
            {
                var group = new List<WallRun> { p_start };
                chain.Runs.Add(p_start);
                groups.Add(group);
                for (int side = 0; side < 2; side++)
                {
                    bool atHi = side == 0;
                    while (true)
                    {
                        float end = atHi ? float.MinValue : float.MaxValue;
                        foreach (WallRun r in group) end = atHi ? Mathf.Max(end, r.Hi) : Mathf.Min(end, r.Lo);

                        if (FindJoint(chain, group[0].Normal, atHi, end, chain.Line, out WallCorner corner, out float joint, onLine))
                        {
                            if (corner != null && !chain.Corners.Contains(corner)) chain.Corners.Add(corner);
                            AddPartners(chain, atHi, joint, corner);
                            break;
                        }

                        WallRun next = null;
                        foreach (WallRun r in onLine)
                        {
                            if (chain.Runs.Contains(r) || Vector3.Dot(r.Normal, group[0].Normal) < 0.5f) continue;
                            float gap = atHi ? r.Lo - end : end - r.Hi;
                            if (gap < -0.05f || gap > MaxGap) continue;
                            if (gap > 0.3f && !HasPieceBetween(chain.Line, chain.AlongX, atHi ? end : r.Hi, atHi ? r.Lo : end)) continue;
                            if (next == null || (atHi ? r.Lo < next.Lo : r.Hi > next.Hi)) next = r;
                        }
                        if (next == null) break;
                        group.Add(next);
                        chain.Runs.Add(next);
                    }
                }
            }
        }

        /// <summary>The lowest run of the stack an upper row belongs to (the run itself when it is not stacked).</summary>
        private static WallRun BaseOf(WallRun p_run)
        {
            for (int guard = 0; guard < 16 && p_run.Tier; guard++)
            {
                WallRun below = null;
                foreach (WallRun o in s_runs)
                {
                    if (o == p_run || o.AlongX != p_run.AlongX || Mathf.Abs(o.Line - p_run.Line) > LineTol || Vector3.Dot(o.Normal, p_run.Normal) < 0.5f) continue;
                    if (Mathf.Abs(o.Top - p_run.Bottom) <= 0.15f && Mathf.Min(o.Hi, p_run.Hi) - Mathf.Max(o.Lo, p_run.Lo) >= MinOverlap) { below = o; break; }
                }
                if (below == null) break;
                p_run = below;
            }
            return p_run;
        }

        /// <summary>Upper rows stacked on the chain's runs and openings, plus the corner copies above its corners.</summary>
        private static void CollectTiers(WallChain p_chain)
        {
            var supports = new List<(float Top, float Lo, float Hi)>();
            foreach (WallRun r in p_chain.Runs) supports.Add((r.Top, r.Lo, r.Hi));
            foreach (Transform piece in p_chain.Pieces)
            {
                int i = s_pieces.IndexOf(piece);
                if (i < 0) continue;
                Bounds b = s_pieceBounds[i];
                supports.Add((b.max.y, p_chain.AlongX ? b.min.x : b.min.z, p_chain.AlongX ? b.max.x : b.max.z));
            }

            bool grew = true;
            while (grew)
            {
                grew = false;
                foreach (WallRun r in s_runs)
                {
                    if (!r.Tier || p_chain.TierRuns.Contains(r) || r.AlongX != p_chain.AlongX || Mathf.Abs(r.Line - p_chain.Line) > LineTol) continue;
                    float mid = (r.Lo + r.Hi) * 0.5f;
                    if (mid < p_chain.Lo - 0.1f || mid > p_chain.Hi + 0.1f) continue;
                    bool supported = false;
                    foreach ((float top, float lo, float hi) in supports)
                        if (Mathf.Abs(top - r.Bottom) <= 0.15f && Mathf.Min(hi, r.Hi) - Mathf.Max(lo, r.Lo) >= MinOverlap) { supported = true; break; }
                    if (!supported) continue;
                    p_chain.TierRuns.Add(r);
                    p_chain.Tiers.Add(r.T);
                    supports.Add((r.Top, r.Lo, r.Hi));
                    grew = true;
                }
            }

            foreach (WallCorner t in s_cornerTiers)
                foreach (WallCorner c in p_chain.Corners)
                    if (Mathf.Abs(t.P.x - c.P.x) <= 0.2f && Mathf.Abs(t.P.z - c.P.z) <= 0.2f && Vector3.Dot(t.N1, c.N1) > 0.99f && Vector3.Dot(t.N2, c.N2) > 0.99f)
                    {
                        p_chain.Tiers.Add(t.T);
                        break;
                    }
        }

        private static bool HasPieceBetween(float p_line, bool p_alongX, float p_a, float p_b)
        {
            foreach (Transform t in s_pieces)
            {
                float perp = p_alongX ? t.position.z : t.position.x, along = p_alongX ? t.position.x : t.position.z;
                if (Mathf.Abs(perp - p_line) <= 0.3f && along >= p_a - 0.1f && along <= p_b + 0.1f) return true;
            }
            return false;
        }

        /// <summary>Is there a corner or a perpendicular wall ending this chain at its Hi/Lo side?</summary>
        private static bool FindJoint(WallChain p_chain, Vector3 p_normal, bool p_atHi, float p_end, float p_line, out WallCorner p_corner, out float p_joint, List<WallRun> p_onLine)
        {
            p_corner = null;
            p_joint = 0f;
            Vector3 toChain = p_chain.AlongAxis * (p_atHi ? -1f : 1f);
            foreach (WallCorner c in s_corners)
            {
                float perp = p_chain.AlongX ? c.P.z : c.P.x, along = p_chain.AlongX ? c.P.x : c.P.z;
                if (Mathf.Abs(perp - p_line) > LineTol) continue;
                if (Vector3.Dot(c.ArmDir(p_normal), toChain) < 0.9f) continue;
                float d = p_atHi ? along - p_end : p_end - along;
                if (d < -0.1f || d > CornerReach) continue;
                p_corner = c;
                p_joint = along;
                return true;
            }
            foreach (WallRun r in s_runs)
            {
                if (r.AlongX == p_chain.AlongX) continue;
                float d = p_atHi ? r.Line - p_end : p_end - r.Line;
                if (d < -JointTol || d > JointTol) continue;
                if (Mathf.Min(Mathf.Abs(r.Lo - p_line), Mathf.Abs(r.Hi - p_line)) > JointTol) continue;
                p_joint = r.Line;
                return true;
            }
            return false;
        }

        private static void AddPartners(WallChain p_chain, bool p_atHi, float p_joint, WallCorner p_corner)
        {
            foreach (WallRun r in s_runs)
            {
                if (r.AlongX == p_chain.AlongX || Mathf.Abs(r.Line - p_joint) > LineTol) continue;
                bool endIsHi = Mathf.Abs(r.Hi - p_chain.Line) < Mathf.Abs(r.Lo - p_chain.Line);
                float dist = Mathf.Abs((endIsHi ? r.Hi : r.Lo) - p_chain.Line);
                if (dist > (p_corner != null ? CornerReach : JointTol)) continue;
                if (p_corner != null)
                {
                    // The corner's arm for this wall must point from the crossing into the wall.
                    Vector3 into = p_chain.PerpAxis * (endIsHi ? -1f : 1f);
                    if (Vector3.Dot(p_corner.ArmDir(r.Normal), into) < 0.9f) continue;
                }
                bool dup = false;
                foreach (WallPartner p in p_chain.Partners) if (p.Run == r && p.EndIsHi == endIsHi) dup = true;
                if (!dup) p_chain.Partners.Add(new WallPartner { Run = r, EndIsHi = endIsHi });
            }
        }

        private static void CollectAttachments(WallChain p_chain, List<WallRun> p_onLine)
        {
            // A wall ending mid-run (T-junction) is not supported yet.
            foreach (WallRun r in p_chain.Runs)
                foreach (WallRun o in s_runs)
                {
                    if (o.AlongX == p_chain.AlongX) continue;
                    if (o.Line > r.Lo + JointTol && o.Line < r.Hi - JointTol &&
                        Mathf.Min(Mathf.Abs(o.Lo - p_chain.Line), Mathf.Abs(o.Hi - p_chain.Line)) <= JointTol)
                        p_chain.Error = "A wall joins this one in the middle (T-junction); split it first.";
                }

            float lo = p_chain.Lo - 0.1f, hi = p_chain.Hi + 0.1f;
            foreach (Transform t in s_pieces)
            {
                float perp = p_chain.AlongX ? t.position.z : t.position.x, along = p_chain.AlongX ? t.position.x : t.position.z;
                if (Mathf.Abs(perp - p_chain.Line) <= 0.3f && along >= lo && along <= hi) p_chain.Pieces.Add(t);
            }
            foreach (Transform t in s_cutters)
            {
                float perp = p_chain.AlongX ? t.position.z : t.position.x, along = p_chain.AlongX ? t.position.x : t.position.z;
                if (Mathf.Abs(perp - p_chain.Line) <= 0.6f && along >= lo && along <= hi) p_chain.Cutters.Add(t);
            }

            foreach (WallFill f in s_fills)
            {
                float pMin = p_chain.AlongX ? f.MinZ : f.MinX, pMax = p_chain.AlongX ? f.MaxZ : f.MaxX;
                float aMin = p_chain.AlongX ? f.MinX : f.MinZ, aMax = p_chain.AlongX ? f.MaxX : f.MaxZ;
                bool onMax = Mathf.Abs(pMax - p_chain.Line) <= LineTol, onMin = Mathf.Abs(pMin - p_chain.Line) <= LineTol;
                if (onMax == onMin) continue; // not touching, or thinner than the tolerance
                if (Mathf.Min(aMax, p_chain.Hi) - Mathf.Max(aMin, p_chain.Lo) < MinOverlap) continue;
                if (aMin < p_chain.Lo - LineTol || aMax > p_chain.Hi + LineTol)
                {
                    p_chain.Error = $"{FillName(f)} extends past this wall; it can't be resized with it.";
                    continue;
                }

                // The modifier stepping along the perpendicular axis.
                int index = -1;
                float tile = 0f, sign = 0f;
                for (int k = 0; k < f.Mods.Length; k++)
                {
                    Vector3 w = f.T.TransformVector(f.Steps[k]);
                    float c = p_chain.AlongX ? w.z : w.x;
                    if (Mathf.Abs(c) > 0.9f * w.magnitude) { index = k; tile = Mathf.Abs(c); sign = Mathf.Sign(c); }
                }
                if (index < 0)
                {
                    p_chain.Error = $"{FillName(f)} is only one tile thick that way; add a row first.";
                    continue;
                }
                p_chain.Fills.Add(new FillEdge { Fill = f, MaxEdge = onMax, ModIndex = index, Tile = tile, StartEdge = onMax ? sign < 0f : sign > 0f });
            }
        }

        private static string FillName(WallFill p_f) => p_f.T.parent != null ? p_f.T.parent.name + "/" + p_f.T.name : p_f.T.name;

        /// <summary>Every wall run that is not part of the move and that a line at <paramref name="p_line"/> would collide with.</summary>
        internal static WallRun BlockingRun(WallChain p_chain, float p_line, HashSet<WallRun> p_ignore)
        {
            foreach (WallRun r in s_runs)
            {
                if (r.Tier || r.AlongX != p_chain.AlongX || p_ignore.Contains(r) || Mathf.Abs(r.Line - p_line) > LineTol) continue;
                if (Mathf.Min(r.Hi, p_chain.Hi) - Mathf.Max(r.Lo, p_chain.Lo) > MinOverlap) return r;
            }
            return null;
        }
    }
}
