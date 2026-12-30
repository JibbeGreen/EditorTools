using System.Collections.Generic;
using System.Linq;
using Greeny.AI.GOAP;
using Greeny.Editor.CharacterDesigning;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Greeny.Editor.MindDesigning
{
    /// <summary>Everything about the selected goal, action or belief.</summary>
    internal static class InspectorPanel
    {
        public static VisualElement Build(IMindView p_view)
        {
            var root = new VisualElement();
            switch (p_view.Selected)
            {
                case AgentGoalSO goal: Goal(root, goal, p_view); break;
                case AgentActionSO action: Action(root, action, p_view); break;
                case AgentBeliefSO belief: Belief(root, belief, p_view); break;
                default: root.Add(DesignerUI.Hint("Click a goal, an action or a condition to see and change it.")); break;
            }
            return root;
        }

        private static void Goal(VisualElement p_root, AgentGoalSO p_goal, IMindView p_view)
        {
            Shared(p_root, p_goal, p_view);
            var card = new DesignerCard(p_goal.name, "Goal", "d_FilterByLabel");
            card.Add(NameField(p_goal, p_view));
            var priority = new FloatField("Priority") { value = p_goal.priority, isDelayed = true, tooltip = "Higher comes first." };
            priority.RegisterValueChangedCallback(e => p_view.Session.SetPriority(p_goal, e.newValue));
            card.Add(priority);
            card.Add(BeliefList("WANTS", p_goal, p_goal.desiredEffects, p_view));
            card.Add(DesignerUI.Hint("Agents go for the highest goal that isn't true yet and that they have a way to reach."));
            card.Add(DesignerUI.Button("Remove from this mind", () => p_view.Session.RemoveGoal(p_goal)));
            Finish(p_root, card, p_goal, p_view);
        }

        private static void Action(VisualElement p_root, AgentActionSO p_action, IMindView p_view)
        {
            Shared(p_root, p_action, p_view);
            var card = new DesignerCard(p_action.name, "Action", "d_PlayButton");
            card.Add(NameField(p_action, p_view));
            card.Add(BeliefList("WHEN", p_action, p_action.preconditions, p_view));

            card.Add(DesignerUI.Label("DO", "md-heading"));
            var strategy = new ObjectField("Behaviour") { objectType = typeof(GoapStrategySO), allowSceneObjects = false, value = p_action.strategy };
            strategy.RegisterValueChangedCallback(e =>
                p_view.Session.Change(p_action, "Change behaviour", () => p_action.strategy = e.newValue as GoapStrategySO));
            card.Add(strategy);
            var cost = new FloatField("Effort") { value = p_action.cost, isDelayed = true, tooltip = "Cost. Agents prefer the way with the least effort." };
            cost.RegisterValueChangedCallback(e => p_view.Session.Change(p_action, "Change effort", () => p_action.cost = e.newValue));
            card.Add(cost);

            card.Add(BeliefList("SO THAT", p_action, p_action.effects, p_view));
            card.Add(DesignerUI.Button("Remove from this mind", () => p_view.Session.RemoveAction(p_action)));
            Finish(p_root, card, p_action, p_view);

            if (p_action.strategy == null) return;
            var settings = new DesignerCard("How they do it", ObjectNames.NicifyVariableName(p_action.strategy.GetType().Name.Replace("StrategySO", "")),
                                            "d_Settings");
            Fields(settings, p_action.strategy);
            settings.SetEnabled(p_view.CanEdit);
            p_root.Add(settings);
        }

        private static void Belief(VisualElement p_root, AgentBeliefSO p_belief, IMindView p_view)
        {
            var card = new DesignerCard(p_belief.Label, "Belief", "d_ViewToolOrbit");
            Fields(card, p_belief);
            if (Situation.IsNeverTrue(p_belief))
                card.Add(DesignerUI.Hint("Never true on purpose, so a goal that wants it goes on until something more important comes up."));
            Finish(p_root, card, p_belief, p_view);

            var used = new DesignerCard("Where it is used", null, "d_Search Icon");
            Links(used, "Wanted by", p_view.Model.Goals.Where(g => g.desiredEffects.Contains(p_belief)), p_view);
            Links(used, "Needed for", p_view.Model.Actions.Where(a => a.preconditions.Contains(p_belief)), p_view);
            Links(used, "Brought about by", p_view.Model.ProvidersOf(p_belief), p_view);
            p_root.Add(used);
        }

        // ------------------------------------------------------------------ pieces

        private static void Finish(VisualElement p_root, DesignerCard p_card, ScriptableObject p_part, IMindView p_view)
        {
            p_card.SetEnabled(p_view.CanEdit);
            p_root.Add(p_card);
            p_root.Add(DesignerUI.Button("Show asset", () => EditorGUIUtility.PingObject(p_part), "cd-suggest"));
        }

        private static void Shared(VisualElement p_root, ScriptableObject p_part, IMindView p_view)
        {
            var others = p_view.Usage.OthersWith(p_part, p_view.Model.Domain).Select(DomainUsage.NameOf).ToList();
            if (others.Count == 0) return;
            VisualElement notice = DesignerUI.Notice($"Shared with {string.Join(", ", others)}: changes count there too.", "Make own copy",
                () => p_view.Select(p_view.Session.MakeOwnCopy(p_part)));
            notice.SetEnabled(p_view.CanEdit);
            p_root.Add(notice);
        }

        /// <summary>Renames the asset right away: file names have no undo.</summary>
        private static VisualElement NameField(ScriptableObject p_part, IMindView p_view)
        {
            var field = new TextField("Name") { value = p_part.name, isDelayed = true, tooltip = "Renames the asset immediately, without undo. Setup scripts that find it by name will make a new one." };
            field.RegisterValueChangedCallback(e =>
            {
                string error = string.IsNullOrWhiteSpace(e.newValue) ? "The name is empty." : p_view.Session.Rename(p_part, e.newValue.Trim());
                if (string.IsNullOrEmpty(error)) return;
                field.SetValueWithoutNotify(p_part.name);
                Debug.LogWarning($"[Mind Designer] Can't rename {p_part.name}: {error}", p_part);
            });
            return field;
        }

        private static VisualElement BeliefList(string p_title, ScriptableObject p_owner, List<AgentBeliefSO> p_list, IMindView p_view)
        {
            var box = new VisualElement();
            box.Add(DesignerUI.Label(p_title, "md-heading"));
            var chips = new VisualElement();
            chips.AddToClassList("cd-chip-row");
            foreach (AgentBeliefSO belief in p_list.Where(b => b != null).Distinct())
                chips.Add(new BeliefChip(belief, p_view, () => p_view.Session.RemoveBelief(p_owner, p_list, belief)));
            chips.Add(DesignerUI.Button("+", () => PartMenus.Beliefs(p_view, p_list, b => p_view.Session.AddBelief(p_owner, p_list, b)), "cd-suggest"));
            box.Add(chips);
            return box;
        }

        private static void Fields(VisualElement p_into, Object p_asset)
        {
            var so = new SerializedObject(p_asset);
            SerializedProperty property = so.GetIterator();
            int count = 0;
            for (bool enter = true; property.NextVisible(enter); enter = false)
            {
                if (property.name == "m_Script") continue;
                p_into.Add(new PropertyField(property.Copy()));
                count++;
            }
            if (count == 0) p_into.Add(DesignerUI.Hint("Nothing to set."));
            p_into.Bind(so);
        }

        private static void Links(VisualElement p_into, string p_title, IEnumerable<ScriptableObject> p_parts, IMindView p_view)
        {
            var parts = p_parts.ToList();
            if (parts.Count == 0) return;
            p_into.Add(DesignerUI.Label(p_title, "md-heading"));
            foreach (ScriptableObject part in parts) p_into.Add(DesignerUI.Button(part.name, () => p_view.Select(part), "cd-suggest"));
        }
    }

    /// <summary>The beliefs as switches (What if) or as lights (Live).</summary>
    internal sealed class SituationPanel : VisualElement
    {
        private readonly List<(AgentBeliefSO Belief, Toggle Toggle)> _toggles = new();

        /// <param name="p_view">The window.</param>
        /// <param name="p_situation">The switches.</param>
        /// <param name="p_live">Only show them, for a running agent.</param>
        /// <param name="p_onChanged">Called after a switch was flipped.</param>
        public SituationPanel(IMindView p_view, Situation p_situation, bool p_live, System.Action p_onChanged)
        {
            var card = new DesignerCard(p_live ? "What it believes" : "What if…",
                p_live ? "Read from the running agent." : "Flip switches and see what they would do.", "d_ViewToolOrbit");
            if (!p_live)
                card.AddHeaderItem(DesignerUI.Button("Reset", () => { p_situation.Reset(); p_onChanged(); }));

            foreach (AgentBeliefSO belief in p_situation.Switches.OrderBy(b => b.Label))
            {
                var toggle = new Toggle(belief.Label) { tooltip = belief.name };
                toggle.AddToClassList("md-switch");
                toggle.SetEnabled(!p_live);
                toggle.RegisterValueChangedCallback(e => { p_situation.Set(belief, e.newValue); p_onChanged(); });
                toggle.RegisterCallback<PointerEnterEvent>(_ => p_view.Highlight(belief));
                toggle.RegisterCallback<PointerLeaveEvent>(_ => p_view.Highlight(null));
                _toggles.Add((belief, toggle));
                card.Add(toggle);
            }
            Add(card);
        }

        public void Show(MindReading p_reading)
        {
            foreach ((AgentBeliefSO belief, Toggle toggle) in _toggles)
            {
                bool value = p_reading != null && p_reading.Value(belief);
                toggle.SetValueWithoutNotify(value);
                toggle.EnableInClassList("md-true", value);
            }
        }
    }
}
