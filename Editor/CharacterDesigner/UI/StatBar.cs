using UnityEngine;
using UnityEngine.UIElements;

namespace Greeny.Editor.CharacterDesigning
{
    /// <summary>
    /// RPG-style stat bar: the base value as a filled bar, the random range around it as a lighter band, and an
    /// optional tick for a reference value (the class default).
    /// </summary>
    public sealed class StatBar : VisualElement
    {
        private readonly VisualElement _range;
        private readonly VisualElement _fill;
        private readonly VisualElement _reference;

        public StatBar()
        {
            AddToClassList("cd-statbar");
            _range = new VisualElement();
            _range.AddToClassList("cd-statbar-range");
            Add(_range);
            _fill = new VisualElement();
            _fill.AddToClassList("cd-statbar-fill");
            Add(_fill);
            _reference = new VisualElement { tooltip = "Class default" };
            _reference.AddToClassList("cd-statbar-ref");
            Add(_reference);
        }

        /// <param name="p_min">Empty end of the bar.</param>
        /// <param name="p_max">Full end of the bar.</param>
        /// <param name="p_reference">Class value to mark, or NaN for none.</param>
        public void Set(float p_value, float p_rangeMin, float p_rangeMax, float p_min, float p_max, float p_reference = float.NaN)
        {
            float N(float v) => p_max > p_min ? Mathf.Clamp01((v - p_min) / (p_max - p_min)) : 0f;
            _fill.style.width = Length.Percent(N(p_value) * 100f);
            float a = N(p_rangeMin), b = N(p_rangeMax);
            _range.style.left = Length.Percent(Mathf.Min(a, b) * 100f);
            _range.style.width = Length.Percent(Mathf.Abs(b - a) * 100f);
            bool hasRef = !float.IsNaN(p_reference);
            _reference.style.display = hasRef ? DisplayStyle.Flex : DisplayStyle.None;
            if (hasRef) _reference.style.left = Length.Percent(N(p_reference) * 100f);
        }
    }
}
