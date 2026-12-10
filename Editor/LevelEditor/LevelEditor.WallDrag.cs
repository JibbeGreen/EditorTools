using UnityEditor;
using UnityEngine;

namespace Greeny.Editor.LevelEditing
{
    internal sealed partial class LevelEditor
    {
        // Push/pull arrows for the selected wall (Select mode). Nothing in the scene changes while dragging: the
        // move is planned (and validated) every frame, previewed as outlines, and applied on mouse up.
        private static WallChain s_wallChain;
        private static Transform s_wallChainFor;
        private static int s_wallChainVersion;
        private static bool s_wallDragging;
        private static WallMovePlan s_wallPlan;

        internal static void DrawWallArrows()
        {
            if (EditorApplication.isPlaying || !Painting || s_instance == null || !s_instance.IsSelectMode) { s_wallDragging = false; return; }
            Event e = Event.current;

            if (s_wallDragging)
            {
                if (e.type == EventType.KeyDown && e.keyCode == KeyCode.Escape)
                {
                    s_wallDragging = false;
                    s_wallPlan = null;
                    GUIUtility.hotControl = 0;
                    e.Use();
                    return;
                }
                if (e.rawType == EventType.MouseUp)
                {
                    CommitWallDrag();
                    return;
                }
            }

            Transform sel = Selection.activeTransform;
            if (sel == null) return;
            if (!s_wallDragging && (s_wallChain == null || s_wallChainFor != sel || s_wallChainVersion != WallGraph.Version))
            {
                WallRun run = WallGraph.RunFor(ResolveTarget(sel.gameObject) ?? sel);
                s_wallChain = run != null ? WallGraph.BuildChain(run) : null;
                s_wallChainFor = sel;
                s_wallChainVersion = WallGraph.Version;
            }
            WallChain chain = s_wallChain;
            if (chain == null) return;

            Vector3 n = chain.Normal;
            Vector3 anchor = chain.Anchor;
            float snap = WallMove.SnapStep(chain, s_instance._gridSize);
            Handles.color = new Color(1f, 0.85f, 0.2f);

            for (int side = 1; side >= -1; side -= 2)
            {
                Vector3 dir = n * side;
                Vector3 pos = anchor + dir * 0.5f;
                float size = HandleUtility.GetHandleSize(pos) * 1.5f;
                EditorGUI.BeginChangeCheck();
                Vector3 moved = Handles.Slider(pos, dir, size, Handles.ArrowHandleCap, 0f);
                if (EditorGUI.EndChangeCheck())
                {
                    float d = Mathf.Round(Vector3.Dot(moved - pos, n) / snap) * snap;
                    s_wallDragging = true;
                    s_wallPlan = WallMove.Plan(chain, d);
                }
            }

            if (s_wallDragging && s_wallPlan != null) DrawWallPreview(s_wallPlan);
        }

        private static void CommitWallDrag()
        {
            WallMovePlan plan = s_wallPlan;
            s_wallDragging = false;
            s_wallPlan = null;
            s_wallChain = null; // rebuilt from the changed scene
            if (plan == null || Mathf.Abs(plan.Delta) < 0.001f) return;
            if (!plan.Valid)
            {
                s_instance.SetStatus(plan.Message);
                return;
            }
            WallMove.Apply(plan);
            s_instance.SetStatus(plan.Message);
        }

        private static void DrawWallPreview(WallMovePlan p_plan)
        {
            WallChain c = p_plan.Chain;
            Color color = p_plan.Valid ? new Color(0.2f, 0.9f, 1f) : new Color(1f, 0.25f, 0.2f);
            Handles.color = color;
            float y = c.Y + 0.05f;
            Vector3 shift = c.Normal * p_plan.Delta;

            foreach (WallRun r in c.Runs) DrawRect(r.AlongX, r.Lo, r.Hi, r.Line + (c.AlongX ? shift.z : shift.x), 0.15f, y + 1f);
            foreach (WallMovePlan.Resize r in p_plan.Resizes) DrawRect(r.Run.AlongX, r.Lo, r.Hi, r.Run.Line, 0.15f, y + 1f);
            foreach (WallMovePlan.FillOp f in p_plan.Fills)
            {
                float aMin = c.AlongX ? f.Fill.MinX : f.Fill.MinZ, aMax = c.AlongX ? f.Fill.MaxX : f.Fill.MaxZ;
                Vector3 p0 = c.AlongX ? new Vector3(aMin, f.Fill.T.position.y, f.Min) : new Vector3(f.Min, f.Fill.T.position.y, aMin);
                Vector3 p1 = c.AlongX ? new Vector3(aMax, f.Fill.T.position.y, f.Max) : new Vector3(f.Max, f.Fill.T.position.y, aMax);
                Handles.DrawSolidRectangleWithOutline(new[] { p0, new Vector3(p0.x, p0.y, p1.z), p1, new Vector3(p1.x, p0.y, p0.z) },
                    new Color(color.r, color.g, color.b, 0.12f), color);
            }

            string text = p_plan.Valid ? p_plan.Message : (p_plan.Message ?? "");
            Handles.Label(c.Anchor + Vector3.up * 0.8f, text, EditorStyles.whiteBoldLabel);
        }

        private static void DrawRect(bool p_alongX, float p_lo, float p_hi, float p_line, float p_half, float p_y)
        {
            Vector3 a = p_alongX ? new Vector3(p_lo, p_y, p_line - p_half) : new Vector3(p_line - p_half, p_y, p_lo);
            Vector3 b = p_alongX ? new Vector3(p_hi, p_y, p_line + p_half) : new Vector3(p_line + p_half, p_y, p_hi);
            Handles.DrawWireCube((a + b) * 0.5f, new Vector3(Mathf.Abs(b.x - a.x), 2f, Mathf.Abs(b.z - a.z)));
        }
    }
}
