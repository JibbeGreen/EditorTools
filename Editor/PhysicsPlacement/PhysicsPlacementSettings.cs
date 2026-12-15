using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Greeny.Editor.PhysicsPlacement
{
    /// <summary>User-level settings of physics placement (stored in the project's UserSettings folder).</summary>
    [FilePath("UserSettings/Greeny/PhysicsPlacement.asset", FilePathAttribute.Location.ProjectFolder)]
    public sealed class PhysicsPlacementSettings : ScriptableSingleton<PhysicsPlacementSettings>
    {
        [Tooltip("Colliders within this distance of the moved objects take part in the simulation.")]
        public float radius = 6f;

        [Tooltip("Moving objects shove props out of the way. Off: every nearby collider is a solid obstacle.")]
        public bool push = true;

        [Tooltip("Multiplier on Physics.gravity for Drop.")]
        public float gravity = 1f;

        [Tooltip("Speed (m/s) below which a body counts as settled.")]
        public float settleThreshold = 0.05f;

        [Tooltip("Props larger than this (any axis, metres) are solid obstacles instead of pushable.")]
        public float maxPushSize = 3f;

        [Tooltip("Drop freezes X/Z rotation so objects land upright.")]
        public bool keepUpright;

        [Tooltip("Layers that are always solid obstacles (level layout).")]
        public List<string> staticLayers = new() { "Wall", "Ground" };

        [Tooltip("Objects with (or under) one of these components are solid obstacles. Full or short type name.")]
        public List<string> obstacleComponents = new()
        {
            "Greeny.Actors.Pawn",
            "Greeny.Utilities.Modifiers.ArrayModifier",
            "Greeny.Utilities.Modifiers.ArrayModifierElement",
        };

        public void Persist() => Save(true);
    }
}
