using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.EditorTools;
using UnityEngine;

namespace Greeny.Editor.PhysicsPlacement
{
    /// <summary>Scene view tool: drag the selection with physics (no passing through colliders, props get shoved) or drop it.</summary>
    [EditorTool("Physics Placement")]
    public sealed class PhysicsPlacementTool : EditorTool
    {
        private readonly PhysicsDragController _drag = new();
        private Vector3 _pivotStart;
        private GUIContent _icon;

        public override GUIContent toolbarIcon =>
            _icon ??= new GUIContent(EditorGUIUtility.IconContent("Rigidbody Icon").image, "Physics Placement — drag with collisions, G to drop");

        public override void OnWillBeDeactivated()
        {
            _drag.Cancel();
            PhysicsDropController.Cancel();
        }

        public override void OnToolGUI(EditorWindow p_window)
        {
            if (p_window is not SceneView || EditorApplication.isPlaying) return;
            Event e = Event.current;

            if (e.type == EventType.KeyDown && e.keyCode == KeyCode.Escape && (_drag.Active || PhysicsDropController.IsRunning))
            {
                _drag.Cancel();
                PhysicsDropController.Cancel();
                GUIUtility.hotControl = 0;
                e.Use();
                return;
            }
            if (_drag.Active && GUIUtility.hotControl == 0 && e.type == EventType.Layout) _drag.Commit();

            DrawPanel();
            if (PhysicsDropController.IsRunning) return;

            List<Transform> targets = _drag.Active ? _drag.Session.Bodies.Where(b => b.Role == BodyRole.Target).Select(b => b.Source).ToList()
                                                   : PhysicsPlacementHooks.SelectedTargets();
            if (targets.Count == 0 || targets.Any(t => t == null)) return;

            Vector3 pivot = _drag.Active ? _pivotStart + _drag.Delta : targets[0].position;
            EditorGUI.BeginChangeCheck();
            Vector3 moved = Handles.PositionHandle(pivot, Tools.pivotRotation == PivotRotation.Local ? targets[0].rotation : Quaternion.identity);
            if (!EditorGUI.EndChangeCheck()) return;

            if (!_drag.Active)
            {
                _pivotStart = pivot;
                if (!_drag.Begin(targets)) return;
            }
            _drag.SetDelta(moved - _pivotStart);
        }

        private static void DrawPanel()
        {
            PhysicsPlacementSettings s = PhysicsPlacementSettings.instance;
            Handles.BeginGUI();
            GUILayout.BeginArea(new Rect(10f, 10f, 190f, 130f), "Physics Placement", GUI.skin.window);
            EditorGUI.BeginChangeCheck();
            if (GUILayout.Button(new GUIContent("Drop (G)", "Let the selection fall and settle. Esc reverts.")))
                PhysicsPlacementHooks.DropSelection(s.keepUpright);
            s.push = GUILayout.Toggle(s.push, new GUIContent(" Push props", "Moving objects shove pushable props instead of treating them as walls"));
            s.keepUpright = GUILayout.Toggle(s.keepUpright, new GUIContent(" Keep upright", "Drop without tipping over"));
            using (new GUILayout.HorizontalScope())
            {
                GUILayout.Label("Radius", GUILayout.Width(48f));
                s.radius = GUILayout.HorizontalSlider(s.radius, 1f, 20f);
            }
            if (EditorGUI.EndChangeCheck()) s.Persist();
            GUILayout.EndArea();
            Handles.EndGUI();
        }
    }
}
