using System;
using System.Collections.Generic;
using System.Linq;
using Greeny.AI.GOAP;
using UnityEditor;
using UnityEngine;

namespace Greeny.Editor.MindDesigning
{
    /// <summary>Something wrong with a domain.</summary>
    public sealed class MindIssue
    {
        public string Message;
        /// <summary>What to show when it is clicked.</summary>
        public ScriptableObject Part;
        /// <summary>Repairs it. Null when that takes a decision.</summary>
        public Action<MindSession> Fix;
    }

    /// <summary>Looks for one kind of problem. Every implementation runs by itself.</summary>
    public interface IGoapCheck
    {
        IEnumerable<MindIssue> Find(MindModel p_mind);
    }

    public static class GoapChecks
    {
        public static List<MindIssue> Run(MindModel p_mind) => TypeCache.GetTypesDerivedFrom<IGoapCheck>()
            .Where(t => !t.IsAbstract).OrderBy(t => t.Name)
            .SelectMany(t => ((IGoapCheck)Activator.CreateInstance(t)).Find(p_mind)).ToList();
    }

    /// <summary>A goal that no action works towards.</summary>
    internal sealed class UnreachableGoalCheck : IGoapCheck
    {
        public IEnumerable<MindIssue> Find(MindModel p_mind)
        {
            foreach (AgentGoalSO goal in p_mind.Goals)
            {
                if (!goal.desiredEffects.Any(b => b != null))
                {
                    yield return new MindIssue { Message = $"{goal.name} doesn't want anything, so it is never picked.", Part = goal };
                    continue;
                }
                foreach (AgentBeliefSO want in goal.desiredEffects.Where(b => b != null).Distinct())
                    if (!p_mind.ProvidersOf(want).Any())
                        yield return new MindIssue { Message = $"{goal.name} wants \"{want.Label}\", but no action brings that about.", Part = goal };
            }
        }
    }

    /// <summary>An action that doesn't help with any goal, or can't run.</summary>
    internal sealed class DeadActionCheck : IGoapCheck
    {
        public IEnumerable<MindIssue> Find(MindModel p_mind)
        {
            var needed = new HashSet<AgentBeliefSO>(p_mind.Goals.SelectMany(g => g.desiredEffects)
                .Concat(p_mind.Actions.SelectMany(a => a.preconditions)));
            foreach (AgentActionSO action in p_mind.Actions)
            {
                if (action.strategy == null)
                    yield return new MindIssue { Message = $"{action.name} has no behaviour, so agents skip it.", Part = action };
                if (!action.effects.Any(needed.Contains))
                    yield return new MindIssue { Message = $"{action.name} is never used: nothing needs what it brings about.", Part = action };
                foreach (AgentBeliefSO need in action.preconditions.Where(b => b != null && Situation.IsNeverTrue(b)))
                    if (!p_mind.ProvidersOf(need).Any())
                        yield return new MindIssue { Message = $"{action.name} can never start: \"{need.Label}\" is never true.", Part = action };
            }
        }
    }

    /// <summary>Beliefs that parts use but the domain doesn't list, or the other way round.</summary>
    internal sealed class BeliefListCheck : IGoapCheck
    {
        public IEnumerable<MindIssue> Find(MindModel p_mind)
        {
            GoapDomainSO domain = p_mind.Domain;
            foreach (AgentBeliefSO belief in p_mind.Beliefs.Where(b => !domain.beliefs.Contains(b)))
                yield return new MindIssue
                {
                    Message = $"\"{belief.Label}\" is used, but isn't on the domain's belief list.", Part = belief,
                    Fix = s => s.Change(domain, "List belief", () => domain.beliefs.Add(belief))
                };

            var used = new HashSet<AgentBeliefSO>(p_mind.Goals.SelectMany(g => g.desiredEffects)
                .Concat(p_mind.Actions.SelectMany(a => a.preconditions.Concat(a.effects))));
            foreach (AgentBeliefSO belief in p_mind.Beliefs.Where(b => !used.Contains(b)))
                yield return new MindIssue
                {
                    Message = $"\"{belief.Label}\" is on the belief list, but nothing uses it.", Part = belief,
                    Fix = s => s.Change(domain, "Unlist belief", () => domain.beliefs.RemoveAll(b => b == belief))
                };
        }
    }

    /// <summary>The same entry twice, or an empty one.</summary>
    internal sealed class DuplicateCheck : IGoapCheck
    {
        public IEnumerable<MindIssue> Find(MindModel p_mind) =>
            Check(p_mind.Domain, p_mind.Domain.beliefs, "belief list")
                .Concat(Check(p_mind.Domain, p_mind.Domain.actions, "action list"))
                .Concat(Check(p_mind.Domain, p_mind.Domain.goals, "goal list"))
                .Concat(p_mind.Goals.SelectMany(g => Check(g, g.desiredEffects, "wants")))
                .Concat(p_mind.Actions.SelectMany(a => Check(a, a.preconditions, "WHEN")))
                .Concat(p_mind.Actions.SelectMany(a => Check(a, a.effects, "SO THAT")));

        private static IEnumerable<MindIssue> Check<T>(ScriptableObject p_owner, List<T> p_list, string p_where) where T : ScriptableObject
        {
            void Clean(MindSession p_session) => p_session.Change(p_owner, "Remove duplicates", () =>
            {
                var clean = p_list.Where(i => i != null).Distinct().ToList();
                p_list.Clear();
                p_list.AddRange(clean);
            });

            if (p_list.Any(i => i == null))
                yield return new MindIssue { Message = $"{p_owner.name} has an empty entry in its {p_where}.", Part = p_owner, Fix = Clean };
            foreach (IGrouping<T, T> twice in p_list.Where(i => i != null).GroupBy(i => i).Where(g => g.Count() > 1))
            {
                string name = twice.Key is AgentBeliefSO belief ? belief.Label : twice.Key.name;
                yield return new MindIssue { Message = $"{p_owner.name} has \"{name}\" twice in its {p_where}.", Part = p_owner, Fix = Clean };
            }
        }
    }

    /// <summary>Goals with the same priority: which one wins depends on their order in the asset.</summary>
    internal sealed class TiedPriorityCheck : IGoapCheck
    {
        public IEnumerable<MindIssue> Find(MindModel p_mind) => p_mind.Goals.GroupBy(g => g.priority).Where(g => g.Count() > 1)
            .Select(tie => new MindIssue
            {
                Message = $"{string.Join(" and ", tie.Select(g => g.name))} have the same priority ({tie.Key:0.##}).", Part = tie.First()
            });
    }

    /// <summary>Parts made for another kind of agent.</summary>
    internal sealed class WrongBrainCheck : IGoapCheck
    {
        public IEnumerable<MindIssue> Find(MindModel p_mind)
        {
            foreach (AgentBeliefSO belief in p_mind.Beliefs.Where(b => !b.RequiredBrain.IsAssignableFrom(p_mind.BrainType)))
                yield return Issue(belief.Label, belief, belief.RequiredBrain, p_mind);
            foreach (AgentActionSO action in p_mind.Actions)
                if (action.strategy != null && !action.strategy.RequiredBrain.IsAssignableFrom(p_mind.BrainType))
                    yield return Issue(action.name, action, action.strategy.RequiredBrain, p_mind);
        }

        private static MindIssue Issue(string p_name, ScriptableObject p_part, Type p_needs, MindModel p_mind) => new()
        {
            Message = $"\"{p_name}\" is made for a {p_needs.Name}, but this mind belongs to a {p_mind.BrainType.Name}.", Part = p_part
        };
    }
}
