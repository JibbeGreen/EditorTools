using System;
using System.Collections.Generic;
using System.Linq;
using Greeny.AI.GOAP;
using UnityEditor;
using UnityEngine;

namespace Greeny.Editor.MindDesigning
{
    /// <summary>The pick lists for adding things. They only offer what works with this kind of brain.</summary>
    internal static class PartMenus
    {
        public static void Beliefs(IMindView p_view, IReadOnlyCollection<AgentBeliefSO> p_except, Action<AgentBeliefSO> p_onPick)
        {
            var menu = new GenericMenu();
            foreach (AgentBeliefSO belief in p_view.Model.Beliefs.Where(b => !p_except.Contains(b)).OrderBy(b => b.Label))
                menu.AddItem(new GUIContent(Safe(belief.Label)), false, () => p_onPick(belief));

            menu.AddSeparator("");
            foreach (AgentBeliefSO belief in Assets<AgentBeliefSO>()
                         .Where(b => !p_view.Model.Beliefs.Contains(b) && Fits(b.RequiredBrain, p_view)).OrderBy(b => b.Label))
                menu.AddItem(new GUIContent("From other minds/" + Safe(belief.Label)), false, () => p_onPick(belief));

            foreach (Type type in Types<AgentBeliefSO>(p_view, b => b.RequiredBrain))
                menu.AddItem(new GUIContent("New/" + Safe(GoapInfoAttribute.Of(type)?.Label ?? Name(type, "Belief"))), false,
                    () => p_onPick(p_view.Session.CreateBelief(type)));
            menu.ShowAsContext();
        }

        /// <summary>Another way to bring about <paramref name="p_effect"/>.</summary>
        public static void Actions(IMindView p_view, AgentBeliefSO p_effect, Action<AgentActionSO> p_onAdded)
        {
            void Use(AgentActionSO p_action)
            {
                p_view.Session.AddAction(p_action, p_effect);
                p_onAdded(p_action);
            }

            var menu = new GenericMenu();
            foreach (AgentActionSO action in p_view.Model.Actions.Where(a => !a.effects.Contains(p_effect)).OrderBy(a => a.name))
                menu.AddItem(new GUIContent("Use an action of this mind/" + Safe(action.name)), false, () => Use(action));
            foreach (AgentActionSO action in Assets<AgentActionSO>().Where(a => !p_view.Model.Actions.Contains(a)
                         && a.strategy != null && Fits(a.strategy.RequiredBrain, p_view)).OrderBy(a => a.name))
                menu.AddItem(new GUIContent("Use an action of another mind/" + Safe(action.name)), false, () => Use(action));
            menu.AddSeparator("");
            foreach (Type type in Types<GoapStrategySO>(p_view, s => s.RequiredBrain))
            {
                string name = Name(type, "StrategySO");
                menu.AddItem(new GUIContent("New action/" + Safe(name)), false,
                    () => p_onAdded(p_view.Session.CreateAction(type, name, p_effect)));
            }
            menu.ShowAsContext();
        }

        public static void Goals(IMindView p_view, Action<AgentGoalSO> p_onAdded)
        {
            var menu = new GenericMenu();
            menu.AddItem(new GUIContent("New goal"), false, () => p_onAdded(p_view.Session.CreateGoal("New Goal")));
            menu.AddSeparator("");
            foreach (AgentGoalSO goal in Assets<AgentGoalSO>().Where(g => !p_view.Model.Goals.Contains(g)
                         && g.desiredEffects.All(b => b == null || Fits(b.RequiredBrain, p_view))).OrderBy(g => g.name))
                menu.AddItem(new GUIContent("From another mind/" + Safe(goal.name)), false, () =>
                {
                    p_view.Session.AddGoal(goal);
                    p_onAdded(goal);
                });
            menu.ShowAsContext();
        }

        private static bool Fits(Type p_needs, IMindView p_view) => p_needs.IsAssignableFrom(p_view.Model.BrainType);

        /// <summary>A slash would open a submenu.</summary>
        private static string Safe(string p_text) => p_text.Replace('/', '∕');

        private static string Name(Type p_type, string p_suffix) =>
            ObjectNames.NicifyVariableName(p_type.Name.EndsWith(p_suffix) ? p_type.Name[..^p_suffix.Length] : p_type.Name);

        private static IEnumerable<T> Assets<T>() where T : ScriptableObject => AssetDatabase.FindAssets("t:" + typeof(T).Name, new[] { "Assets" })
            .Select(AssetDatabase.GUIDToAssetPath).Where(p => !p.StartsWith("Assets/Samples/"))
            .Select(AssetDatabase.LoadAssetAtPath<T>).Where(a => a != null);

        private static IEnumerable<Type> Types<T>(IMindView p_view, Func<T, Type> p_brain) where T : ScriptableObject
        {
            var fitting = new List<Type>();
            foreach (Type type in TypeCache.GetTypesDerivedFrom<T>().Where(t => !t.IsAbstract && !t.IsGenericType))
            {
                // Which brain it needs is an instance property.
                var probe = (T)ScriptableObject.CreateInstance(type);
                if (probe == null) continue;
                if (Fits(p_brain(probe), p_view)) fitting.Add(type);
                UnityEngine.Object.DestroyImmediate(probe);
            }
            return fitting.OrderBy(t => t.Name);
        }
    }
}
