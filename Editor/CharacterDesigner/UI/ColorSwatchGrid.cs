using System;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Greeny.Editor.CharacterDesigning
{
    /// <summary>
    /// Round colour swatches (the profile's palette) plus a custom colour field, like a game's colour picker. The
    /// swatch matching the current colour is ringed.
    /// </summary>
    public sealed class ColorSwatchGrid : VisualElement
    {
        private readonly ColorField _custom;
        private readonly VisualElement _swatches;
        private readonly Action<Color, bool> _onPick;

        /// <param name="p_onPick">Colour and whether it is final (false while dragging the custom picker).</param>
        public ColorSwatchGrid(Color p_current, Color[] p_palette, Action<Color, bool> p_onPick)
        {
            _onPick = p_onPick;
            AddToClassList("cd-swatches");

            _swatches = new VisualElement();
            _swatches.AddToClassList("cd-swatch-row");
            foreach (Color color in p_palette ?? Array.Empty<Color>())
            {
                Color c = color;
                var swatch = new VisualElement { userData = c, tooltip = "#" + ColorUtility.ToHtmlStringRGB(c) };
                swatch.AddToClassList("cd-swatch");
                swatch.style.backgroundColor = c;
                swatch.RegisterCallback<ClickEvent>(_ => Pick(c, true));
                _swatches.Add(swatch);
            }
            Add(_swatches);

            _custom = new ColorField { value = p_current, showAlpha = false, tooltip = "Custom colour" };
            _custom.AddToClassList("cd-swatch-custom");
            _custom.RegisterValueChangedCallback(e => Pick(e.newValue, false));
            Add(_custom);

            Mark(p_current);
        }

        private void Pick(Color p_color, bool p_fromSwatch)
        {
            if (p_fromSwatch) _custom.SetValueWithoutNotify(p_color);
            Mark(p_color);
            _onPick?.Invoke(p_color, p_fromSwatch);
        }

        private void Mark(Color p_color)
        {
            foreach (VisualElement swatch in _swatches.Children())
            {
                var c = (Color)swatch.userData;
                bool same = Mathf.Abs(c.r - p_color.r) < 0.01f && Mathf.Abs(c.g - p_color.g) < 0.01f && Mathf.Abs(c.b - p_color.b) < 0.01f;
                swatch.EnableInClassList("cd-selected", same);
            }
        }
    }
}
