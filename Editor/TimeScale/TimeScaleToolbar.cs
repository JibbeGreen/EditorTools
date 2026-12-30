using System.Globalization;
using UnityEditor;
using UnityEditor.Toolbars;
using UnityEngine;
#if UNITY_6000_7_OR_NEWER
using UnityEngine.UIElements;
#endif

namespace Greeny.Editor
{
    /// <summary>Main toolbar control for <see cref="TimeScaleControl"/>: a slider and a button with speed presets.</summary>
    static class TimeScaleToolbar
    {
        /// <summary>Main toolbar element id; the toolbar's context menu shows/hides it under this path.</summary>
        const string ToolbarPath = "Greeny/Time Scale";

        const string Tooltip = "Game speed in Play mode. Multiplies with the game's own slow motion; pausing still works.";

        static readonly float[] Presets = { 0f, 0.1f, 0.25f, 0.5f, 1f, 2f, 5f, 10f };

        static string Label(float p_scale) => p_scale.ToString("0.##", CultureInfo.InvariantCulture) + "x";

        static void ShowPresets(Rect p_rect)
        {
            var menu = new GenericMenu();
            foreach (float preset in Presets)
            {
                string label = Label(preset);
                if (preset == 0f) label += " (freeze)";
                else if (preset == 1f) label += " (reset)";
                menu.AddItem(new GUIContent(label), Mathf.Approximately(preset, TimeScaleControl.Scale),
                    () => TimeScaleControl.Scale = preset);
            }
            menu.DropDown(p_rect);
        }

#if UNITY_6000_7_OR_NEWER
        [MainToolbarElement(ToolbarPath, defaultDockPosition = MainToolbarDockPosition.Middle)]
        static MainToolbarElement CreateElement() => new MainToolbarCustomElement(() => new TimeScaleElement());

        sealed class TimeScaleElement : VisualElement
        {
            /// <summary>Half width of the zone around the centre that snaps to 1x (the slider runs from -1 to 1).</summary>
            const float SnapZone = 0.06f;

            static readonly Color ChangedColor = new(1f, 0.6f, 0.1f);

            readonly Slider _slider;
            readonly EditorToolbarDropdown _button;

            public TimeScaleElement()
            {
                tooltip = Tooltip;
                style.flexDirection = FlexDirection.Row;
                style.alignItems = Align.Center;

                _slider = new Slider(-1f, 1f) { tooltip = Tooltip };
                _slider.style.width = 100;
                _slider.RegisterValueChangedCallback(OnSliderChanged);
                Add(_slider);

                _button = new EditorToolbarDropdown { tooltip = Tooltip };
                // Fixed width, so the toolbar doesn't shift while dragging.
                _button.style.width = 60;
                _button.clicked += () => ShowPresets(_button.worldBound);
                Add(_button);

                RegisterCallback<AttachToPanelEvent>(_ =>
                {
                    TimeScaleControl.Changed -= Refresh;
                    TimeScaleControl.Changed += Refresh;
                    Refresh();
                });
                RegisterCallback<DetachFromPanelEvent>(_ => TimeScaleControl.Changed -= Refresh);
                Refresh();
            }

            void OnSliderChanged(ChangeEvent<float> p_event)
            {
                TimeScaleControl.Scale = ToScale(p_event.newValue);
                // Also when the scale stayed the same, so the handle sticks to the centre inside the snap zone.
                Refresh();
            }

            void Refresh()
            {
                float scale = TimeScaleControl.Scale;
                _slider.SetValueWithoutNotify(ToSlider(scale));
                _button.text = Label(scale);
                _button.style.color = TimeScaleControl.IsDefault
                    ? new StyleColor(StyleKeyword.Null)
                    : new StyleColor(ChangedColor);
            }

            // Left half: 0..1x, linear. Right half: 1..MaxScale, exponential. Rounded to what the label shows.
            static float ToScale(float p_slider)
            {
                if (Mathf.Abs(p_slider) < SnapZone) return 1f;
                float scale = p_slider < 0f ? 1f + p_slider : Mathf.Pow(TimeScaleControl.MaxScale, p_slider);
                return Mathf.Round(scale * 100f) / 100f;
            }

            static float ToSlider(float p_scale) =>
                p_scale <= 1f ? p_scale - 1f : Mathf.Log(p_scale, TimeScaleControl.MaxScale);
        }
#else
        // MainToolbarCustomElement doesn't exist yet: presets only.
        [InitializeOnLoadMethod]
        static void Initialize() => TimeScaleControl.Changed += () => MainToolbar.Refresh(ToolbarPath);

        [MainToolbarElement(ToolbarPath, defaultDockPosition = MainToolbarDockPosition.Middle)]
        static MainToolbarElement CreateElement() =>
            new MainToolbarDropdown(new MainToolbarContent(Label(TimeScaleControl.Scale), null, Tooltip), ShowPresets);
#endif
    }
}
