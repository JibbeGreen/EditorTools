using System;
using System.Collections.Generic;
using System.Linq;
using Greeny.AI.GOAP;
using Greeny.Editor.CharacterDesigning;
using UnityEngine;
using UnityEngine.UIElements;

namespace Greeny.Editor.MindDesigning
{
    /// <summary>The list of domains, each with the face of a character that uses it.</summary>
    internal sealed class MindRoster : VisualElement
    {
        private readonly ScrollView _scroll = new(ScrollViewMode.Vertical);
        private readonly List<(GameObject Prefab, Image Image)> _pending = new();
        private readonly Action<GoapDomainSO> _onPick;

        public MindRoster(Action<GoapDomainSO> p_onPick)
        {
            _onPick = p_onPick;
            AddToClassList("md-roster");
            Add(DesignerUI.Label("Minds", "cd-roster-title"));
            _scroll.AddToClassList("cd-roster-scroll");
            Add(_scroll);
            _scroll.schedule.Execute(PumpThumbnails).Every(60);
        }

        public void Rebuild(DomainUsage p_usage, GoapDomainSO p_open)
        {
            _scroll.Clear();
            _pending.Clear();
            foreach (GoapDomainSO domain in p_usage.Domains.Where(d => d != null))
            {
                IReadOnlyList<GameObject> users = p_usage.UsersOf(domain);
                var card = new VisualElement { userData = domain, tooltip = domain.name };
                card.AddToClassList("md-mind");
                var portrait = new Image { scaleMode = ScaleMode.ScaleAndCrop };
                portrait.AddToClassList("md-mind-portrait");
                if (users.Count > 0) _pending.Add((users[0], portrait));
                card.Add(portrait);
                var texts = new VisualElement();
                texts.AddToClassList("md-mind-texts");
                texts.Add(DesignerUI.Label(DomainUsage.NameOf(domain), "md-mind-name"));
                texts.Add(DesignerUI.Label(users.Count > 0 ? string.Join(", ", users.Select(u => u.name)) : "not used", "md-mind-users"));
                card.Add(texts);
                card.RegisterCallback<ClickEvent>(_ => _onPick(domain));
                _scroll.Add(card);
            }
            if (_scroll.childCount == 0) _scroll.Add(DesignerUI.Hint("No GOAP domains yet (Assets > Create > GOAP > Domain)."));
            MarkOpen(p_open);
        }

        public void MarkOpen(GoapDomainSO p_domain) => _scroll.Query(className: "md-mind")
            .ForEach(c => c.EnableInClassList("md-selected", p_domain != null && (GoapDomainSO)c.userData == p_domain));

        private void PumpThumbnails()
        {
            if (_pending.Count == 0) return;
            CharacterThumbnails.BeginPass();
            for (int i = 0; i < _pending.Count; i++)
            {
                (GameObject prefab, Image image) = _pending[i];
                // Characters show their face; creatures and robots are shown whole.
                bool whole = CharacterDesignerProfile.Active.ClassOf(prefab) == null;
                Texture2D texture = CharacterThumbnails.Get(prefab, whole);
                if (texture == null) continue;
                image.image = texture;
                _pending.RemoveAt(i--);
            }
        }
    }
}
