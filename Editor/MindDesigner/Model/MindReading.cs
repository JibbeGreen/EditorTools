using System;
using System.Collections.Generic;
using System.Linq;
using Greeny.AI.GOAP;

namespace Greeny.Editor.MindDesigning
{
    public enum GoalState
    {
        /// <summary>What it wants is true already.</summary>
        Satisfied,
        /// <summary>Being pursued.</summary>
        Chosen,
        /// <summary>Could be done, but something more important comes first.</summary>
        Waiting,
        /// <summary>Wanted, but there is no way to do it now.</summary>
        Blocked
    }

    /// <summary>What goes on in a mind at one moment. The ladder draws this, whether it is made up or read from a running agent.</summary>
    public sealed class MindReading
    {
        private readonly Func<AgentBeliefSO, bool> _value;

        public AgentGoalSO Goal;
        /// <summary>All steps of the chosen plan, in order.</summary>
        public List<AgentActionSO> Plan = new();
        /// <summary>The step it is at.</summary>
        public int Step;
        public readonly Dictionary<AgentGoalSO, GoalState> Goals = new();

        public MindReading(Func<AgentBeliefSO, bool> p_value) => _value = p_value;

        public bool Value(AgentBeliefSO p_belief) => _value(p_belief);

        /// <summary>The first thing that keeps a goal from being done, in its cheapest recipe.</summary>
        public AgentBeliefSO BlockerOf(IReadOnlyList<Recipe> p_recipes) => p_recipes
            .Select(r => r.Conditions.Where(c => !Value(c)).ToList())
            .Where(missing => missing.Count > 0).OrderBy(missing => missing.Count).FirstOrDefault()?[0];
    }

    /// <summary>Something the ladder can read a mind from.</summary>
    public interface IMindSource
    {
        /// <summary>Null when there is nothing to read (yet).</summary>
        MindReading Read();
    }

    /// <summary>Asks the game's own planner what an agent would do in a <see cref="Situation"/>.</summary>
    public sealed class WhatIfSource : IMindSource
    {
        private readonly MindModel _model;
        private readonly Situation _situation;

        public WhatIfSource(MindModel p_model, Situation p_situation)
        {
            _model = p_model;
            _situation = p_situation;
        }

        public MindReading Read()
        {
            var binding = new GoapDomainBinding(_model.Domain, _situation.Value);
            var planner = new GoapPlanner();
            var reading = new MindReading(_situation.Value);

            ActionPlan plan = planner.Plan(binding.Goals, binding.Actions);
            if (plan != null && plan.Actions.Count > 0)
            {
                reading.Goal = binding.GoalAssets[plan.AgentGoal];
                reading.Plan = plan.Actions.Select(a => binding.ActionAssets[a]).ToList();
            }

            MindReadings.FillGoals(reading, binding, g => planner.Plan(new HashSet<AgentGoal> { g }, binding.Actions));
            return reading;
        }
    }

    /// <summary>Reads a running agent.</summary>
    public sealed class LiveSource : IMindSource
    {
        private readonly GoapBrain _brain;

        public LiveSource(GoapBrain p_brain) => _brain = p_brain;

        public MindReading Read()
        {
            if (_brain == null || _brain.Binding == null) return null;
            GoapDomainBinding binding = _brain.Binding;
            var reading = new MindReading(b => b.Evaluate(_brain));

            if (_brain.currentGoal != null && binding.GoalAssets.TryGetValue(_brain.currentGoal, out AgentGoalSO goal))
            {
                reading.Goal = goal;
                foreach (AgentAction action in _brain.CurrentPlanActions)
                {
                    if (action == _brain.currentAction) reading.Step = reading.Plan.Count;
                    reading.Plan.Add(binding.ActionAssets[action]);
                }
            }
            MindReadings.FillGoals(reading, binding, _brain.DebugPlanFor);
            return reading;
        }
    }

    internal static class MindReadings
    {
        public static void FillGoals(MindReading p_reading, GoapDomainBinding p_binding, Func<AgentGoal, ActionPlan> p_plan)
        {
            foreach (KeyValuePair<AgentGoal, AgentGoalSO> pair in p_binding.GoalAssets)
            {
                GoalState state;
                if (pair.Value == p_reading.Goal) state = GoalState.Chosen;
                else if (pair.Key.DesiredEffects.All(b => b.Evaluate())) state = GoalState.Satisfied;
                else state = p_plan(pair.Key) is { Actions: { Count: > 0 } } ? GoalState.Waiting : GoalState.Blocked;
                p_reading.Goals[pair.Value] = state;
            }
        }
    }
}
