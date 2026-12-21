using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Profile;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Greeny.Editor.BuildQueue
{
    /// <summary>
    /// A step the Build Queue runs after a profile builds successfully (zip, upload, copy, ...).
    /// Implement it in any Editor assembly with a public parameterless constructor: the queue finds it
    /// through <see cref="TypeCache"/> and runs every step that applies, lowest <see cref="Order"/> first.
    /// A failed step fails that profile's entry; the queue then carries on with the next profile.
    /// </summary>
    public interface IBuildQueueStep
    {
        int Order { get; }
        string Name { get; }
        bool AppliesTo(BuildQueueContext context);
        StepResult Run(BuildQueueContext context);
    }

    public readonly struct StepResult
    {
        public readonly bool Success;
        public readonly string Message;

        StepResult(bool success, string message)
        {
            Success = success;
            Message = message;
        }

        public static StepResult Ok(string message = null) => new StepResult(true, message);
        public static StepResult Fail(string message) => new StepResult(false, message);
    }

    /// <summary>What a post-build step gets to work with.</summary>
    public sealed class BuildQueueContext
    {
        public BuildProfile Profile { get; }
        public string Version { get; }
        public ResolvedBuildOutput Output { get; }
        /// <summary>The player build's report. Null if the Editor reloaded between the build and the steps.</summary>
        public BuildReport Report { get; }
        /// <summary>Set by a step that produced the file to ship (the archive step sets the zip).</summary>
        public string ArtifactPath { get; set; }

        readonly List<string> _notes = new List<string>();
        public IReadOnlyList<string> Notes => _notes;

        public BuildQueueContext(BuildProfile profile, string version, ResolvedBuildOutput output, BuildReport report)
        {
            Profile = profile;
            Version = version;
            Output = output;
            Report = report;
        }

        public void Log(string message)
        {
            _notes.Add(message);
            Debug.Log($"[BuildQueue] {Profile.name}: {message}");
        }
    }

    /// <summary>Finds and orders the <see cref="IBuildQueueStep"/> implementations (factory).</summary>
    public static class BuildQueueSteps
    {
        public static IReadOnlyList<IBuildQueueStep> All()
        {
            var steps = new List<IBuildQueueStep>();
            foreach (var type in TypeCache.GetTypesDerivedFrom<IBuildQueueStep>())
            {
                if (type.IsAbstract || type.IsInterface || type.GetConstructor(Type.EmptyTypes) == null) continue;
                try { steps.Add((IBuildQueueStep)Activator.CreateInstance(type)); }
                catch (Exception e) { Debug.LogException(e); }
            }
            return steps.OrderBy(s => s.Order).ThenBy(s => s.GetType().FullName, StringComparer.Ordinal).ToList();
        }
    }
}
