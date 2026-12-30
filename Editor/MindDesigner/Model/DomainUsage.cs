using System;
using System.Collections.Generic;
using System.Linq;
using Greeny.AI.GOAP;
using UnityEditor;
using UnityEngine;

namespace Greeny.Editor.MindDesigning
{
    /// <summary>Which characters use which domain, and which parts are shared between domains. Read once, until <see cref="Refresh"/>.</summary>
    public sealed class DomainUsage
    {
        private readonly Dictionary<GoapDomainSO, List<GameObject>> _users = new();

        public IReadOnlyList<GoapDomainSO> Domains { get; private set; } = Array.Empty<GoapDomainSO>();

        public DomainUsage() => Refresh();

        public void Refresh()
        {
            _users.Clear();
            var byPath = new Dictionary<string, GoapDomainSO>();
            foreach (string guid in AssetDatabase.FindAssets("t:" + nameof(GoapDomainSO), new[] { "Assets" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (path.StartsWith("Assets/Samples/")) continue;
                var domain = AssetDatabase.LoadAssetAtPath<GoapDomainSO>(path);
                if (domain == null) continue;
                byPath[path] = domain;
                _users[domain] = new List<GameObject>();
            }
            Domains = byPath.Values.OrderBy(NameOf).ToList();
            if (byPath.Count == 0) return;

            // Direct references only: variants that inherit their base's domain would just repeat it.
            foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                foreach (string dependency in AssetDatabase.GetDependencies(path, false))
                {
                    if (!byPath.TryGetValue(dependency, out GoapDomainSO domain)) continue;
                    var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                    GoapBrain brain = prefab != null ? prefab.GetComponentInChildren<GoapBrain>(true) : null;
                    if (brain != null && brain.Domain == domain) _users[domain].Add(prefab);
                }
            }
        }

        public IReadOnlyList<GameObject> UsersOf(GoapDomainSO p_domain) =>
            p_domain != null && _users.TryGetValue(p_domain, out List<GameObject> users) ? users : (IReadOnlyList<GameObject>)Array.Empty<GameObject>();

        /// <summary>The kind of brain that runs a domain, or null when no prefab uses it.</summary>
        public Type BrainOf(GoapDomainSO p_domain) =>
            UsersOf(p_domain).Select(u => u.GetComponentInChildren<GoapBrain>(true).GetType()).FirstOrDefault();

        /// <summary>The other domains that use a goal, action or strategy.</summary>
        public IEnumerable<GoapDomainSO> OthersWith(ScriptableObject p_part, GoapDomainSO p_domain) => Domains.Where(d =>
            d != null && d != p_domain && p_part switch
            {
                AgentGoalSO goal => d.goals.Contains(goal),
                AgentActionSO action => d.actions.Contains(action),
                GoapStrategySO strategy => d.actions.Any(a => a != null && a.strategy == strategy),
                _ => false
            });

        /// <summary>"GuardGoapDomain" reads "Guard".</summary>
        public static string NameOf(GoapDomainSO p_domain)
        {
            string name = p_domain.name.Replace("GoapDomain", "").Replace("Domain", "").Trim();
            return ObjectNames.NicifyVariableName(name.Length > 0 ? name : p_domain.name);
        }
    }
}
