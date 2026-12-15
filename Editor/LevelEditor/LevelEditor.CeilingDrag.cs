using UnityEditor;
using UnityEngine;

namespace Greeny.Editor.LevelEditing
{
    internal sealed partial class LevelEditor
    {
        // Up/down arrows for a selected ceiling (Select mode). Like the wall arrows, nothing in the scene changes while
        // dragging: the change is planned and validated every frame, previewed as outlines, applied on mouse up.
        private static CeilingRoom s_ceilingRoom;
        private static Transform s_ceilingRoomFor;
        private static int s_ceilingRoomVersion;
        private static bool s_ceilingDragging;
        private static CeilingMovePlan s_ceilingPlan;

        /// <summary>The room whose ceiling the selection stands for, cached until the scene changes.</summary>
        private static CeilingRoom SelectedCeiling()
        {
            Transform sel = Selection.activeTransform;
            if (sel == null) return null;
            if (s_ceilingRoom == null || s_ceilingRoomFor != sel || s_ceilingRoomVersion != WallGraph.Version)
            {
                s_ceilingRoom = WallGraph.CeilingFor(ResolveTarget(sel.gameObject) ?? sel);
                s_ceilingRoomFor = sel;
                s_ceilingRoomVersion = WallGraph.Version;
            }
            return s_ceilingRoom;
        }

        internal static void DrawCeilingArrows()
        {
            if (EditorApplication.isPlaying || !Painting || s_instance == null || !s_instance.IsSelectMode) { s_ceilingDragging = false; return; }
            Event e = Event.current;

            if (s_ceilingDragging)
            {
                if (e.type == EventType.KeyDown && e.keyCode == KeyCode.Escape)
                {
                    s_ceilingDragging = false;
                    s_ceilingPlan = null;
                    GUIUtility.hotControl = 0;
                    e.Use();
                    return;
                }
                if (e.rawType == EventType.MouseUp)
                {
                    CommitCeilingDrag();
                    return;
                }
            }

            CeilingRoom room = s_ceilingDragging && s_ceilingPlan != null ? s_ceilingPlan.Room : SelectedCeiling();
            if (room == null) return;

            float snap = e.control || e.command ? 0.01f : CeilingMove.SnapStep(s_instance._gridSize);
            Vector3 anchor = room.Center;
            Handles.color = new Color(1f, 0.85f, 0.2f);

            for (int side = 1; side >= -1; side -= 2)
            {
                Vector3 dir = Vector3.up * side;
                Vector3 pos = anchor + dir * 0.4f;
                float size = HandleUtility.GetHandleSize(pos) * 1.5f;
                EditorGUI.BeginChangeCheck();
                Vector3 moved = Handles.Slider(pos, dir, size, Handles.ArrowHandleCap, 0f);
                if (EditorGUI.EndChangeCheck())
                {
                    float d = Mathf.Round((moved.y - pos.y) / snap) * snap;
                    s_ceilingDragging = true;
                    s_ceilingPlan = CeilingMove.Plan(room, d);
                }
            }

            if (s_ceilingDragging && s_ceilingPlan != null) DrawCeilingPreview(s_ceilingPlan);
        }

        private static void CommitCeilingDrag()
        {
            CeilingMovePlan plan = s_ceilingPlan;
            s_ceilingDragging = false;
            s_ceilingPlan = null;
            s_ceilingRoom = null; // rebuilt from the changed scene
            if (plan == null || Mathf.Abs(plan.Delta) < 0.001f) return;
            ApplyCeilingPlan(plan);
        }

        private static void ApplyCeilingPlan(CeilingMovePlan p_plan)
        {
            if (p_plan.Valid) CeilingMove.Apply(p_plan);
            s_instance?.SetStatus(p_plan.Message);
        }

        /// <summary>Sets the ceiling's total height (floor to ceiling) through the same plan as the arrows.</summary>
        private static void SetCeilingHeight(CeilingRoom p_room, float p_height)
        {
            CeilingMovePlan plan = CeilingMove.Plan(p_room, p_height - p_room.Height);
            s_ceilingRoom = null;
            ApplyCeilingPlan(plan);
        }

        private static void DrawCeilingPreview(CeilingMovePlan p_plan)
        {
            CeilingRoom room = p_plan.Room;
            Color color = p_plan.Valid ? new Color(0.2f, 0.9f, 1f) : new Color(1f, 0.25f, 0.2f);
            Handles.color = color;

            float y = room.CeilingY + p_plan.Delta;
            var a = new Vector3(room.MinX, y, room.MinZ);
            var b = new Vector3(room.MaxX, y, room.MaxZ);
            Handles.DrawSolidRectangleWithOutline(new[] { a, new Vector3(a.x, y, b.z), b, new Vector3(b.x, y, a.z) },
                new Color(color.r, color.g, color.b, 0.12f), color);

            foreach (CeilingMovePlan.Box box in p_plan.Boxes)
            {
                Handles.color = box.Removed ? new Color(1f, 0.45f, 0.2f) : color;
                Handles.DrawWireCube(box.Center, box.Size);
            }

            string text = p_plan.Message ?? "";
            Handles.Label(room.Center + Vector3.up * (p_plan.Delta + 0.6f), text, EditorStyles.whiteBoldLabel);
        }

        /// <summary>Selection panel: an exact floor-to-ceiling height field when the selection is a ceiling.</summary>
        private void DrawCeilingHeightField()
        {
            if (s_ceilingDragging) return;
            CeilingRoom room = SelectedCeiling();
            if (room == null) return;

            EditorGUI.BeginChangeCheck();
            float height = EditorGUILayout.DelayedFloatField(new GUIContent("Ceiling Height", "Floor to ceiling. Walls gain or lose rows to match."), Mathf.Round(room.Height * 100f) / 100f);
            if (EditorGUI.EndChangeCheck() && Mathf.Abs(height - room.Height) > 0.001f)
            {
                SetCeilingHeight(room, height);
                GUIUtility.ExitGUI();
            }
        }
    }
}
