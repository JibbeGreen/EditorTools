using System;
using Greeny.AI.GOAP;
using Greeny.Editor.CharacterDesigning;
using UnityEngine.UIElements;

namespace Greeny.Editor.MindDesigning
{
    /// <summary>A belief in plain words. Green when true, red when false, neutral when there is no situation to look at.</summary>
    public sealed class BeliefChip : VisualElement
    {
        public AgentBeliefSO Belief { get; }

        /// <param name="p_onRemove">Adds a × that calls this. Null for none.</param>
        public BeliefChip(AgentBeliefSO p_belief, IMindView p_view, Action p_onRemove = null)
        {
            Belief = p_belief;
            AddToClassList("md-chip");
            bool ongoing = Situation.IsNeverTrue(p_belief);
            Add(DesignerUI.Label(ongoing ? p_belief.Label + " ↻" : p_belief.Label, "md-chip-text"));
            tooltip = $"{p_belief.name}{(ongoing ? "\nNever true on purpose: the goal keeps going until something more important comes up." : "")}";
            if (p_onRemove != null) Add(DesignerUI.Button("×", p_onRemove, "cd-tag-x"));

            RegisterCallback<PointerEnterEvent>(_ => p_view.Highlight(p_belief));
            RegisterCallback<PointerLeaveEvent>(_ => p_view.Highlight(null));
            RegisterCallback<ClickEvent>(e => { p_view.Select(p_belief); e.StopPropagation(); });
        }

        public void Show(MindReading p_reading)
        {
            EnableInClassList("md-true", p_reading != null && p_reading.Value(Belief));
            EnableInClassList("md-false", p_reading != null && !p_reading.Value(Belief));
        }
    }

    /// <summary>What the parts of the window can ask of it.</summary>
    public interface IMindView
    {
        MindModel Model { get; }
        MindSession Session { get; }
        DomainUsage Usage { get; }
        /// <summary>False in play mode: agents bind their domain once, so changes wouldn't show.</summary>
        bool CanEdit { get; }
        UnityEngine.ScriptableObject Selected { get; }
        void Select(UnityEngine.ScriptableObject p_part);
        /// <summary>Lights up every place a belief is used. Null for none.</summary>
        void Highlight(AgentBeliefSO p_belief);
    }
}
