using System.Collections.Generic;
using Greeny.Utilities.Modifiers;
using UnityEditor;
using UnityEngine;

namespace Greeny.Editor.LevelEditing
{
    /// <summary>A planned push/pull of a <see cref="WallChain"/>: validated up front, applied as one undo step.</summary>
    internal sealed class WallMovePlan
    {
        public struct Resize { public WallRun Run; public int Count; public float Scale; public Vector3 Pivot; public float Lo, Hi; }
        public struct FillOp { public WallFill Fill; public int ModIndex; public int Count; public Vector3 Position; public float Min, Max; }

        public WallChain Chain;
        public float Delta;
        public bool Valid = true;
        public string Message;
        public readonly List<Transform> Moves = new();
        public readonly List<Resize> Resizes = new();
        public readonly List<FillOp> Fills = new();

        public string Summary =>
            $"Move {Delta:0.##} m: {Chain.Runs.Count} walls, {Chain.Corners.Count} corners, {Fills.Count} floor/ceiling, " +
            $"{Chain.Pieces.Count + Chain.Cutters.Count} openings";
    }

    internal static class WallMove
    {
        private const float MinWallLength = 0.4f;

        /// <summary>The smallest sensible drag increment for this chain (the coarsest tile it has to resize).</summary>
        internal static float SnapStep(WallChain p_chain, float p_grid)
        {
            float step = Mathf.Max(0.05f, p_grid);
            foreach (FillEdge e in p_chain.Fills) step = Mathf.Max(step, e.Tile);
            return step;
        }

        internal static WallMovePlan Plan(WallChain p_chain, float p_delta)
        {
            var plan = new WallMovePlan { Chain = p_chain, Delta = p_delta };
            if (p_chain.Error != null) return Fail(plan, p_chain.Error);
            if (Mathf.Abs(p_delta) < 0.001f) return Fail(plan, null);

            Vector3 n = p_chain.Normal;
            Vector3 shift = n * p_delta;
            float dPerp = p_chain.AlongX ? shift.z : shift.x;

            foreach (WallRun r in p_chain.Runs) plan.Moves.Add(r.T);
            foreach (WallCorner c in p_chain.Corners) plan.Moves.Add(c.T);
            plan.Moves.AddRange(p_chain.Pieces);
            plan.Moves.AddRange(p_chain.Cutters);

            // Neighbouring walls grow or shrink at the end that touches the moving line.
            var ignore = new HashSet<WallRun>(p_chain.Runs);
            foreach (WallPartner p in p_chain.Partners)
            {
                ignore.Add(p.Run);
                float lo = p.Run.Lo, hi = p.Run.Hi;
                if (p.EndIsHi) hi += dPerp; else lo += dPerp;
                if (hi - lo < MinWallLength) return Fail(plan, $"{p.Run.T.name} would be shorter than {MinWallLength} m.");

                int count = Mathf.Max(1, Mathf.RoundToInt((hi - lo) / p.Run.U));
                float scale = (hi - lo) / (count * p.Run.U);
                float startAlong = p.Run.DirSign > 0f ? lo : hi;
                float pivotAlong = startAlong - p.Run.DirSign * p.Run.MinX * scale;
                Vector3 pivot = p.Run.T.position;
                if (p.Run.AlongX) pivot.x = pivotAlong; else pivot.z = pivotAlong;
                plan.Resizes.Add(new WallMovePlan.Resize { Run = p.Run, Count = count, Scale = scale, Pivot = pivot, Lo = lo, Hi = hi });
            }

            // Floors and ceilings resize by whole tiles (array count), never by scale.
            foreach (FillEdge e in p_chain.Fills)
            {
                float sizeChange = e.MaxEdge ? dPerp : -dPerp;
                float tiles = sizeChange / e.Tile;
                if (Mathf.Abs(tiles - Mathf.Round(tiles)) > 0.02f)
                    return Fail(plan, $"{e.Fill.T.parent?.name}/{e.Fill.T.name} is tiled in {e.Tile:0.##} m steps; move in multiples of that.");

                ArrayModifier mod = e.Fill.Mods[e.ModIndex];
                int count = mod.Count + Mathf.RoundToInt(tiles);
                if (count < 1) return Fail(plan, $"{e.Fill.T.parent?.name}/{e.Fill.T.name} would shrink below one tile.");

                Vector3 pos = e.Fill.T.position;
                if (e.StartEdge) pos += p_chain.PerpAxis * dPerp;
                float min = p_chain.AlongX ? e.Fill.MinZ : e.Fill.MinX, max = p_chain.AlongX ? e.Fill.MaxZ : e.Fill.MaxX;
                if (e.MaxEdge) max += dPerp; else min += dPerp;
                plan.Fills.Add(new WallMovePlan.FillOp { Fill = e.Fill, ModIndex = e.ModIndex, Count = count, Position = pos, Min = min, Max = max });
            }

            WallRun blocker = WallGraph.BlockingRun(p_chain, p_chain.Line + dPerp, ignore);
            if (blocker != null) return Fail(plan, $"Blocked by {blocker.T.name}.");

            plan.Message = plan.Summary;
            return plan;
        }

        private static WallMovePlan Fail(WallMovePlan p_plan, string p_message)
        {
            p_plan.Valid = false;
            p_plan.Message = p_message;
            return p_plan;
        }

        internal static void Apply(WallMovePlan p_plan)
        {
            if (!p_plan.Valid) return;
            Vector3 shift = p_plan.Chain.Normal * p_plan.Delta;

            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Move Wall");

            foreach (Transform t in p_plan.Moves)
            {
                Undo.RecordObject(t, "Move Wall");
                t.position += shift;
            }
            foreach (WallMovePlan.Resize r in p_plan.Resizes)
            {
                Undo.RecordObject(r.Run.T, "Move Wall");
                r.Run.T.position = r.Pivot;
                Vector3 s = r.Run.T.localScale;
                s.x = r.Scale;
                r.Run.T.localScale = s;
                SetCount(r.Run.Mod, r.Count);
            }
            foreach (WallMovePlan.FillOp f in p_plan.Fills)
            {
                Undo.RecordObject(f.Fill.T, "Move Wall");
                f.Fill.T.position = f.Position;
                SetCount(f.Fill.Mods[f.ModIndex], f.Count);
            }

            var rebuilt = new HashSet<ArrayModifier>();
            foreach (WallMovePlan.Resize r in p_plan.Resizes) Rebuild(r.Run.T, rebuilt);
            foreach (WallMovePlan.FillOp f in p_plan.Fills) Rebuild(f.Fill.T, rebuilt);

            Undo.CollapseUndoOperations(group);
            WallGraph.MarkDirty();
        }

        private static void SetCount(ArrayModifier p_mod, int p_count)
        {
            var so = new SerializedObject(p_mod);
            so.FindProperty("_count").intValue = p_count;
            so.ApplyModifiedProperties();
        }

        private static void Rebuild(Transform p_t, HashSet<ArrayModifier> p_done)
        {
            ArrayModifier first = p_t.GetComponent<ArrayModifier>();
            if (first != null && p_done.Add(first)) first.Rebuild();
        }
    }
}
