using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Greeny.Editor.CharacterDesigning
{
    /// <summary>
    /// The character list on the right: named characters under the profile's folder, grouped by sub-folder, plus the
    /// class templates. Cards show a bust thumbnail, the display name and the class badge.
    /// </summary>
    internal sealed class RosterView : VisualElement
    {
        private readonly ToolbarSearchField _search;
        private readonly ScrollView _scroll;
        private readonly List<(GameObject Prefab, Image Image)> _pendingThumbs = new();
        private readonly Action<string> _onPick;
        private string _selectedPath;

        public RosterView(Action<string> p_onPick)
        {
            _onPick = p_onPick;
            AddToClassList("cd-roster");

            var header = new VisualElement();
            header.AddToClassList("cd-roster-header");
            header.Add(DesignerUI.Label("Roster", "cd-roster-title"));
            header.Add(DesignerUI.IconButton("d_Refresh", "Rescan characters", Refresh, "cd-roster-refresh"));
            Add(header);

            _search = new ToolbarSearchField();
            _search.AddToClassList("cd-roster-search");
            _search.RegisterValueChangedCallback(_ => Refresh());
            Add(_search);

            _scroll = new ScrollView(ScrollViewMode.Vertical);
            _scroll.AddToClassList("cd-roster-scroll");
            Add(_scroll);

            _scroll.schedule.Execute(PumpThumbnails).Every(60);
        }

        public void Select(string p_path)
        {
            _selectedPath = p_path;
            _scroll.Query(className: "cd-roster-card").ForEach(card =>
                card.EnableInClassList("cd-selected", (string)card.userData == p_path));
        }

        public void Refresh()
        {
            _scroll.Clear();
            _pendingThumbs.Clear();
            CharacterDesignerProfile profile = CharacterDesignerProfile.Active;
            string filter = _search.value?.Trim() ?? "";

            var groups = new List<(string Group, List<GameObject> Prefabs)>();
            string root = profile.charactersFolder?.TrimEnd('/');
            if (!string.IsNullOrEmpty(root) && AssetDatabase.IsValidFolder(root))
            {
                foreach (IGrouping<string, GameObject> group in AssetDatabase.FindAssets("t:Prefab", new[] { root })
                             .Select(AssetDatabase.GUIDToAssetPath)
                             .Where(p => !p.Contains("/Editor/"))
                             .Select(AssetDatabase.LoadAssetAtPath<GameObject>)
                             .Where(p => p != null && profile.ClassOf(p) != null)
                             .GroupBy(p => GroupOf(root, AssetDatabase.GetAssetPath(p)))
                             .OrderBy(g => g.Key))
                {
                    groups.Add((group.Key, group.OrderBy(p => CharacterDesignerExtension.DisplayName(p)).ToList()));
                }
            }
            List<GameObject> classes = profile.classes.Where(c => c.prefab != null).Select(c => c.prefab).ToList();
            if (classes.Count > 0) groups.Add(("Class Templates", classes));

            if (groups.Count == 0)
            {
                _scroll.Add(DesignerUI.Hint(profile.classes.Count == 0
                    ? "No classes in the Character Designer profile yet. Create one (Assets > Create > Greeny > " +
                      "Character Designer Profile) and add the class prefabs."
                    : $"No characters under {profile.charactersFolder} yet. Use + New to make one."));
                return;
            }

            foreach ((string group, List<GameObject> prefabs) in groups)
            {
                List<GameObject> shown = prefabs.Where(p => Matches(p, filter)).ToList();
                if (shown.Count == 0) continue;
                var header = DesignerUI.Label($"{group}  ·  {shown.Count}", "cd-roster-group");
                _scroll.Add(header);
                var grid = new VisualElement();
                grid.AddToClassList("cd-roster-grid");
                foreach (GameObject prefab in shown) grid.Add(Card(prefab, profile));
                _scroll.Add(grid);
            }
            Select(_selectedPath);
        }

        private static string GroupOf(string p_root, string p_path)
        {
            string rest = p_path.Substring(p_root.Length).TrimStart('/');
            int slash = rest.IndexOf('/');
            return slash > 0 ? rest.Substring(0, slash) : "Characters";
        }

        private static bool Matches(GameObject p_prefab, string p_filter) =>
            string.IsNullOrEmpty(p_filter)
            || p_prefab.name.IndexOf(p_filter, StringComparison.OrdinalIgnoreCase) >= 0
            || CharacterDesignerExtension.DisplayName(p_prefab).IndexOf(p_filter, StringComparison.OrdinalIgnoreCase) >= 0;

        private VisualElement Card(GameObject p_prefab, CharacterDesignerProfile p_profile)
        {
            string path = AssetDatabase.GetAssetPath(p_prefab);
            var card = new VisualElement { userData = path, tooltip = path };
            card.AddToClassList("cd-roster-card");

            var portrait = new Image { scaleMode = ScaleMode.ScaleAndCrop };
            portrait.AddToClassList("cd-roster-portrait");
            Texture custom = CharacterDesignerExtension.Portrait(p_prefab);
            if (custom != null) portrait.image = custom;
            else _pendingThumbs.Add((p_prefab, portrait));
            card.Add(portrait);

            card.Add(DesignerUI.Label(CharacterDesignerExtension.DisplayName(p_prefab), "cd-roster-name"));
            CharacterDesignerProfile.CharacterClass cls = p_profile.ClassOf(p_prefab);
            if (cls != null)
            {
                var strip = new VisualElement();
                strip.AddToClassList("cd-roster-class");
                strip.style.backgroundColor = cls.color;
                strip.tooltip = cls.name;
                card.Add(strip);
            }

            card.RegisterCallback<ClickEvent>(_ => _onPick?.Invoke(path));
            return card;
        }

        private void PumpThumbnails()
        {
            if (_pendingThumbs.Count == 0) return;
            CharacterThumbnails.BeginPass();
            for (int i = 0; i < _pendingThumbs.Count; i++)
            {
                (GameObject prefab, Image image) = _pendingThumbs[i];
                Texture2D tex = CharacterThumbnails.Get(prefab);
                if (tex == null) continue;
                image.image = tex;
                _pendingThumbs.RemoveAt(i--);
            }
        }
    }
}
