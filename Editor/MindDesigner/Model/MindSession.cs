using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Greeny.AI.GOAP;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Greeny.Editor.MindDesigning
{
    /// <summary>
    /// All changes to the open domain go through here: each is one undo step, and stays unsaved until <see cref="Save"/>.
    /// Remembers how everything was, so <see cref="Revert"/> can put it back. Survives a domain reload with the window.
    /// </summary>
    [Serializable]
    public sealed class MindSession
    {
        [Serializable]
        private sealed class Original
        {
            public Object asset;
            public string json;
        }

        [SerializeField] private GoapDomainSO _domain;
        [SerializeField] private List<Original> _originals = new();
        [SerializeField] private List<Object> _created = new();

        public GoapDomainSO Domain => _domain;

        /// <summary>Raised after every change.</summary>
        [field: NonSerialized] public event Action Changed;

        public void Open(GoapDomainSO p_domain)
        {
            _domain = p_domain;
            _originals.Clear();
            _created.Clear();
            Remember();
        }

        /// <summary>
        /// Call after a domain reload: a script change can alter how parts are written, which isn't a change to them.
        /// </summary>
        public void Refresh()
        {
            foreach (Original original in _originals.Where(o => o.asset != null && !EditorUtility.IsDirty(o.asset)))
                original.json = EditorJsonUtility.ToJson(original.asset);
            Remember();
        }

        public bool IsDirty => _domain != null && (_created.Any(c => c != null) || Modified().Any());

        // ------------------------------------------------------------------ save, revert

        public void Save()
        {
            if (_domain == null) return;
            foreach (Object asset in Modified().Select(o => o.asset).Concat(_created).Where(a => a != null).ToList())
            {
                EditorUtility.SetDirty(asset);
                AssetDatabase.SaveAssetIfDirty(asset);
            }
            // Made here and dropped again (removed, or undone): don't leave a stray file.
            TrashCreated(p_onlyUnused: true);
            Open(_domain);
        }

        public void Revert()
        {
            foreach (Original original in Modified().ToList())
            {
                Undo.RegisterCompleteObjectUndo(original.asset, "Revert mind");
                EditorJsonUtility.FromJsonOverwrite(original.json, original.asset);
                EditorUtility.ClearDirty(original.asset);
            }
            TrashCreated(p_onlyUnused: false);
            Open(_domain);
            Changed?.Invoke();
        }

        private void TrashCreated(bool p_onlyUnused)
        {
            var used = new HashSet<Object>(Parts(_domain));
            foreach (Object asset in _created.Where(a => a != null && !(p_onlyUnused && used.Contains(a))).ToList())
                AssetDatabase.MoveAssetToTrash(AssetDatabase.GetAssetPath(asset));
        }

        private IEnumerable<Original> Modified() =>
            _originals.Where(o => o.asset != null && EditorJsonUtility.ToJson(o.asset) != o.json);

        /// <summary>Notes how every part is now. Parts already noted keep their first note.</summary>
        private void Remember()
        {
            if (_domain == null) return;
            var known = new HashSet<Object>(_originals.Select(o => o.asset).Concat(_created));
            foreach (Object part in Parts(_domain))
                if (known.Add(part)) _originals.Add(new Original { asset = part, json = EditorJsonUtility.ToJson(part) });
        }

        private static IEnumerable<Object> Parts(GoapDomainSO p_domain)
        {
            var actions = p_domain.actions.Where(a => a != null).ToList();
            var goals = p_domain.goals.Where(g => g != null).ToList();
            return new Object[] { p_domain }.Concat(goals).Concat(actions)
                .Concat(actions.Select(a => (Object)a.strategy))
                .Concat(p_domain.beliefs)
                .Concat(goals.SelectMany(g => g.desiredEffects))
                .Concat(actions.SelectMany(a => a.preconditions.Concat(a.effects)))
                .Where(o => o != null).Distinct();
        }

        // ------------------------------------------------------------------ changes

        /// <summary>Changes one part as one undo step.</summary>
        public void Change(ScriptableObject p_part, string p_what, Action p_change)
        {
            Undo.RecordObject(p_part, p_what);
            p_change();
            EditorUtility.SetDirty(p_part);
            Remember();
            Changed?.Invoke();
        }

        /// <summary>Several changes as one undo step.</summary>
        private void Group(string p_what, Action p_changes)
        {
            Undo.IncrementCurrentGroup();
            Undo.SetCurrentGroupName(p_what);
            int group = Undo.GetCurrentGroup();
            p_changes();
            Undo.CollapseUndoOperations(group);
        }

        public void SetPriority(AgentGoalSO p_goal, float p_priority) =>
            Change(p_goal, "Change priority", () => p_goal.priority = p_priority);

        /// <summary>
        /// Moves a goal to a place in the ladder (0 = top, counted without the goal itself) by giving it a priority
        /// between its new neighbours.
        /// </summary>
        public void MoveGoal(AgentGoalSO p_goal, IReadOnlyList<AgentGoalSO> p_ladder, int p_index)
        {
            var others = p_ladder.Where(g => g != p_goal).ToList();
            float? above = p_index > 0 ? others[p_index - 1].priority : null;
            float? below = p_index < others.Count ? others[p_index].priority : null;
            SetPriority(p_goal, PriorityBetween(above, below));
        }

        /// <summary>The roundest number between two priorities. Null means there is nothing on that side.</summary>
        public static float PriorityBetween(float? p_above, float? p_below)
        {
            if (p_above == null && p_below == null) return 1f;
            if (p_above == null) return Mathf.Floor(p_below.Value) + 1f;
            if (p_below == null) return p_above.Value > 1f ? Mathf.Ceil(p_above.Value) - 1f : p_above.Value * 0.5f;

            float middle = (p_above.Value + p_below.Value) * 0.5f;
            foreach (float scale in new[] { 1f, 2f, 10f, 20f, 100f })
            {
                float rounded = Mathf.Round(middle * scale) / scale;
                if (rounded < p_above.Value - 0.0001f && rounded > p_below.Value + 0.0001f) return rounded;
            }
            return middle;
        }

        public void AddBelief(ScriptableObject p_owner, List<AgentBeliefSO> p_list, AgentBeliefSO p_belief) => Group("Add belief", () =>
        {
            if (p_belief == null || p_list.Contains(p_belief)) return;
            ListBelief(p_belief);
            Change(p_owner, "Add belief", () => p_list.Add(p_belief));
        });

        public void RemoveBelief(ScriptableObject p_owner, List<AgentBeliefSO> p_list, AgentBeliefSO p_belief) =>
            Change(p_owner, "Remove belief", () => p_list.RemoveAll(b => b == p_belief));

        /// <summary>Puts a belief on the domain's list (the brain warns about beliefs that aren't).</summary>
        private void ListBelief(AgentBeliefSO p_belief)
        {
            if (!_domain.beliefs.Contains(p_belief)) Change(_domain, "Add belief", () => _domain.beliefs.Add(p_belief));
        }

        /// <summary>Adds an action to this mind and makes sure it brings about <paramref name="p_effect"/>.</summary>
        public void AddAction(AgentActionSO p_action, AgentBeliefSO p_effect) => Group("Add action", () =>
        {
            foreach (AgentBeliefSO belief in p_action.preconditions.Concat(p_action.effects).Where(b => b != null).Distinct().ToList())
                ListBelief(belief);
            if (!_domain.actions.Contains(p_action)) Change(_domain, "Add action", () => _domain.actions.Add(p_action));
            if (p_effect != null) AddBelief(p_action, p_action.effects, p_effect);
        });

        public void RemoveAction(AgentActionSO p_action) =>
            Change(_domain, "Remove action", () => _domain.actions.RemoveAll(a => a == p_action));

        public void AddGoal(AgentGoalSO p_goal) => Group("Add goal", () =>
        {
            foreach (AgentBeliefSO belief in p_goal.desiredEffects.Where(b => b != null).ToList()) ListBelief(belief);
            if (!_domain.goals.Contains(p_goal)) Change(_domain, "Add goal", () => _domain.goals.Add(p_goal));
        });

        public void RemoveGoal(AgentGoalSO p_goal) =>
            Change(_domain, "Remove goal", () => _domain.goals.RemoveAll(g => g == p_goal));

        /// <summary>Renames the asset. Returns what went wrong, or an empty text.</summary>
        public string Rename(ScriptableObject p_part, string p_name)
        {
            string error = AssetDatabase.RenameAsset(AssetDatabase.GetAssetPath(p_part), p_name);
            if (!string.IsNullOrEmpty(error)) return error;
            // Already on disk, so not something to save or revert.
            foreach (Original original in _originals.Where(o => o.asset == p_part))
            {
                string now = EditorJsonUtility.ToJson(p_part);
                var before = Object.Instantiate(p_part);
                EditorJsonUtility.FromJsonOverwrite(original.json, before);
                before.name = p_part.name;
                original.json = EditorJsonUtility.ToJson(before);
                if (now == original.json) EditorUtility.ClearDirty(p_part);
                Object.DestroyImmediate(before);
            }
            Changed?.Invoke();
            return "";
        }

        // ------------------------------------------------------------------ new assets

        public AgentGoalSO CreateGoal(string p_name)
        {
            var goal = (AgentGoalSO)Create(typeof(AgentGoalSO), "Goals", p_name);
            float lowest = _domain.goals.Where(g => g != null).Select(g => g.priority).DefaultIfEmpty(1f).Min();
            goal.priority = lowest + 0.5f; // above the fallback at the bottom
            AddGoal(goal);
            return goal;
        }

        /// <summary>A new action with a new strategy of the given type.</summary>
        public AgentActionSO CreateAction(Type p_strategy, string p_name, AgentBeliefSO p_effect)
        {
            var action = (AgentActionSO)Create(typeof(AgentActionSO), "Actions", p_name);
            action.strategy = (GoapStrategySO)Create(p_strategy, "Strategies", p_name.Replace(" ", ""));
            AddAction(action, p_effect);
            return action;
        }

        public AgentBeliefSO CreateBelief(Type p_type) =>
            (AgentBeliefSO)Create(p_type, "Beliefs", p_type.Name.EndsWith("Belief") ? p_type.Name[..^6] : p_type.Name);

        /// <summary>Gives this mind its own version of a goal, or of an action and its strategy, so changes no longer affect others.</summary>
        public ScriptableObject MakeOwnCopy(ScriptableObject p_part)
        {
            ScriptableObject copy = null;
            Group("Make own copy", () =>
            {
                copy = Copy(p_part, p_part is AgentGoalSO ? "Goals" : "Actions");
                if (copy is AgentActionSO action && action.strategy != null)
                    action.strategy = (GoapStrategySO)Copy(action.strategy, "Strategies");
                Change(_domain, "Make own copy", () =>
                {
                    if (copy is AgentGoalSO goalCopy) _domain.goals[_domain.goals.IndexOf((AgentGoalSO)p_part)] = goalCopy;
                    else _domain.actions[_domain.actions.IndexOf((AgentActionSO)p_part)] = (AgentActionSO)copy;
                });
            });
            return copy;
        }

        private ScriptableObject Copy(ScriptableObject p_source, string p_folder)
        {
            ScriptableObject copy = Object.Instantiate(p_source);
            Store(copy, p_folder, $"{p_source.name} ({DomainUsage.NameOf(_domain)})");
            return copy;
        }

        private ScriptableObject Create(Type p_type, string p_folder, string p_name)
        {
            ScriptableObject asset = ScriptableObject.CreateInstance(p_type);
            Store(asset, p_folder, p_name);
            return asset;
        }

        private void Store(ScriptableObject p_asset, string p_folder, string p_name)
        {
            string root = Path.GetDirectoryName(AssetDatabase.GetAssetPath(_domain))!.Replace('\\', '/');
            if (!AssetDatabase.IsValidFolder($"{root}/{p_folder}")) AssetDatabase.CreateFolder(root, p_folder);
            foreach (char c in Path.GetInvalidFileNameChars()) p_name = p_name.Replace(c.ToString(), "");
            AssetDatabase.CreateAsset(p_asset, AssetDatabase.GenerateUniqueAssetPath($"{root}/{p_folder}/{p_name}.asset"));
            _created.Add(p_asset);
        }
    }
}
