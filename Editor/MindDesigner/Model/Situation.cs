using System;
using System.Collections.Generic;
using System.Linq;
using Greeny.AI.GOAP;

namespace Greeny.Editor.MindDesigning
{
    /// <summary>
    /// A made-up situation: a switch per belief. Beliefs that follow from others (<see cref="GoapInfoAttribute"/>) have no
    /// switch of their own, so "Scared" and "Not scared" can't both be true.
    /// </summary>
    public sealed class Situation
    {
        private readonly MindModel _model;
        private readonly HashSet<AgentBeliefSO> _on = new();

        public Situation(MindModel p_model, IEnumerable<AgentBeliefSO> p_on = null)
        {
            _model = p_model;
            if (p_on == null) Reset();
            else _on.UnionWith(p_on.Where(b => p_model.Beliefs.Contains(b)));
        }

        public IEnumerable<AgentBeliefSO> On => _on;

        /// <summary>The beliefs that have a switch.</summary>
        public IEnumerable<AgentBeliefSO> Switches => _model.Beliefs.Where(b => !IsNeverTrue(b) && !IsDerived(b));

        /// <summary>Nothing going on: only what the goals want is true.</summary>
        public void Reset()
        {
            _on.Clear();
            foreach (AgentGoalSO goal in _model.Goals)
                if (!goal.desiredEffects.Any(b => b != null && IsNeverTrue(b)))
                    _on.UnionWith(goal.desiredEffects.Where(b => b != null && !IsDerived(b)));
        }

        public void Set(AgentBeliefSO p_belief, bool p_on)
        {
            if (p_on) { _on.Add(p_belief); return; }
            _on.Remove(p_belief);
            _on.RemoveWhere(b => Implies(b, p_belief));
        }

        public bool Value(AgentBeliefSO p_belief)
        {
            if (IsNeverTrue(p_belief)) return false;
            if (IsDerived(p_belief))
            {
                GoapInfoAttribute info = Info(p_belief);
                if (info.FalseWhenAll != null) return !info.FalseWhenAll.All(Any);
                return !info.FalseWhenAny.Any(Any);
            }
            return _on.Contains(p_belief) || _on.Any(b => Implies(b, p_belief));
        }

        /// <summary>True when it follows from beliefs this domain has. If one is missing it needs a switch after all.</summary>
        private bool IsDerived(AgentBeliefSO p_belief)
        {
            GoapInfoAttribute info = Info(p_belief);
            if (info?.FalseWhenAll != null) return info.FalseWhenAll.All(t => OfType(t).Any());
            return info?.FalseWhenAny != null && info.FalseWhenAny.Any(t => OfType(t).Any());
        }

        public static bool IsNeverTrue(AgentBeliefSO p_belief) => Info(p_belief)?.NeverTrue ?? false;

        private bool Any(Type p_type) => OfType(p_type).Any(Value);
        private IEnumerable<AgentBeliefSO> OfType(Type p_type) => _model.Beliefs.Where(b => b.GetType() == p_type);
        private static bool Implies(AgentBeliefSO p_from, AgentBeliefSO p_to) =>
            Info(p_from)?.Implies?.Contains(p_to.GetType()) ?? false;
        private static GoapInfoAttribute Info(AgentBeliefSO p_belief) => GoapInfoAttribute.Of(p_belief.GetType());
    }
}
