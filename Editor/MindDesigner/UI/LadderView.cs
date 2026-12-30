using System;
using System.Collections.Generic;
using System.Linq;
using Greeny.AI.GOAP;
using Greeny.Editor.CharacterDesigning;
using UnityEngine;
using UnityEngine.UIElements;

namespace Greeny.Editor.MindDesigning
{
    /// <summary>The goals from most to least important, each with its recipes. Drag the number of a goal to move it.</summary>
    internal sealed class LadderView : ScrollView
    {
        private const float DragThreshold = 6f;
        private static readonly Color s_top = new(0.90f, 0.36f, 0.30f);
        private static readonly Color s_middle = new(0.87f, 0.68f, 0.33f);
        private static readonly Color s_bottom = new(0.38f, 0.62f, 0.72f);

        private readonly IMindView _view;
        private readonly VisualElement _dropLine;
        private readonly List<GoalRung> _rungs = new();
        private MindReading _reading;

        public LadderView(IMindView p_view) : base(ScrollViewMode.Vertical)
        {
            _view = p_view;
            horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            AddToClassList("md-ladder");
            _dropLine = new VisualElement { pickingMode = PickingMode.Ignore };
            _dropLine.AddToClassList("md-drop-line");
        }

        public void Rebuild()
        {
            Vector2 scroll = scrollOffset;
            Clear();
            _rungs.Clear();
            if (_view.Model == null) return;

            IReadOnlyList<AgentGoalSO> goals = _view.Model.Goals;
            for (int i = 0; i < goals.Count; i++)
            {
                float t = goals.Count > 1 ? i / (goals.Count - 1f) : 0f;
                Color color = t < 0.5f ? Color.Lerp(s_top, s_middle, t * 2f) : Color.Lerp(s_middle, s_bottom, t * 2f - 1f);
                var rung = new GoalRung(goals[i], _view, color);
                EnableDrag(rung);
                _rungs.Add(rung);
                Add(rung);
            }

            var loose = _view.Model.Actions.Where(a => !goals.Any(g => _view.Model.RecipesOf(g).Any(r => r.Steps.Contains(a)))).ToList();
            if (loose.Count > 0)
            {
                Add(DesignerUI.Label("Not part of any goal", "md-section"));
                var row = new VisualElement();
                row.AddToClassList("md-loose");
                foreach (AgentActionSO action in loose) row.Add(new ActionCard(action, _view, Color.gray));
                Add(row);
            }

            if (_view.CanEdit)
                Add(DesignerUI.Button("+ Goal", () => PartMenus.Goals(_view, _view.Select), "cd-btn-accent", "md-add-goal"));

            Add(_dropLine);
            _dropLine.style.display = DisplayStyle.None;
            Show(_reading);
            MarkSelected(_view.Selected);
            schedule.Execute(() => scrollOffset = scroll);
        }

        public void Show(MindReading p_reading)
        {
            _reading = p_reading;
            foreach (GoalRung rung in _rungs) rung.Show(p_reading);
            this.Query<BeliefChip>().ForEach(c => c.Show(p_reading));
        }

        public void Highlight(AgentBeliefSO p_belief)
        {
            this.Query<BeliefChip>().ForEach(c => c.EnableInClassList("md-lit", p_belief != null && c.Belief == p_belief));
            // The action that brings it about has no chip for it.
            this.Query<ActionCard>().ForEach(c => c.EnableInClassList("md-lit", p_belief != null && c.Action.effects.Contains(p_belief)));
        }

        public void MarkSelected(ScriptableObject p_part)
        {
            foreach (GoalRung rung in _rungs) rung.EnableInClassList("md-selected", p_part != null && rung.Goal == p_part);
            this.Query<ActionCard>().ForEach(c => c.EnableInClassList("md-selected", p_part != null && c.Action == p_part));
        }

        public void ScrollToPart(ScriptableObject p_part)
        {
            VisualElement target = _rungs.FirstOrDefault(r => r.Goal == p_part)
                ?? (VisualElement)this.Query<ActionCard>().Where(c => c.Action == p_part).First()
                ?? this.Query<BeliefChip>().Where(c => c.Belief == p_part).First();
            if (target != null) ScrollTo(target);
        }

        // ------------------------------------------------------------------ drag

        private void EnableDrag(GoalRung p_rung)
        {
            VisualElement grip = p_rung.Grip;
            Vector2 start = default;
            bool dragging = false;

            grip.RegisterCallback<PointerDownEvent>(e =>
            {
                if (e.button != 0 || !_view.CanEdit) return;
                start = e.position;
                dragging = false;
                grip.CapturePointer(e.pointerId);
            });
            grip.RegisterCallback<PointerMoveEvent>(e =>
            {
                if (!grip.HasPointerCapture(e.pointerId)) return;
                if (!dragging && Vector2.Distance(start, e.position) < DragThreshold) return;
                dragging = true;
                p_rung.AddToClassList("md-dragged");
                ShowDropLine(IndexAt(p_rung, e.position.y), p_rung);
            });
            grip.RegisterCallback<PointerUpEvent>(e =>
            {
                if (!grip.HasPointerCapture(e.pointerId)) return;
                grip.ReleasePointer(e.pointerId);
                p_rung.RemoveFromClassList("md-dragged");
                _dropLine.style.display = DisplayStyle.None;
                if (!dragging) return;

                e.StopPropagation();
                int index = IndexAt(p_rung, e.position.y);
                if (index != _rungs.IndexOf(p_rung)) _view.Session.MoveGoal(p_rung.Goal, _view.Model.Goals, index);
            });
        }

        /// <summary>Where a dragged rung would land, counted without the rung itself.</summary>
        private int IndexAt(GoalRung p_dragged, float p_y) => _rungs.Count(r => r != p_dragged && r.worldBound.center.y < p_y);

        private void ShowDropLine(int p_index, GoalRung p_dragged)
        {
            var others = _rungs.Where(r => r != p_dragged).ToList();
            if (others.Count == 0) return;
            float y = p_index < others.Count ? others[p_index].layout.yMin - 4f : others[^1].layout.yMax + 2f;
            _dropLine.style.display = DisplayStyle.Flex;
            _dropLine.style.top = y;
        }
    }

    /// <summary>One goal with its recipes.</summary>
    internal sealed class GoalRung : VisualElement
    {
        private readonly IMindView _view;
        private readonly Color _color;
        private readonly Label _state;
        private readonly VisualElement _body;
        private readonly List<RecipeRow> _rows = new();
        private RecipeRow _detour;

        public AgentGoalSO Goal { get; }
        public VisualElement Grip { get; }

        public GoalRung(AgentGoalSO p_goal, IMindView p_view, Color p_color)
        {
            Goal = p_goal;
            _view = p_view;
            _color = p_color;
            AddToClassList("md-rung");

            Grip = new VisualElement { tooltip = p_view.CanEdit ? "Priority. Drag to move this goal up or down." : "Priority" };
            Grip.AddToClassList("md-grip");
            Grip.style.backgroundColor = new Color(p_color.r, p_color.g, p_color.b, 0.22f);
            Grip.style.borderLeftColor = p_color;
            Grip.Add(DesignerUI.Label(p_goal.priority.ToString("0.##"), "md-priority"));
            Add(Grip);

            _body = new VisualElement();
            _body.AddToClassList("md-rung-body");
            Add(_body);

            var header = new VisualElement();
            header.AddToClassList("md-rung-header");
            header.Add(DesignerUI.Label(p_goal.name, "md-goal-name"));
            header.Add(DesignerUI.Label("wants", "md-word"));
            foreach (AgentBeliefSO want in p_goal.desiredEffects.Where(b => b != null).Distinct()) header.Add(new BeliefChip(want, p_view));
            _state = DesignerUI.Label("", "md-state");
            header.Add(_state);
            _body.Add(header);

            IReadOnlyList<Recipe> recipes = p_view.Model.RecipesOf(p_goal);
            foreach (Recipe recipe in recipes)
            {
                var row = new RecipeRow(recipe, p_view, p_color);
                _rows.Add(row);
                _body.Add(row);
            }
            if (recipes.Count == 0) _body.Add(DesignerUI.Hint("No way to do this yet."));

            if (p_view.CanEdit)
                _body.Add(DesignerUI.Button(recipes.Count == 0 ? "+ a way to do this" : "+ another way", AddWay, "cd-suggest", "md-add-way"));

            RegisterCallback<ClickEvent>(e => p_view.Select(p_goal));
        }

        private void AddWay()
        {
            AgentBeliefSO effect = Goal.desiredEffects.FirstOrDefault(b => b != null && Situation.IsNeverTrue(b))
                                   ?? Goal.desiredEffects.FirstOrDefault(b => b != null);
            if (effect != null) PartMenus.Actions(_view, effect, _view.Select);
            else PartMenus.Beliefs(_view, Goal.desiredEffects, b => _view.Session.AddBelief(Goal, Goal.desiredEffects, b));
        }

        public void Show(MindReading p_reading)
        {
            GoalState state = default;
            bool known = p_reading != null && p_reading.Goals.TryGetValue(Goal, out state);
            EnableInClassList("md-chosen", known && state == GoalState.Chosen);
            EnableInClassList("md-idle", known && state is GoalState.Satisfied or GoalState.Blocked);
            EnableInClassList("md-waiting", known && state == GoalState.Waiting);
            _state.text = !known ? "" : state switch
            {
                GoalState.Chosen => "DOING THIS",
                GoalState.Satisfied => "nothing to do",
                // A running agent finishes its action first, unless something interrupts it.
                GoalState.Waiting when p_reading.Goal == null || Goal.priority > p_reading.Goal.priority => "up next",
                GoalState.Waiting => "possible, less important",
                _ => p_reading.BlockerOf(_view.Model.RecipesOf(Goal)) is { } blocker ? $"needs: {blocker.Label}" : "no way to do it"
            };

            _detour?.RemoveFromHierarchy();
            _detour = null;
            bool chosen = known && state == GoalState.Chosen;
            RecipeRow match = chosen ? _rows.FirstOrDefault(r => r.Recipe.Match(p_reading.Plan) >= 0) : null;
            if (chosen && match == null && p_reading.Plan.Count > 0)
            {
                // The planner found a route that isn't one of the recipes, e.g. calming down first.
                _detour = new RecipeRow(new Recipe(Enumerable.Empty<AgentBeliefSO>(), p_reading.Plan), _view, _color);
                _detour.AddToClassList("md-detour");
                _body.Insert(1, _detour);
                match = _detour;
            }
            foreach (RecipeRow row in _rows) row.Show(row == match ? p_reading : null);
            _detour?.Show(p_reading);
        }
    }

    /// <summary>One way to reach a goal: conditions, then the actions in order.</summary>
    internal sealed class RecipeRow : VisualElement
    {
        private readonly List<ActionCard> _cards = new();

        public Recipe Recipe { get; }

        public RecipeRow(Recipe p_recipe, IMindView p_view, Color p_color)
        {
            Recipe = p_recipe;
            AddToClassList("md-recipe");

            var conditions = new VisualElement();
            conditions.AddToClassList("md-conditions");
            conditions.Add(DesignerUI.Label(p_recipe.Conditions.Count > 0 ? "when" : "any time", "md-word"));
            foreach (AgentBeliefSO condition in p_recipe.Conditions)
            {
                var chip = new BeliefChip(condition, p_view);
                string fixes = string.Join(", ", p_view.Model.ProvidersOf(condition).Select(a => a.name));
                if (fixes.Length > 0) chip.tooltip += $"\nCan also be brought about by: {fixes}";
                conditions.Add(chip);
            }
            Add(conditions);

            var steps = new VisualElement();
            steps.AddToClassList("md-steps");
            foreach (AgentActionSO step in p_recipe.Steps)
            {
                steps.Add(DesignerUI.Label("›", "md-arrow"));
                var card = new ActionCard(step, p_view, p_color);
                _cards.Add(card);
                steps.Add(card);
            }
            Add(steps);

            Label cost = DesignerUI.Label($"effort {p_recipe.Cost:0.##}", "md-cost");
            cost.tooltip = "Total effort. Of the ways that are possible, agents go for the least effort.";
            Add(cost);
        }

        /// <summary>Null when this isn't the recipe being followed.</summary>
        public void Show(MindReading p_reading)
        {
            EnableInClassList("md-active", p_reading != null);
            int first = p_reading != null ? Recipe.Match(p_reading.Plan) : 0;
            for (int i = 0; i < _cards.Count; i++)
            {
                _cards[i].EnableInClassList("md-planned", p_reading != null && i >= first);
                _cards[i].EnableInClassList("md-now", p_reading != null && i == first + p_reading.Step);
                _cards[i].EnableInClassList("md-done", p_reading != null && i < first + p_reading.Step);
            }
        }
    }

    /// <summary>An action: pictogram, name and effort.</summary>
    internal sealed class ActionCard : VisualElement
    {
        public AgentActionSO Action { get; }

        public ActionCard(AgentActionSO p_action, IMindView p_view, Color p_color)
        {
            Action = p_action;
            AddToClassList("md-action");
            style.borderBottomColor = p_color;
            Add(new MindIcon(MindIcons.KeyOf(p_action)));
            Add(DesignerUI.Label(p_action.name, "md-action-name"));
            tooltip = $"Effort {p_action.cost:0.##}\nSo that: {string.Join(", ", p_action.effects.Where(b => b != null).Distinct().Select(b => b.Label))}";
            RegisterCallback<ClickEvent>(e => { p_view.Select(p_action); e.StopPropagation(); });
        }
    }
}
