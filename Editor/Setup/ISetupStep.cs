using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Greeny.EditorTools.Setup
{
    public enum SetupStepState { Missing, Partial, Done }

    /// <summary>
    /// One part of the project setup (folders, scenes, dependency injection, ...).
    /// Implement it in any Editor assembly with a public parameterless constructor: the setup window finds it through
    /// <see cref="TypeCache"/>. A step must be safe to run again: it only adds what is missing and never overwrites.
    /// </summary>
    public interface ISetupStep
    {
        /// <summary>Unique and stable; other steps refer to it in <see cref="DependsOn"/>.</summary>
        string Id { get; }
        string Title { get; }
        string Description { get; }
        /// <summary>Lowest first. Steps that cause a recompile belong at the end.</summary>
        int Order { get; }
        /// <summary>Ids of steps that must be done first. They are run too when they aren't.</summary>
        IReadOnlyList<string> DependsOn { get; }

        SetupStepState GetState(SetupContext context);

        /// <summary>
        /// Adds what is missing; throw to fail. The runner then waits until <see cref="GetState"/> says Done, so a step
        /// may start work that finishes a few frames later.
        /// </summary>
        void Run(SetupContext context);
    }

    /// <summary>Finds and orders the <see cref="ISetupStep"/> implementations (factory).</summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class SetupSteps
    {
        static IReadOnlyList<ISetupStep> s_all;

        public static IReadOnlyList<ISetupStep> All => s_all ??= Create();

        public static ISetupStep Find(string id) => All.FirstOrDefault(s => s.Id == id);

        /// <summary>The steps plus every unfinished step they depend on, in running order.</summary>
        public static List<ISetupStep> WithDependencies(IEnumerable<string> ids, SetupContext context)
        {
            var result = new HashSet<ISetupStep>();
            void Add(string id, bool requested)
            {
                var step = Find(id);
                if (step == null)
                {
                    Debug.LogWarning($"[Greeny Setup] Unknown setup step '{id}'.");
                    return;
                }
                if (!requested && step.GetState(context) == SetupStepState.Done) return;
                if (!result.Add(step)) return;
                foreach (string dependency in step.DependsOn) Add(dependency, false);
            }
            foreach (string id in ids) Add(id, true);
            return All.Where(result.Contains).ToList();
        }

        static IReadOnlyList<ISetupStep> Create()
        {
            var steps = new List<ISetupStep>();
            foreach (var type in TypeCache.GetTypesDerivedFrom<ISetupStep>())
            {
                if (type.IsAbstract || type.IsInterface || type.GetConstructor(Type.EmptyTypes) == null) continue;
                try { steps.Add((ISetupStep)Activator.CreateInstance(type)); }
                catch (Exception e) { Debug.LogException(e); }
            }
            return steps.OrderBy(s => s.Order).ThenBy(s => s.Id, StringComparer.Ordinal).ToList();
        }
    }
}
