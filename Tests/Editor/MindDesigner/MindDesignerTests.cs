using System;
using System.Collections.Generic;
using System.Linq;
using Greeny.AI.GOAP;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Greeny.Editor.MindDesigning.Tests
{
    /// <summary>A small mind, built in memory: survive (regroup or flee), fight (chase or search, then attack), wander.</summary>
    public class MindDesignerTests
    {
        private readonly List<Object> _made = new();
        private readonly Dictionary<Type, AgentBeliefSO> _beliefs = new();
        private GoapDomainSO _domain;
        private AgentGoalSO _survive, _fight, _wander;

        [SetUp]
        public void SetUp()
        {
            _domain = Make<GoapDomainSO>("Test");
            Action("Regroup", 1f, new[] { B<IsScaredBelief>(), B<AllyDetectedBelief>() }, B<SafeFromThreatBelief>());
            Action("Flee", 2f, new[] { B<IsScaredBelief>() }, B<SafeFromThreatBelief>());
            Action("Attack", 1f, new[] { B<NotScaredBelief>(), B<TargetInAttackRangeBelief>() }, B<AttackingTargetBelief>());
            Action("Chase", 1f, new[] { B<NotScaredBelief>(), B<IsSeeingTargetBelief>() }, B<TargetInAttackRangeBelief>());
            Action("Search", 2f, new[] { B<NotScaredBelief>(), B<TargetRecentlySeenBelief>() }, B<TargetInAttackRangeBelief>());
            Action("Wander", 1f, Array.Empty<AgentBeliefSO>(), B<WanderingBelief>());
            _survive = Goal("Survive", 6f, B<SafeFromThreatBelief>());
            _fight = Goal("Fight", 5f, B<AttackingTargetBelief>());
            _wander = Goal("Wander", 1f, B<WanderingBelief>());
        }

        [TearDown]
        public void TearDown()
        {
            foreach (Object made in _made) Object.DestroyImmediate(made);
            _made.Clear();
            _beliefs.Clear();
        }

        // ------------------------------------------------------------------ recipes

        [Test]
        public void Recipes_ChainActionsAndPutTheCheapestFirst()
        {
            var recipes = new MindModel(_domain).RecipesOf(_fight);
            CollectionAssert.AreEqual(new[] { "Chase>Attack", "Search>Attack" }, recipes.Select(Steps));
            Assert.AreEqual(2f, recipes[0].Cost);
            CollectionAssert.AreEquivalent(new[] { B<NotScaredBelief>(), B<IsSeeingTargetBelief>() }, recipes[0].Conditions);
        }

        [Test]
        public void Recipes_KeepSituationsAsConditions()
        {
            // Something also calms them down: that is no step towards every fight.
            Action("Calm down", 1f, Array.Empty<AgentBeliefSO>(), B<NotScaredBelief>());
            CollectionAssert.AreEqual(new[] { "Chase>Attack", "Search>Attack" }, new MindModel(_domain).RecipesOf(_fight).Select(Steps));
        }

        [Test]
        public void Recipes_LeaveOutDetours()
        {
            AgentActionSO attack = _domain.actions.First(a => a.name == "Attack");
            _fight.desiredEffects.Insert(0, B<AgentMovingBelief>());
            attack.effects.Add(B<AgentMovingBelief>());
            _domain.actions.First(a => a.name == "Wander").effects.Add(B<AgentMovingBelief>());
            CollectionAssert.AreEqual(new[] { "Chase>Attack", "Search>Attack" }, new MindModel(_domain).RecipesOf(_fight).Select(Steps));
        }

        [Test]
        public void Recipes_SurviveActionsThatNeedEachOther()
        {
            AgentGoalSO goal = Goal("Loop", 2f, B<CorpseDetectedBelief>());
            Action("A", 1f, new[] { B<AlliesAlertedToCorpseBelief>() }, B<CorpseDetectedBelief>());
            Action("B", 1f, new[] { B<CorpseDetectedBelief>() }, B<AlliesAlertedToCorpseBelief>());
            CollectionAssert.AreEqual(new[] { "B>A" }, new MindModel(_domain).RecipesOf(goal).Select(Steps));
        }

        [Test]
        public void Recipe_MatchesAPlanThatSkipsItsFirstSteps()
        {
            Recipe recipe = new MindModel(_domain).RecipesOf(_fight)[0];
            Assert.AreEqual(0, recipe.Match(recipe.Steps));
            Assert.AreEqual(1, recipe.Match(new[] { recipe.Steps[1] }));
            Assert.AreEqual(-1, recipe.Match(new[] { recipe.Steps[0] }));
        }

        // ------------------------------------------------------------------ what if

        [Test]
        public void WhatIf_NothingGoingOn_Wanders() => AssertPlan(_wander, "Wander");

        [Test]
        public void WhatIf_Scared_FleesOrRegroups()
        {
            AssertPlan(_survive, "Flee", typeof(IsScaredBelief), typeof(TargetRecentlySeenBelief));
            AssertPlan(_survive, "Regroup", typeof(IsScaredBelief), typeof(TargetRecentlySeenBelief), typeof(AllyDetectedBelief));
        }

        [Test]
        public void WhatIf_Target_ChasesSearchesOrAttacks()
        {
            AssertPlan(_fight, "Chase>Attack", typeof(IsSeeingTargetBelief));
            AssertPlan(_fight, "Search>Attack", typeof(TargetRecentlySeenBelief));
            AssertPlan(_fight, "Attack", typeof(TargetInAttackRangeBelief));
        }

        [Test]
        public void WhatIf_TellsWhyGoalsArentDone()
        {
            MindReading reading = Read(typeof(IsScaredBelief), typeof(TargetRecentlySeenBelief));
            Assert.AreEqual(GoalState.Chosen, reading.Goals[_survive]);
            Assert.AreEqual(GoalState.Blocked, reading.Goals[_fight]);
            Assert.AreEqual(GoalState.Waiting, reading.Goals[_wander]);
            Assert.AreEqual(B<NotScaredBelief>(), reading.BlockerOf(new MindModel(_domain).RecipesOf(_fight)));
            Assert.AreEqual(GoalState.Satisfied, Read().Goals[_survive]);
        }

        [Test]
        public void Situation_SwitchesFollowEachOther()
        {
            var situation = new Situation(new MindModel(_domain));
            CollectionAssert.DoesNotContain(situation.Switches, B<NotScaredBelief>());
            CollectionAssert.DoesNotContain(situation.Switches, B<WanderingBelief>());

            situation.Set(B<TargetInAttackRangeBelief>(), true);
            Assert.IsTrue(situation.Value(B<IsSeeingTargetBelief>()));
            situation.Set(B<IsSeeingTargetBelief>(), false);
            Assert.IsFalse(situation.Value(B<TargetInAttackRangeBelief>()), "can't be in range without being seen");

            Assert.IsTrue(situation.Value(B<NotScaredBelief>()));
            situation.Set(B<IsScaredBelief>(), true);
            Assert.IsFalse(situation.Value(B<NotScaredBelief>()));
        }

        // ------------------------------------------------------------------ binding

        [Test]
        public void Binding_BindsUnlistedBeliefsAndSkipsActionsWithoutStrategy()
        {
            _domain.beliefs.Remove(B<IsScaredBelief>());
            _domain.actions.First(a => a.name == "Wander").strategy = null;
            var binding = new GoapDomainBinding(_domain, _ => false);
            CollectionAssert.AreEqual(new[] { B<IsScaredBelief>().name }, binding.MissingFromDomain);
            Assert.AreEqual(_domain.actions.Count - 1, binding.Actions.Count);
            Assert.AreEqual(2, binding.Actions.First(a => a.Name == "Regroup").Preconditions.Count);
            Assert.AreEqual(_fight, binding.GoalAssets[binding.Goals.First(g => g.Name == "Fight")]);
        }

        // ------------------------------------------------------------------ checks

        [Test]
        public void Checks_HealthyMindHasNoIssues() =>
            CollectionAssert.IsEmpty(GoapChecks.Run(new MindModel(_domain, typeof(GOAPMotor))).Select(i => i.Message));

        [Test]
        public void Checks_FindProblems()
        {
            Goal("Impossible", 3f, B<HasPatrolPathBelief>());
            Goal("Tied", 5f, B<AttackingTargetBelief>());
            Action("Pointless", 1f, Array.Empty<AgentBeliefSO>(), B<BloodHandledBelief>());
            _domain.actions.First(a => a.name == "Wander").effects.Add(B<WanderingBelief>());
            _domain.actions.First(a => a.name == "Flee").strategy = null;
            _domain.beliefs.Remove(B<IsScaredBelief>());

            var messages = GoapChecks.Run(new MindModel(_domain, typeof(GOAPMotor))).Select(i => i.Message).ToList();
            foreach (string part in new[] { "Impossible wants", "Fight and Tied have the same priority", "Pointless is never used",
                         "Wander has", "Flee has no behaviour", "isn't on the domain's belief list" })
                Assert.IsTrue(messages.Any(m => m.Contains(part)), $"Nothing about \"{part}\" in:\n{string.Join("\n", messages)}");
            Assert.AreEqual(6, messages.Count, string.Join("\n", messages));
        }

        [Test]
        public void Checks_FindPartsForAnotherBrain() => Assert.IsTrue(
            GoapChecks.Run(new MindModel(_domain, typeof(GoapBrain))).Any(i => i.Message.Contains("made for a GOAPMotor")));

        // ------------------------------------------------------------------ priorities

        [TestCase(5f, 4f, 4.5f)]
        [TestCase(6f, 4f, 5f)]
        [TestCase(2.3f, 2.2f, 2.25f)]
        [TestCase(4.6f, 4.2f, 4.5f)]
        public void Priority_LandsOnARoundNumberInBetween(float p_above, float p_below, float p_expected) =>
            Assert.AreEqual(p_expected, MindSession.PriorityBetween(p_above, p_below), 0.0001f);

        [Test]
        public void Priority_AtTheEnds()
        {
            Assert.AreEqual(7f, MindSession.PriorityBetween(null, 6f));
            Assert.AreEqual(1f, MindSession.PriorityBetween(2f, null));
            Assert.AreEqual(0.5f, MindSession.PriorityBetween(1f, null));
        }

        // ------------------------------------------------------------------ helpers

        private void AssertPlan(AgentGoalSO p_goal, string p_steps, params Type[] p_on)
        {
            MindReading reading = Read(p_on);
            Assert.AreEqual(p_goal, reading.Goal);
            Assert.AreEqual(p_steps, string.Join(">", reading.Plan.Select(a => a.name)));
        }

        private MindReading Read(params Type[] p_on)
        {
            var model = new MindModel(_domain);
            var situation = new Situation(model);
            foreach (Type type in p_on) situation.Set(_beliefs[type], true);
            return new WhatIfSource(model, situation).Read();
        }

        private static string Steps(Recipe p_recipe) => string.Join(">", p_recipe.Steps.Select(s => s.name));

        private T Make<T>(string p_name) where T : ScriptableObject
        {
            var asset = ScriptableObject.CreateInstance<T>();
            asset.name = p_name;
            _made.Add(asset);
            return asset;
        }

        private AgentBeliefSO B<T>() where T : AgentBeliefSO
        {
            if (_beliefs.TryGetValue(typeof(T), out AgentBeliefSO belief)) return belief;
            belief = Make<T>(typeof(T).Name.Replace("Belief", ""));
            _beliefs[typeof(T)] = belief;
            _domain.beliefs.Add(belief);
            return belief;
        }

        private void Action(string p_name, float p_cost, AgentBeliefSO[] p_when, AgentBeliefSO p_soThat)
        {
            var action = Make<AgentActionSO>(p_name);
            action.cost = p_cost;
            action.strategy = Make<IdleStrategySO>(p_name);
            action.preconditions = p_when.ToList();
            action.effects = new List<AgentBeliefSO> { p_soThat };
            _domain.actions.Add(action);
        }

        private AgentGoalSO Goal(string p_name, float p_priority, AgentBeliefSO p_wants)
        {
            var goal = Make<AgentGoalSO>(p_name);
            goal.priority = p_priority;
            goal.desiredEffects = new List<AgentBeliefSO> { p_wants };
            _domain.goals.Add(goal);
            return goal;
        }
    }
}
