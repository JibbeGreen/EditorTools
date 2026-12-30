using System;
using System.Collections.Generic;
using System.Linq;
using Greeny.AI.GOAP;

namespace Greeny.Editor.MindDesigning
{
    /// <summary>What the window knows about the open domain: its parts, the ways to reach each goal and its kind of brain.</summary>
    public sealed class MindModel
    {
        private readonly Dictionary<AgentGoalSO, List<Recipe>> _recipes = new();

        public GoapDomainSO Domain { get; }
        public Type BrainType { get; }
        /// <summary>Most important first.</summary>
        public IReadOnlyList<AgentGoalSO> Goals { get; }
        public IReadOnlyList<AgentActionSO> Actions { get; }
        /// <summary>Every belief in the domain's list or used by one of its parts.</summary>
        public IReadOnlyList<AgentBeliefSO> Beliefs { get; }

        public MindModel(GoapDomainSO p_domain, Type p_brainType = null)
        {
            Domain = p_domain;
            Goals = p_domain.goals.Where(g => g != null).Distinct().OrderByDescending(g => g.priority).ToList();
            Actions = p_domain.actions.Where(a => a != null).Distinct().ToList();
            Beliefs = p_domain.beliefs
                .Concat(Goals.SelectMany(g => g.desiredEffects))
                .Concat(Actions.SelectMany(a => a.preconditions.Concat(a.effects)))
                .Where(b => b != null).Distinct().ToList();
            BrainType = p_brainType ?? GuessBrain();
            foreach (AgentGoalSO goal in Goals) _recipes[goal] = GoapRecipes.For(goal, Actions);
        }

        public IReadOnlyList<Recipe> RecipesOf(AgentGoalSO p_goal) =>
            _recipes.TryGetValue(p_goal, out List<Recipe> list) ? list : (IReadOnlyList<Recipe>)Array.Empty<Recipe>();

        /// <summary>The actions that bring a belief about.</summary>
        public IEnumerable<AgentActionSO> ProvidersOf(AgentBeliefSO p_belief) => Actions.Where(a => a.effects.Contains(p_belief));

        /// <summary>The most specific brain any part asks for.</summary>
        private Type GuessBrain()
        {
            Type best = typeof(GoapBrain);
            foreach (Type type in Beliefs.Select(b => b.RequiredBrain)
                         .Concat(Actions.Where(a => a.strategy != null).Select(a => a.strategy.RequiredBrain)))
                if (best.IsAssignableFrom(type)) best = type;
            return best;
        }
    }
}
