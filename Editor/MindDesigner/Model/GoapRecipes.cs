using System.Collections.Generic;
using System.Linq;
using Greeny.AI.GOAP;

namespace Greeny.Editor.MindDesigning
{
    /// <summary>One way to reach a goal: under these conditions, do these actions in this order.</summary>
    public sealed class Recipe
    {
        /// <summary>What has to be true at the start. Nothing in the recipe takes care of it.</summary>
        public IReadOnlyList<AgentBeliefSO> Conditions { get; }
        public IReadOnlyList<AgentActionSO> Steps { get; }
        public float Cost { get; }

        public Recipe(IEnumerable<AgentBeliefSO> p_conditions, IEnumerable<AgentActionSO> p_steps)
        {
            Conditions = p_conditions.Distinct().ToList();
            Steps = p_steps.ToList();
            Cost = Steps.Sum(s => s.cost);
        }

        /// <summary>
        /// Index of the first step of <paramref name="p_plan"/> in this recipe, or -1 when the plan isn't this recipe.
        /// A plan may skip the first steps, when what they bring about is true already.
        /// </summary>
        public int Match(IReadOnlyList<AgentActionSO> p_plan)
        {
            int start = Steps.Count - p_plan.Count;
            if (p_plan.Count == 0 || start < 0) return -1;
            for (int i = 0; i < p_plan.Count; i++)
                if (Steps[start + i] != p_plan[i]) return -1;
            return start;
        }
    }

    /// <summary>
    /// Finds the ways to reach a goal by chaining back from what it wants, whatever the situation is. For showing a
    /// domain; what an agent really does is up to <see cref="GoapPlanner"/>.
    /// </summary>
    public static class GoapRecipes
    {
        private const int MaxSteps = 6;
        private const int MaxRecipes = 40;

        /// <summary>Cheapest first.</summary>
        public static List<Recipe> For(AgentGoalSO p_goal, IReadOnlyList<AgentActionSO> p_actions)
        {
            var found = new List<Recipe>();
            var wants = p_goal.desiredEffects.Where(b => b != null).Distinct().ToList();
            Expand(wants, wants, new List<AgentActionSO>(), p_actions, found);

            // Doing more than another recipe already does is a detour, not another way.
            return found
                .Where(r => !found.Any(o => o != r && o.Steps.Count < r.Steps.Count && o.Steps.All(r.Steps.Contains)))
                .OrderBy(r => r.Cost).ToList();
        }

        /// <summary>
        /// True for beliefs about the situation, like "Not scared": they follow from other beliefs. An agent that is scared
        /// may do something about it, but that isn't a step towards every goal that needs a calm agent.
        /// </summary>
        public static bool IsSituation(AgentBeliefSO p_belief) => GoapInfoAttribute.Of(p_belief.GetType())?.IsDerived ?? false;

        private static void Expand(List<AgentBeliefSO> p_open, List<AgentBeliefSO> p_wants, List<AgentActionSO> p_backwards,
                                   IReadOnlyList<AgentActionSO> p_actions, List<Recipe> p_found)
        {
            if (p_found.Count >= MaxRecipes) return;

            if (p_backwards.Count < MaxSteps)
            {
                foreach (AgentBeliefSO need in p_open)
                {
                    if (!p_wants.Contains(need) && IsSituation(need)) continue;
                    var providers = p_actions.Where(a => a.effects.Contains(need) && !p_backwards.Contains(a)).ToList();
                    if (providers.Count == 0) continue;

                    foreach (AgentActionSO action in providers)
                    {
                        var open = p_open.Where(b => !action.effects.Contains(b))
                            .Concat(action.preconditions.Where(b => b != null)).Distinct().ToList();
                        Expand(open, p_wants, new List<AgentActionSO>(p_backwards) { action }, p_actions, p_found);
                    }
                    return;
                }
            }

            if (p_backwards.Count == 0) return;
            p_found.Add(new Recipe(p_open, Enumerable.Reverse(p_backwards)));
        }
    }
}
