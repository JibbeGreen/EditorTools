using System;
using System.Collections.Generic;
using Greeny.Actors;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Greeny.Editor.CharacterDesigning.Actors
{
    /// <summary>What a capability's stage handles get: its serialized settings and where the body stands in the preview.</summary>
    public readonly struct CapabilityStage
    {
        public static readonly Color Color = new(0.95f, 0.75f, 0.35f, 1f);

        /// <summary>The capability; the values changed on it are saved by the page.</summary>
        public readonly SerializedProperty Capability;
        /// <summary>The preview's copy of the body.</summary>
        public readonly Transform Body;
        /// <summary>The part of it that turns to face things (its Model), as at runtime.</summary>
        public readonly Transform Facing;
        private readonly CharacterPreview _preview;

        public CapabilityStage(SerializedProperty p_capability, Transform p_body, Transform p_facing, CharacterPreview p_preview)
        {
            Capability = p_capability;
            Body = p_body;
            Facing = p_facing;
            _preview = p_preview;
        }

        public SerializedProperty Find(string p_field) => Capability.FindPropertyRelative(p_field);

        /// <summary>The preview's copy of a transform inside the character (or null).</summary>
        public Transform ToPreview(Transform p_source) => p_source != null ? _preview.ToPreview(p_source) : null;

        /// <summary>A dot that drags a distance along a line from <paramref name="p_origin"/> into a float field.</summary>
        public void DragDistance(string p_field, Vector3 p_origin, Vector3 p_direction, float p_min)
        {
            SerializedProperty value = Find(p_field);
            Vector3 at = p_origin + p_direction * value.floatValue;
            EditorGUI.BeginChangeCheck();
            Vector3 moved = Handles.Slider(at, p_direction, HandleUtility.GetHandleSize(at) * 0.09f, Handles.DotHandleCap, 0f);
            if (EditorGUI.EndChangeCheck())
                value.floatValue = Mathf.Max(p_min, Round(Vector3.Dot(moved - p_origin, p_direction)));
        }

        /// <summary>Centimetres: a dragged value should stay readable in the field.</summary>
        public static float Round(float p_value) => Mathf.Round(p_value * 100f) / 100f;
    }

    /// <summary>
    /// Drag handles on the Character Designer's stage, per capability class. Add your own from an [InitializeOnLoad]
    /// static constructor: <c>CapabilityHandles.Register&lt;DashComponent&gt;(stage => stage.DragDistance("_range", ...))</c>.
    /// </summary>
    [InitializeOnLoad]
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class CapabilityHandles
    {
        private static readonly Dictionary<Type, Action<CapabilityStage>> s_drawers = new();

        static CapabilityHandles()
        {
            Register<GrabComponent>(DrawGrab);
            Register<AutoAimComponent>(DrawAutoAim);
            Register<SwingingComponent>(DrawSwing);
        }

        public static void Register<T>(Action<CapabilityStage> p_draw) where T : IActorCapability => s_drawers[typeof(T)] = p_draw;

        /// <summary>The handles for a capability class, or those of its closest base class, or null.</summary>
        public static Action<CapabilityStage> For(Type p_type)
        {
            for (Type type = p_type; type != null; type = type.BaseType)
                if (s_drawers.TryGetValue(type, out Action<CapabilityStage> draw)) return draw;
            return null;
        }

        internal static void Draw(Action<CapabilityStage> p_draw, in CapabilityStage p_stage)
        {
            Color color = Handles.color;
            CompareFunction zTest = Handles.zTest;
            Handles.color = CapabilityStage.Color;
            Handles.zTest = CompareFunction.Always;
            try { p_draw(p_stage); }
            finally
            {
                Handles.color = color;
                Handles.zTest = zTest;
            }
        }

        // Same maths as GrabComponent.FindCandidate and HoldPoint.
        private static void DrawGrab(CapabilityStage p_stage)
        {
            Vector3 feet = p_stage.Body.position;
            Vector3 forward = p_stage.Facing.forward;
            Vector3 center = feet + forward * p_stage.Find("_reachForward").floatValue;
            float radius = p_stage.Find("_reachRadius").floatValue;

            Handles.DrawWireDisc(center, Vector3.up, radius, 2f);
            Handles.DrawWireDisc(center, p_stage.Facing.right, radius);
            Handles.DrawWireDisc(center, forward, radius);
            p_stage.DragDistance("_reachForward", feet, forward, 0f);
            p_stage.DragDistance("_reachRadius", center, p_stage.Facing.right, 0.1f);

            // An assigned hold point wins over the offset: show it, but there is nothing to drag.
            if (p_stage.Find("_holdPoint").objectReferenceValue is Transform holdPoint)
            {
                Transform copy = p_stage.ToPreview(holdPoint);
                if (copy != null) Handles.DrawWireCube(copy.position, Vector3.one * 0.2f);
                return;
            }

            SerializedProperty offset = p_stage.Find("_holdOffset");
            Vector3 hold = p_stage.Facing.TransformPoint(offset.vector3Value);
            Handles.DrawWireCube(hold, Vector3.one * 0.2f);
            EditorGUI.BeginChangeCheck();
            hold = Handles.PositionHandle(hold, p_stage.Facing.rotation);
            if (!EditorGUI.EndChangeCheck()) return;
            Vector3 local = p_stage.Facing.InverseTransformPoint(hold);
            offset.vector3Value = new Vector3(CapabilityStage.Round(local.x), CapabilityStage.Round(local.y), CapabilityStage.Round(local.z));
        }

        private static void DrawAutoAim(CapabilityStage p_stage)
        {
            Vector3 feet = p_stage.Body.position + Vector3.up * 0.01f;
            float range = p_stage.Find("_autoAimRange").floatValue;
            Color color = CapabilityStage.Color;
            Handles.color = new Color(color.r, color.g, color.b, 0.08f);
            Handles.DrawSolidDisc(feet, Vector3.up, range);
            Handles.color = color;
            Handles.DrawWireDisc(feet, Vector3.up, range, 2f);
            p_stage.DragDistance("_autoAimRange", feet, p_stage.Facing.forward, 0f);
        }

        private static void DrawSwing(CapabilityStage p_stage)
        {
            Vector3 up = p_stage.Body.up;
            Vector3 hands = p_stage.Body.position + up * p_stage.Find("_handHeight").floatValue;
            Handles.DrawWireDisc(hands, up, 0.35f, 2f);
            Handles.DrawDottedLine(hands, hands + up, 4f); // the rope
            p_stage.DragDistance("_handHeight", p_stage.Body.position, up, 0f);
        }
    }
}
